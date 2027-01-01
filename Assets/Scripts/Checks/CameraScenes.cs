#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Key=UnityEngine.InputSystem.Key;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        sealed class Zoom
        {
            Vector2 rest, centre;
            Group first, second, hovered;
            Texture2D pixels;

            public IEnumerator Run() => Phases(
                StageColumn(), LightingAndLabels(), MeasureCounters(), PickCounters(),
                BoxSelection(), SelectionAndReports(), InspectAndFollow(), FocusAndTransitions()).GetEnumerator();

            Vector2 Middle()
            {
                var sum=Vector2.zero;
                foreach (var g in game.Groups) sum+=g.Position;
                return sum/game.Groups.Count;
            }

            static Key NumberKey(Group g) => Key.Digit1+(int.Parse(g.Number)-1);
            Vector2 At(Group g)
            {
                Require(hud.CounterScreen(g.Id,out var c) ? null :
                    $"{g.Call} has no counter at {g.Position}, anchor {field.View.Anchor(g)}, screen {hud.UnitCentre(g.Id)}, "+
                    $"report {g.ReportedAt}, safe {g.Safe}, archived {g.Archived(game.Ticks)}, span {rig.Span}");
                return c;
            }
            IEnumerator TapCounter(Group g,bool shift=false,bool sameFrame=false)
            {
                var hover=At(g);
                // A lifted counter can cross a neighbour while the pointer is hovering.
                Vector2 PressPoint()
                {
                    Canvas.ForceUpdateCanvases();
                    var point=At(g);
                    var hit=hud.Hit(point,out bool fieldLabel);
                    Require(fieldLabel && hit==(Action.Unit,g.Id) ? null : $"Counter {g.Call} at {point} hits {hit}");
                    var previous=hud.Hit(hover,out _);
                    if (previous!=hit) Debug.Log($"ZOOM {g.Call} moved {hover} to {point} before press, old point now hits {previous}");
                    return point;
                }
                return Click(hover,shift,sameFrame,PressPoint);
            }

            IEnumerable StageColumn()
            {
                hud.CheckLabelClearance();
                mouse.MakeCurrent();
                rest=new Vector2(1110,14);
                Point(rest);
                FirstDeliveries();
                int start=game.Groups.Count;
                // Fund the display fixture at once. Waiting for each recruit lets
                // the rival overrun the idle starting group before the box test.
                var roster=new[]{Role.Line,Role.Line,Role.Sniper,Role.Medic,Role.Guard,game.Company.LightTransport};
                foreach (var role in roster) game.Company.Personnel+=Profile.Roster[(int)role].Personnel;
                foreach (var role in roster)
                {
                    AwaitRecruit(role);
                    Require(game.Deploy(role,out _));
                }
                // Those on the first trucks come in meanwhile.
                Require(game.Groups.Count>=start+roster.Length ? null : $"{game.Groups.Count} units, wanted {start}+{roster.Length}");
                // Keep the march and its counter-layout samples fixed.
                var goal=new Vector2(150,116);
                for (int i=0;i<game.Groups.Count;i++)
                {
                    var g=game.Groups[i];
                    var spot=goal+new Vector2((i%3-1)*9,(i/3-1.5f)*9);
                    if (game.Map.Routes.Nearest(spot,g.Stats.Travel,out var free,12)) spot=free;
                    if (!game.Move(g,spot)) Debug.Log($"ZOOM {g.Call} could not be sent to {spot}");
                }
                game.StageCheck(-1,Role.Line,goal+new Vector2(34,20));
                game.StageCheck(-1,Role.Sniper,goal+new Vector2(40,-16));
                game.AdvanceSeconds(12);
                yield return Frames(10);

                first=game.Groups.First(g=>g.Role==Role.Line);
                rig.Inspect(first.Position,false);
                yield return SaveAfter(60,"ZoomGround");
                rig.Frame(Middle());
                yield return SaveAfter(60,"ZoomField");
            }

            IEnumerable LightingAndLabels()
            {
                // Compare fixed looks at the same pose, then restore the player's choice.
                var prefs=field.Prefs;
                int page=prefs.Page;
                field.Act(Action.SettingsPage,Array.FindIndex(prefs.Pages,p=>p.rows.Contains(prefs.Lighting)));
                int lightingRow=Array.IndexOf(prefs.Rows,prefs.Lighting);
                int originalLighting=prefs.Lighting.Selected;
                yield return ActFor(Action.SetPreference,lightingRow*10);
                var sun=RenderSettings.sun;
                float strength=sun.shadowStrength;
                Color sunlight=sun.color;
                foreach (int choice in new[]{1,2,0})
                {
                    yield return ActFor(Action.SetPreference,lightingRow*10+choice);
                    Require(choice switch
                    {
                        1 when sun.shadowStrength>=strength || sun.color.b<=sun.color.r => "Overcast light not applied",
                        2 when sun.color.b>=sunlight.b => "Golden light not applied",
                        0 when sun.color!=sunlight || sun.shadowStrength!=strength => "Lighting failed to reset",
                        _ => null
                    });
                    if (choice!=0) Save(choice==1?"ZoomOvercast":"ZoomGolden");
                }
                field.Act(Action.SetPreference,lightingRow*10+originalLighting);
                field.Act(Action.SettingsPage,page);

                // Close labels with the camera still: every frame for three seconds.
                var labels=new Steadiness("labels at field zoom");
                for (int f=0;f<180;f++)
                {
                    yield return null;
                    for (int id=0;id<game.Groups.Count;id++)
                    {
                        bool on=hud.UnitLabel(id,out var attach,out int hops,out bool gliding);
                        labels.Add(id,on,attach,hud.UnitCentre(id),hops,gliding);
                    }
                }
                labels.Report(1.45f,2);
            }

            IEnumerable MeasureCounters()
            {
                // Zoom out a notch at a time, as the wheel does, filming each frame.
                Time.captureFramerate=30;
                pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.captures"));
                Directory.CreateDirectory(folder);
                var zoom=new Steadiness("counters against their layout place while zooming out");
                var zoomUnits=new Steadiness("counters against their units while zooming out (for reference)");
                centre=new Vector2(lens.pixelWidth*.4f,lens.pixelHeight*.5f);
                float before=rig.Span;
                using (var film=File.Create(Path.Combine(folder,"ZoomOut.mjpeg")))
                {
                    for (int n=0;n<150;++n)
                    {
                        yield return PointFor(centre,n<120 && n%8==0 ? -1 : 0);
                        try { hud.CheckCounterSeparation(); }
                        catch (InvalidOperationException) { Save("ZoomSignLost"); throw; }
                        for (int id=0;id<game.Groups.Count;id++)
                        {
                            bool tracked=hud.CounterTracked(id), gliding=hud.CounterGliding(id);
                            var counterCenter=hud.CounterCentre(id);
                            var place=hud.CounterPlace(id);
                            if (tracked && !gliding)
                                Require((counterCenter-place).sqrMagnitude<.0001f ? null : $"Settled counter {id} at {counterCenter} drifted from {place}");
                            zoom.Add(id,tracked,counterCenter,place,hud.CounterHops(id),gliding);
                            zoomUnits.Add(id,tracked,counterCenter,hud.UnitCentre(id),hud.CounterHops(id),gliding);
                        }
                        Capture(target,pixels);
                        byte[] frame=pixels.EncodeToJPG(88);
                        film.Write(frame,0,frame.Length);
                        if (n==13) Save("ZoomBand");
                    }
                }
                Debug.Log($"ZOOM wheel took the view from {before:F0} m to {rig.Span:F0} m across");
                Require(rig.Span>before*4 ? null : "the wheel did not zoom out");
                zoom.Report(1.45f,5);
                zoomUnits.Report(float.MaxValue,int.MaxValue);
                Time.captureFramerate=60;
                Point(rest);

                // Past the widest view the wheel opens the map, which has signs of its own. The same wheel leads back.
                for (int i=0;i<90 && hud.ExpandedMap;i++) yield return PointFor(centre,i%15==0 ? 1 : 0);
                Require(hud.ExpandedMap ? "the wheel did not lead back from the map" : null);
                // The crowd drifts out past every edge, near and far. Its signs share or step aside and keep their shape.
                foreach (float span in new[]{28f,60f,110f,145f,240f})
                    foreach (var way in new[]{rig.Right,-rig.Right,rig.North,-rig.North})
                        for (int n=0;n<40;n++)
                        {
                            rig.Frame(Middle()+way*(span*n/40),span);
                            yield return null;
                            Require(hud.CrushedSign() is string crushed ? $"Crushed sign at {span} m: {crushed}" : null);
                        }
                // Counters from afar with the camera still and the units walking.
                rig.Frame(Middle());
                yield return Frames(90);
                // Far enough for the small signs. At the widest view the wheel opens the map, which has signs of its own.
                for (int i=0;i<36;i++) yield return PointFor(centre,i%6==0 && rig.Span<FieldCamera.DistrictSpan*.5f ? -1 : 0);
                yield return PointFor(rest,frames:90);
                Debug.Log($"ZOOM counters measured at {rig.Span:F0} m across");
                var counters=new Steadiness("counters from afar");
                var seats=new Dictionary<int,(Rect sign,Vector2 unit)>();
                for (int f=0;f<180;f++)
                {
                    yield return null;
                    for (int id=0;id<game.Groups.Count;id++)
                        counters.Add(id,hud.CounterTracked(id),hud.CounterCentre(id),hud.UnitCentre(id),hud.CounterHops(id),hud.CounterGliding(id) || GaveWay(id));
                    for (int id=0;id<game.Groups.Count;id++) seats[id]=(hud.tracks[id].Rect,hud.UnitCentre(id)/hud.Scale);
                }
                counters.Report(1.45f,1);

                // A settled sign moves with its unit. Beyond that it only makes room for the sign of a
                // unit marching past, no further than until the two stand side by side.
                bool GaveWay(int id)
                {
                    if (!seats.TryGetValue(id,out var was) || !hud.CounterShown(id)) return false;
                    var sign=hud.tracks[id].Rect;
                    var stayed=new Rect(was.sign.position+hud.UnitCentre(id)/hud.Scale-was.unit,was.sign.size);
                    for (int other=0;other<game.Groups.Count;other++)
                    {
                        if (other==id || !hud.CounterShown(other)) continue;
                        var next=hud.tracks[other].Rect;
                        float gap=Mathf.Max(Mathf.Max(next.x-sign.xMax,sign.x-next.xMax),Mathf.Max(next.y-sign.yMax,sign.y-next.yMax));
                        if (stayed.Overlaps(next) && gap*hud.Scale<1.05f) return true;
                    }
                    return false;
                }
            }

            IEnumerable PickCounters()
            {
                // Picking: a click on a counter, Shift-click, a double-click for
                // every unit of that kind, a box around counters, empty ground.
                // Squads side by side share a sign. The one it shows answers.
                first=game.Groups[hud.CounterFace(first.Id)];
                yield return TapCounter(first);
                Require(field.Selection.Count==1 && field.First==first ? null : "a click on a counter did not pick its unit");
                second=game.Groups.First(g=>g.Role==Role.Sniper);
                yield return TapCounter(second,true);
                Require(field.Selection.Count==2 && field.Selection.Contains(second) ? null : "Shift-click did not add a unit");
                yield return TapCounter(second,true);
                Require(field.Selection.Count==1 && field.First==first ? null :
                    $"Shift-click on {second.Call} left {string.Join(", ",field.Selection.Select(g=>g.Call))}, expected only {first.Call}");
                yield return TapCounter(second,shift:true,sameFrame:true);
                Require(!field.Dragging && field.Selection.Count==2 && field.Selection.Contains(second) ? null : "Fast Shift-click did not add a unit");
                yield return TapCounter(first,shift:true,sameFrame:true);
                Require(field.Selection.Count==1 && field.First==second ? null : "Shift-click did not remove the first squad");
                yield return TapCounter(first,sameFrame:true);
                Require(!field.Dragging && field.Selection.Count==1 && field.First==first ? null : "Shift-toggle counted as a first tap");
                foreach (bool returnToStart in new[]{false,true})
                {
                    var counter=At(first);
                    var card=hud.ControlCenter(Action.Person,0);
                    yield return PointFor(counter,left:true);
                    yield return PointFor(card,left:true);
                    Require(field.Boxing && field.OverHud ? null : "Box did not reach the squad card");
                    yield return PointFor(returnToStart ? counter : card);
                    Require(!field.Dragging && field.SelectedPerson<0 ? null : "A box let go over the squad card inspected a soldier");
                    var around=Rect.MinMaxRect(Mathf.Min(counter.x,card.x),Mathf.Min(counter.y,card.y),Mathf.Max(counter.x,card.x),Mathf.Max(counter.y,card.y));
                    Require(returnToStart ? field.First==first && field.Selection.Count==1 ? null : "Cancelled box changed the selection" :
                        game.OwnGroups.Where(g=>game.CanOrder(g) && hud.CounterOverlaps(g.Id,around)).All(field.Selection.Contains) && field.Selection.Contains(first) ?
                            null : "A box let go over the squad card lost units it went around");
                    yield return TapCounter(first,sameFrame:true);
                    Require(field.First==first && field.Selection.Count==1 ? null : "The box counted toward a double-click");
                }
                // Switching squads cancels the held press and breaks the previous click pair.
                var heldCounter=At(first);
                yield return PointFor(heldCounter,left:true);
                Require(field.Dragging ? null : "Counter press did not start a capture");
                yield return PressKey(NumberKey(second));
                yield return PointFor(heldCounter);
                Require(!field.Dragging && field.Selection.Count==1 && field.First==second ? null : "Cancelled counter release overrode the shortcut");
                yield return TapCounter(first,sameFrame:true);
                Require(field.Selection.Count==1 && field.First==first ? null : "First tap after a shortcut selected the whole role");
                yield return TapCounter(first,sameFrame:true);
                Require(field.Selection.Count>1 && field.Selection.All(g=>g.Role==first.Role) ? null : "Two fast taps missed the double-click");
                // End Follow before the camera leaves the wide view, then complete the pair on the counter.
                yield return TapCounter(first,sameFrame:true);
                Require(field.Selection.Count==1 && field.First==first ? null : "Completed double-click leaked into the next tap");
                field.Act(Action.Inspect,first.FollowSlot());
                Require(field.Following ? null : "Could not follow the first squad member");
                field.Act(Action.Unit,first.Id);
                Require(!field.Following && field.First==first && field.Selection.Count==1 ? null : "First tap did not leave Follow");
                yield return TapCounter(first,sameFrame:true);
                Require(field.Selection.Count>1 && field.Selection.All(g=>g.Role==first.Role) ? null : "Leaving Follow lost the first tap");
                yield return Frames(30);
                yield return TapCounter(first);
                yield return TapCounter(first);
                int lines=0;
                foreach (var g in game.Groups) if (g.Role==first.Role && game.CanOrder(g) && hud.CounterShown(g.Id)) ++lines;
                Require(field.Selection.Count==lines && lines>1 ? null : $"double-click picked {field.Selection.Count} of {lines} {first.Role}");
                Debug.Log($"ZOOM picking: click, Shift-click and a double-click for all {lines} {first.Role} units in view");
            }

            IEnumerable BoxSelection()
            {
                // Fit the whole column for box selection. The leading vehicle can
                // be well beyond its last reported position on the larger map.
                Vector2 min=field.View.Anchor(first).Ground(), max=min;
                foreach (var g in game.Groups)
                {
                    var at=field.View.Anchor(g).Ground();
                    min=Vector2.Min(min,at);
                    max=Vector2.Max(max,at);
                }
                float extent=(max-min).magnitude;
                while (rig.Span<extent)
                {
                    float span=rig.Span;
                    rig.Steer(1/60f,new CameraInput{ Wheel=-1, Pointer=centre });
                    Require(rig.Span>span ? null : "Cannot frame the column for picking");
                }
                rig.Center((min+max)*.5f);
                // Wait for the projected markers and HUD hits to catch up with
                // the new camera pose before checking for empty ground.
                yield return Frames(4);
                first=game.Groups[hud.CounterFace(first.Id)];
                yield return TapCounter(first,sameFrame:true);
                Require(field.Selection.Count==1 && field.First==first ? null : "Could not pick the first squad before clearing selection");
                // Pick open ground in the field, clear of terrain labels and
                // the selected units' card. Confirm the actual hover before clicking.
                var open=Vector2.zero;
                float clearest=0;
                for (float x=lens.pixelWidth*.21f;x<lens.pixelWidth*.68f;x+=30)
                for (float y=lens.pixelHeight*.32f;y<lens.pixelHeight*.75f;y+=30)
                {
                    float nearest=float.MaxValue;
                    foreach (var g in game.Groups) nearest=Mathf.Min(nearest,(At(g)-new Vector2(x,y)).sqrMagnitude);
                    var candidate=new Vector2(x,y);
                    if (nearest<=clearest || hud.Hit(candidate,out _).action!=Action.Ground ||
                        field.StructureUnder(candidate)!=null) continue;
                    clearest=nearest;
                    open=candidate;
                }
                Require(clearest>0 ? null : "No empty ground in the column view");
                yield return PointFor(open,frames:2);
                Require(field.Hovered==null && field.HoveredStructure==null && hud.Hit(open,out _).action==Action.Ground ?
                    null : $"Not open ground at {open}: {hud.Hit(open,out _)}, {field.HoveredStructure?.Name}, {field.Hovered?.Call}");
                yield return Click(open);
                Require(field.Selection.Count==0 ? null :
                    $"Empty ground at {open} kept selection, hit {hud.Hit(open,out _)}, house {field.HoveredStructure?.Name}, unit {field.Hovered?.Call}");
                yield return TapCounter(first,sameFrame:true);
                Require(field.Selection.Count==1 && field.First==first ? null : "A tap after clearing selection picked the whole role");
                var corner=new Vector2(float.MaxValue,float.MaxValue);
                var far=new Vector2(float.MinValue,float.MinValue);
                foreach (var g in game.Groups) { var c=At(g); corner=Vector2.Min(corner,c); far=Vector2.Max(far,c); }
                // The convoy may be beside a base badge. Start the gesture on
                // the field, since pressing a base immediately frames that base.
                Vector2 ClearCorner(Vector2 at,int direction)
                {
                    for (int pad=8;pad<lens.pixelHeight;pad+=8)
                    {
                        Vector2 p=at+direction*pad*Vector2.one;
                        if (p.x<0 || p.x>=lens.pixelWidth || p.y<0 || p.y>=lens.pixelHeight) break;
                        if (hud.Hit(p,out _).action==Action.Ground) return p;
                    }
                    throw new InvalidOperationException($"Cannot box the company from {at} on this view");
                }
                yield return Drag(ClearCorner(corner,-1),ClearCorner(far,1));
                int orderable=0;
                foreach (var g in game.Groups) if (game.CanOrder(g)) ++orderable;
                foreach (var g in game.Groups)
                    if (game.CanOrder(g)!=field.Selection.Contains(g))
                        Debug.Log($"Box {corner} to {far}: {g.Call} {g.Activity} at {hud.UnitCentre(g.Id)}, orderable {game.CanOrder(g)}");
                Require(field.Selection.Count==orderable ? null : $"a box around the counters picked {field.Selection.Count} of {orderable}");
                Debug.Log($"ZOOM box around the counters picked all {orderable} units");
                Save("ZoomGroup");
            }

            IEnumerable SelectionAndReports()
            {
                // A vehicle alone loses the trench controls. Adding a squad restores them.
                var vehicle=game.Groups.First(g=>g.Role==game.Company.LightTransport);
                field.Selection.Clear();
                field.Selection.Add(vehicle);
                hud.SetVerticesDirty();
                Canvas.ForceUpdateCanvases();
                Require(hud.HasPanelControl(Action.FieldOrders,0)==field.CanOpenFieldOrders ? null : "Vehicle More button disagrees with available orders");
                if (hud.HasPanelControl(Action.FieldOrders,0)) yield return Click(Action.FieldOrders);
                Require(!hud.HasPanelControl(Action.Posture,-1) && !hud.HasPanelControl(Action.Tempo,(int)Tempo.Quiet)
                    ? null : "Vehicle kept the squad's own orders");
                field.Selection.Add(first);
                hud.SetVerticesDirty();
                Canvas.ForceUpdateCanvases();
                if (hud.OpenPanel!=Action.FieldOrders) yield return Click(Action.FieldOrders);
                Require(hud.HasPanelControl(Action.Posture,-1) && hud.HasPanelControl(Action.Tempo,(int)Tempo.Quiet)
                    ? null : "Squad after a vehicle did not get its own orders back");
                Require(hud.CounterPicked(first.Id) && hud.CounterPicked(vehicle.Id) && !hud.CounterPicked(second.Id)
                    ? null : "Counters kept the whole box selection");
                // Replace the vehicle without advancing a frame or changing the count.
                field.Selection[0]=second;
                hud.SetVerticesDirty();
                Canvas.ForceUpdateCanvases();
                Require(hud.CounterPicked(first.Id) && !hud.CounterPicked(vehicle.Id) && hud.CounterPicked(second.Id)
                    ? null : "Redraw kept the vehicle selected");
                yield return Click(Action.FieldOrders);

                // The enemy comes into view; reports age once it is out of sight.
                game.AdvanceUntil(120*Production.TicksPerSecond,()=>game.Headquarters.Contacts.Count>=2);
                Debug.Log($"ZOOM {game.Headquarters.Contacts.Count} enemy reports at {game.Seconds:F0} s");
                Require(game.Headquarters.Contacts.Count>=2 ? null : "no enemy reports for the capture");
                game.AdvanceSeconds(6);
                field.Selection.Clear();
                field.Selection.Add(first);
                field.Selection.Add(game.Groups.First(g=>g.Role==Role.Line && g!=first));
                yield return PointFor(rest,frames:30);
                hovered=game.Groups.First(g=>g.Role==Role.Medic);
                // The fast-forward can take the column outside the old box-selection view.
                // A plate still tracked for animation off screen must not take input.
                var prior=hud.CounterCentre(hovered.Id);
                prior.y=lens.pixelHeight-prior.y;
                var priorHit=hud.Hit(prior,out _);
                Debug.Log($"ZOOM before framing {hovered.Call} at {prior} on {lens.pixelWidth}x{lens.pixelHeight}, tracked {hud.CounterTracked(hovered.Id)}, visible {hud.CounterShown(hovered.Id)}, hit {priorHit}");
                if (hud.CounterTracked(hovered.Id) && !hud.CounterShown(hovered.Id))
                    Require(priorHit!=(Action.Unit,hovered.Id) ? null : "Off-screen counter retained its padded hit area");
                yield return CenterFor(field.View.Anchor(hovered).Ground(),30);
                var pointer=At(hovered);
                Require(lens.pixelRect.Contains(pointer) && hud.Hit(pointer,out var label) == (Action.Unit,hovered.Id) && label
                    ? null : $"{hovered.Call} counter at {pointer} resolves to {hud.Hit(pointer,out _)}");
                // A tool can take the pointer between input and hover, before a redraw.
                field.Act(Action.ForceTarget);
                Require(hud.Hit(pointer,out label).action==Action.Ground && !label ? null : "Tool kept a unit hit under the pointer");
                field.Act(Action.ForceTarget);
                Require(hud.Hit(pointer,out label)==(Action.Unit,hovered.Id) && label ? null : "Counter did not recover on tool exit");
                // Follow the medic as neighbouring counters regroup. Save updates the
                // canvas, so check the hit and the caption from that same redraw.
                for (int i=0;i<20;i++)
                {
                    Canvas.ForceUpdateCanvases();
                    yield return PointFor(At(hovered));
                }
                Save("ZoomWide");
                // The activity is on the unit under the pointer, and so is the name of a unit nobody picked.
                Require(hud.Counted>=field.Selection.Count ? null : $"{hud.Counted} distant counters for {field.Selection.Count} picked units");
                Require(hud.CheckCounterMarks());
                Require(hud.Hit(field.Pointer,out label)==(Action.Unit,hovered.Id) && label &&
                    hud.CounterHint!=null && hud.CounterHint.StartsWith(hovered.Call) ? null :
                    $"hovering {hovered.Call} at {field.Pointer} gave '{hud.CounterHint}', hit {hud.Hit(field.Pointer,out _)}, counter now at {At(hovered)}");
                Debug.Log($"ZOOM counters: {hud.CounterGlyphs} letters on {hud.Counted} counters, hover reads '{hud.CounterHint}' at {field.Pointer}, original point now hits {hud.Hit(pointer,out _)}");
                Point(rest);
                rig.Overview();
                yield return SaveAfter(90,"ZoomDistrict");
                Destroy(pixels);
            }

            IEnumerable InspectAndFollow()
            {
                // Save drew the two-squad card. Let the single squad draw between key down and key up.
                if (hud.UnitDetails) field.Act(Action.ToggleUnit);
                yield return PressKey(NumberKey(first));
                Require(field.Selection.Count==1 && field.First==first ? null : "Number key did not select the squad for inspection");

                // The march can cost the squad a man, and nobody follows the dead. Look at two who are still fit.
                var fit=Enumerable.Range(0,first.Reports.Length).Where(i=>first.Reports[i].Condition==Condition.Fit).Take(2).ToArray();
                Require(fit.Length==2 ? null : $"{first.Call} has nobody left to look at");
                int one=fit[0], two=fit[1];
                // A name on the card looks once and leaves the camera free; I rides
                // along, the wheel then zooms on that person, and panning ends it.
                int issued=first.Issued;
                var member=hud.ControlCenter(Action.Person,two);
                yield return PointFor(member);
                Require(field.SelectedPerson<0 && !hud.UnitDetails && field.First==first ? null : "Hover changed the squad view");
                // A shortcut and a tap can arrive together, before the selection card redraws.
                rig.Center(rig.Focus);
                yield return TapWithKeys(member,Key.LeftShift,NumberKey(second));
                Require(field.Selection.Count==2 && field.First==first && field.Selection[1]==second &&
                    field.SelectedPerson<0 && !rig.Gliding ? null : "Adding a squad activated a hidden portrait");
                int medicOrder=hovered.Issued;
                yield return TapWithKeys(hud.ControlCenter(Action.Halt),Key.LeftShift,NumberKey(second),NumberKey(hovered));
                Require(field.Selection.Count==2 && field.First==first && field.Selection[1]==hovered &&
                    first.Issued==issued && hovered.Issued==medicOrder ? null : "Old Hold stopped a different pair of squads");
                yield return ActFor(Action.ToggleUnit);
                yield return TapWithKeys(hud.ControlCenter(Action.Group,hovered.Id),NumberKey(first));
                Require(field.Selection.Count==1 && field.First==first && !rig.Gliding
                    ? null : "A hidden squad row overrode the number key");
                yield return ActFor(Action.ToggleUnit);
                yield return Click(hud.ControlCenter(Action.Person,one),sameFrame:true);
                Require(field.SelectedPerson==one && hud.ControlCenter(Action.Person,two)==member ? null : "Inspection moved the roster");
                Require(hud.HasPanelControl(Action.Inspect,one) && hud.HasPanelControl(Action.Frame,0) &&
                    !hud.HasPanelControl(Action.Halt,0) && !hud.HasPanelControl(Action.FieldOrders,0) && !hud.HasPanelControl(Action.Posture,-1) &&
                    !hud.HasPanelControl(Action.ForceTarget,0) && !hud.HasPanelControl(Action.SupplyGroup,first.Id)
                    ? null : "Inspection left squad orders on the soldier card");
                yield return Click(member);
                yield return Frames(40);
                Require(!field.Following && field.SelectedPerson==two && field.First==first && first.Issued==issued
                    ? null : "Switching soldiers changed the order, squad or follow mode");
                yield return TapWithKeys(hud.ControlCenter(Action.Inspect,two),Key.J);
                Require(!field.Following && field.SelectedPerson<0 && field.First==first ? null : "A stale portrait overrode J");
                yield return Click(member,sameFrame:true);
                yield return TapWithKeys(hud.ControlCenter(Action.Person,one),Key.I);
                Require(field.Following && field.SelectedPerson==two && first.Issued==issued ? null : "A stale member tap overrode Follow");
                yield return Click(hud.ControlCenter(Action.Person,two),sameFrame:true);
                Require(!field.Following && field.SelectedPerson==two ? null : "Fresh member tap did not leave Follow");
                yield return ReturnToField();
                int priorSpeed=FieldGame.SpeedChoice(field.SpeedStep);
                int changedSpeed=priorSpeed==1 ? 2 : 1;
                yield return ActFor(Action.MapLayer,(int)MapLayer.Supply);
                Require(hud.SupplyOpen ? null : "Missing supply map for simultaneous clock input");
                yield return OpenSpeeds();
                yield return TapWithKeys(hud.ControlCenter(Action.Speed,changedSpeed),Key.J);
                Require(!hud.ExpandedMap && field.SpeedStep==changedSpeed && field.SelectedPerson<0 && first.Issued==issued
                    ? null : "Returning to the squad from Supply swallowed a speed change");
                bool pausedBefore=field.Paused;
                yield return TapWithKeys(hud.ControlCenter(Action.Pause),Key.LeftShift,NumberKey(second));
                Require(field.Paused!=pausedBefore && field.Selection.Count==2 && field.First==first
                    ? null : "Adding a squad swallowed Pause");
                yield return TapWithKeys(hud.ControlCenter(Action.Pause),NumberKey(first));
                Require(field.Paused==pausedBefore && field.Selection.Count==1 && field.First==first
                    ? null : "Selecting one squad swallowed the next clock press");
                field.Act(Action.Speed,priorSpeed);
                yield return Click(member,sameFrame:true);
                yield return PressKey(Key.I);
                void CheckRiderView()
                {
                    Require(hud.GroundOpacity==0 && !hud.HasPanelControl(Action.Chart,0) && !hud.HasPanelControl(Action.MapOptions,0)
                        && !hud.HasPanelControl(Action.Tab,0) && !hud.HasPanelControl(Action.Tab,2)
                        && !hud.HasPanelControl(Action.Halt,0) && !hud.HasPanelControl(Action.FieldOrders,0)
                        ? null : "A field overlay or its hit area survived in Follow");
                }
                IEnumerator ReturnToField()
                {
                    for (int i=0;i<60 && rig.LowView;i++)
                    {
                        if (hud.LayoutCurrent) CheckRiderView();
                        yield return null;
                    }
                    if (!hud.LayoutCurrent) yield return null;
                    Require(!rig.LowView && hud.HasPanelControl(Action.MapOptions,0) ? null : "The map did not return after Follow");
                }
                for (int i=0;i<60;i++)
                {
                    yield return null;
                    if (rig.LowView && hud.LayoutCurrent) CheckRiderView();
                }
                Require(field.Following && field.SelectedPerson==two && !lens.orthographic &&
                    hud.HasPanelControl(Action.Pause,0) && hud.HasPanelControl(Action.Frame,0) ? null : "I did not ride along");
                var rider=field.View.Member(first,two);
                float near=Vector3.Distance(lens.transform.position,rider);
                rig.Steer(1/60f,new CameraInput{ Wheel=-3, Pointer=new Vector2(40,40) });
                yield return Frames(40);
                // With something behind the soldier the lens first swings round it, and comes closer on the way.
                for (int i=0;i<120 && Vector3.Distance(lens.transform.position,field.View.Member(first,two))<=near;i++)
                    yield return null;
                var framedRider=lens.WorldToViewportPoint(field.View.Member(first,two)+Vector3.up);
                Require(field.Following && framedRider.z>0 && framedRider.x>0 && framedRider.x<1 && framedRider.y>0 && framedRider.y<1 ?
                    null : $"zooming while following lost the person at {framedRider}");
                Require(Vector3.Distance(lens.transform.position,field.View.Member(first,two))>near ? null : "the wheel did not pull away");
                yield return HoldKeys(6,Key.D);
                SendKeys();
                yield return ReturnToField();
                Require(!field.Following && rig.OnField ? null : "panning did not return to the field");
                yield return Click(hud.ControlCenter(Action.Inspect,two),sameFrame:true);
                Require(field.Following && field.SelectedPerson==two && field.First==first && first.Issued==issued ?
                    null : "The portrait did not resume following the inspected soldier");
                Debug.Log($"ZOOM following: I rode along, the wheel held the subject at {framedRider}, panning ended it. Started at {rider}");
                yield return Click(Action.Frame);
                yield return ReturnToField();
                Require(!field.Following && field.SelectedPerson<0 && field.First==first && first.Issued==issued &&
                    hud.HasPanelControl(Action.Halt,0) && hud.HasPanelControl(Action.FieldOrders,0)
                    ? null : "Back to squad changed the order or failed to restore the commands");
                yield return Click(Action.FieldOrders);
                Require(hud.HasPanelControl(Action.Posture,-1) ? null : "Back to squad lost stance orders");
                yield return Click(Action.FieldOrders);
            }

            IEnumerable FocusAndTransitions()
            {
                // A key held across a change of window focus must not keep the view
                // moving: its release may have gone to another app.
                yield return Frames(60);
                yield return HoldKeys(12,Key.D);
                var panning=rig.Focus;
                yield return Frames(4);
                Require((rig.Focus-panning).magnitude>.05f ? null : "D did not pan the view");
                field.SendMessage("OnApplicationFocus",false);
                field.SendMessage("OnApplicationFocus",true);
                yield return Frames(3);
                // What the player sees: a fixed point on the ground stays put on screen.
                var mark=rig.Focus.World(game.Map.Natural(rig.Focus));
                Vector2 seen=lens.WorldToScreenPoint(mark);
                yield return Frames(30);
                float drift=((Vector2)lens.WorldToScreenPoint(mark)-seen).magnitude;
                SendKeys();
                Require(drift<1.5f ? null : $"a key held across a focus change kept the view moving ({drift:F1} px)");
                Debug.Log($"ZOOM focus change: a held key stops panning ({drift:F2} px on screen in half a second)");
                // Reverse just inside each layer transition, then return through
                // the full margin. Freeze the march to isolate the mesh changes.
                using var reversals=DetailFilm.Open("ZoomReversals");
                if (reversals==null) yield break;
                field.Act(Action.Pause);
                var focus=field.View.Anchor(first).Ground();
                foreach (float span in new[]{48f,64f,90f})
                {
                    for (int n=0;n<120;n++)
                    {
                        float t=n/119f;
                        float offset=-1.5f-2*Mathf.Cos(2*Mathf.PI*t);
                        yield return FrameFor(focus,span+offset,1);
                        yield return reversals.Record();
                    }
                }
                field.Act(Action.Pause);
            }
        }

        // Tries every way found to break the camera or its input, with real
        // Input System events and a stand-in for window focus. After each
        // attempt the view must hold still for 2 s with no input (0.5 px),
        // answer the next wheel notch and key on the very next frame, stay
        // finite and on the map, and take input while the window has focus.
        sealed class CameraBreak
        {
            readonly List<string> alarms=new();
            readonly List<Group> squads=new();
            int passed;
            Vector2 side, spot;
            readonly Vector2 middle;

            public CameraBreak()
            {
                middle=game.Map.Size.Center;
            }

            public IEnumerator Run()
            {
                mouse.MakeCurrent();
                keyboard.MakeCurrent();
                Application.logMessageReceived+=Listen;
                FieldGame.FocusOverride=true;
                try
                {
                    foreach (var step in Phases(
                        DrawerAndReports(), MomentumTails(), LoseFocus(), WheelAndPanels(),
                        EdgesAndRotation(), MinimapDrags(), LoseFollowedUnit(), MenusDuringGestures(),
                        ResizeAndStall(), EndWhileDragging()))
                        yield return step;
                }
                finally
                {
                    Application.logMessageReceived-=Listen;
                    FieldGame.FocusOverride=null;
                }
                var wrong=alarms.FindAll(t => !t.Contains("ignored 1 s"));
                Need(wrong.Count==0,"unexpected camera alarms: "+string.Join(" | ",wrong));
                Debug.Log($"CAMERA all {passed} break attempts held; watchdog lines: {alarms.Count} (expected: the ignored key under Command)");
            }

            void Listen(string text,string stack,LogType type)
            {
                if (text.StartsWith("Camera watchdog") || text.StartsWith("Camera recovered")) alarms.Add(text);
            }

            void Need(bool ok,string what,[System.Runtime.CompilerServices.CallerLineNumber] int line=0) =>
                Require(ok ? null : "Camera check: "+what,line);

            // A point on open ground (no HUD under it) near the given one.
            Vector2 Open(Vector2 near)
            {
                for (int r=0;r<500;r+=16)
                for (int k=0;k<8;k++)
                {
                    var p=near+new Vector2(Mathf.Cos(k*Mathf.PI/4),Mathf.Sin(k*Mathf.PI/4))*r;
                    if (p.x<8 || p.y<8 || p.x>lens.pixelWidth-8 || p.y>lens.pixelHeight-8) continue;
                    if (hud.Hit(p,out _).action==Action.Ground) return p;
                }
                throw new Exception($"Camera check: no open ground near {near}: modal {field.Modal}, menu {field.Menu}, winner {game.Winner}, " +
                    $"minimal {field.Minimal}, inset {hud.Inset}, hit {hud.Hit(near,out _).action}");
            }
            Vector2 Centre() => Open(lens.pixelRect.center);
            void Finite(string label)
            {
                var at=lens.transform.position;
                bool ok=float.IsFinite(rig.Focus.x) && float.IsFinite(rig.Focus.y) && float.IsFinite(rig.Span) &&
                    float.IsFinite(rig.Bearing) && float.IsFinite(at.x) && float.IsFinite(at.y) && float.IsFinite(at.z) &&
                    rig.Focus==game.Map.Size.Clamp(rig.Focus,-rig.FocusSlack) &&
                    rig.Span>=FieldCamera.Closest && rig.Span<=rig.Widest;
                Need(ok,$"{label}: the view broke or left the map (focus {rig.Focus}, span {rig.Span}, bearing {rig.Bearing}, lens {at})");
            }
            // The player's view of a fixed spot on the ground.
            Vector3 Mark(Vector2 screen) { var p=rig.Intersect(screen); return p.World(game.Map.Elevation(p)); }
            Vector2 Seen(Vector3 mark) => lens.WorldToScreenPoint(mark);
            IEnumerator Away(int frames)
            {
                FieldGame.FocusOverride=false;
                yield return Frames(frames);
                Need(!field.Live,"controls stayed on without focus");
                Need(field.Away && UnityEngine.Rendering.OnDemandRendering.renderFrameInterval is >1 and <=4,
                    $"behind another app the window drew every {UnityEngine.Rendering.OnDemandRendering.renderFrameInterval} frames");
                FieldGame.FocusOverride=true;
                yield return null;
                Need(!field.Away && UnityEngine.Rendering.OnDemandRendering.renderFrameInterval==1,"focus came back but drawing stayed throttled");
            }
            // The pan key that heads toward the middle of the district.
            Key Inward() => Vector2.Dot(rig.Right,middle-rig.Focus)>=0 ? Key.D : Key.A;
            IEnumerator Calm(string label)
            {
                SendKeys();
                // The HUD redraws its hit areas a frame after a menu closes.
                yield return Frames(2);
                // After a ride along the lens flies back up to the field first.
                yield return Frames(60,()=>!rig.LowView);
                Need(!rig.LowView,$"{label}: the view stayed down on the ground");
                var here=Centre();
                yield return PointFor(here);
                Need(field.Live,$"{label}: controls are off in a focused window");
                Need(!rig.Grabbing && !field.Dragging,$"{label}: a drag survived");
                Finite(label);
                var mark=Mark(here);
                var seen=Seen(mark);
                float worst=0;
                // Two seconds of frames, and at least the scroll quiet in real time
                // (frames here run far faster than the clock on the wall).
                float wall=Time.unscaledTime;
                for (int i=0;i<120 || Time.unscaledTime<wall+.3f;i++)
                {
                    yield return null;
                    Finite(label);
                    worst=Mathf.Max(worst,(Seen(mark)-seen).magnitude);
                }
                Need(worst<=.5f,$"{label}: the view drifted {worst:F2} px in 2 s with no input");
                float span=rig.Span;
                yield return PointFor(here,span>20 ? 1 : -1);
                Need(rig.Span!=span,$"{label}: a wheel notch did nothing on the next frame (span {span:F2})");
                Point(here);
                var focus=rig.Focus;
                yield return HoldKeys(1,Inward());
                Need((rig.Focus-focus).magnitude>.01f,$"{label}: a pan key did nothing on the next frame");
                yield return HoldKeys(1);
                ++passed;
                Debug.Log($"CAMERA {label}: held still to {worst:F2} px over 2 s, answered the next notch and key at once");
            }
            // After a window switch the trackpad tail is swallowed for a moment,
            // never longer: small scroll steps zoom again on every frame.
            IEnumerator TrackpadAlive(string label)
            {
                float since=Time.unscaledTime;
                while (Time.unscaledTime<since+.3f) yield return null;
                var here=Centre();
                for (int i=0;i<6;i++)
                {
                    float span=rig.Span;
                    yield return PointFor(here,-.08f);
                    Need(rig.Span>span,$"{label}: a small trackpad step was dropped {Time.unscaledTime-since:F2} s after the switch");
                }
                yield return PointFor(here);
            }

            IEnumerable DrawerAndReports()
            {
                // Units to follow and lose.
                FirstDeliveries();
                for (int n=0;n<3;n++)
                {
                    AwaitRecruit(Role.Line);
                    Require(game.Deploy(Role.Line,out var squad));
                    squads.Add(squad);
                }
                game.AdvanceSeconds(20);
                yield return CenterFor(game.Map.Layout.home,10,true);
                // Put a real counter under the drawer, below the floating map.
                // Layout must keep tracking it without admitting a click or a box.
                bool resumeBattle=!field.Paused;
                if (resumeBattle) field.Act(Action.Pause);
                hud.Fold();
                var covered=squads[0];
                var coveredGround=field.View.Anchor(covered).Ground();
                rig.Frame(coveredGround,80);
                yield return PointFor(new Vector2(8,24),frames:4);
                var scale=field.Prefs.HudScale;
                int originalScale=scale.Selected;
                for (int choice=0;choice<scale.Labels.Length;choice++)
                {
                    scale.Choose(choice);
                    // Only the cards block input. The open space below them is playable terrain.
                    hud.ShowOrders(0);
                    yield return Laid();
                    var card=hud.ControlCenter(Action.Blueprint,(int)Works.Depot);
                    if (choice==originalScale) side=card;
                    hud.Fold();
                    yield return CenterFor(rig.Focus+coveredGround-rig.Intersect(card),6);
                    Canvas.ForceUpdateCanvases();
                    var stable=SteadyField();
                    Need(hud.CounterScreen(covered.Id,out var plate),"covered counter did not start exposed");
                    yield return ActFor(Action.Tab,hud.Tab);
                    Canvas.ForceUpdateCanvases();
                    stable("Open drawer at "+scale.Value+"%");
                    var under=hud.Hit(plate,out bool fieldLabel);
                    Need(!fieldLabel && under.action==Action.Blueprint,
                        $"Counter at {plate} missed the order cards at {scale.Value}% (aim {card}, hit {under})");
                    yield return PointFor(Centre(),middle:true);
                    Need(rig.Grabbing,"could not start a camera drag clear of the drawer");
                    yield return PointFor(plate,1,middle:true);
                    stable("Wheel and grab over drawer");
                    Need(!rig.Grabbing && hud.CounterTracked(covered.Id) && !hud.CounterShown(covered.Id) &&
                        !hud.CounterOverlaps(covered.Id,lens.pixelRect) && !hud.Exposed(lens.WorldToScreenPoint(field.View.Anchor(covered))),
                        "covered unit remained selectable at "+scale.Value+"%");
                    Point(plate);
                    hud.Fold();
                    yield return Laid();
                    stable("Close drawer");
                    Need(hud.CounterShown(covered.Id) && hud.Exposed(lens.WorldToScreenPoint(field.View.Anchor(covered))),
                        "counter stayed covered after close");
                }
                scale.Choose(originalScale);
                // A burst of routine reports cannot bury an alert or leave a stale hit when it expires.
                game.Tick();
                game.OwnDesk.LogAt(game.Ticks,DeskUpdate.EnemyInfantry,"Contact",true,covered.Position);
                int radioSerial=game.OwnDesk.Log[0].Serial;
                for (int i=0;i<4;i++) game.OwnDesk.LogAt(game.Ticks,DeskUpdate.Info,"Routine");
                yield return Laid();
                var radioPoint=hud.ControlCenter(Action.VisitReport,radioSerial);
                Need(!hud.CounterGround(radioPoint) && hud.CounterGround(radioPoint+Vector2.down*(32*hud.Scale)),
                    "radio popup covered ground beyond its plate");
                // It stays up for the time it takes to read, also in a paused battle. One nobody has seen
                // comes first as the headline and then once more as its own row.
                float reading=hud.AlertEnds(radioSerial)-Time.unscaledTime, latest=Time.unscaledTime+3*reading;
                while (Time.unscaledTime<latest && hud.HasPanelControl(Action.VisitReport,radioSerial)) yield return null;
                yield return Laid();
                Need(hud.CounterGround(radioPoint) && !hud.HasPanelControl(Action.VisitReport,radioSerial),
                    $"silent radio left an invisible hit or hid counters: {hud.Hit(radioPoint,out bool still)} {still} at {radioPoint}, alert drawn {hud.HasPanelControl(Action.VisitReport,radioSerial)}");
                if (resumeBattle) field.Act(Action.Pause);
                yield return CenterFor(game.Map.Layout.home,2,true);
                Debug.Log($"CAMERA frame times: deltaTime {Time.deltaTime:F4}, unscaled {Time.unscaledDeltaTime:F4}");
                yield return Calm("at rest");
            }

            IEnumerable MomentumTails()
            {
                // 0. Momentum. macOS keeps sending scroll for up to a second after the
                // fingers leave a trackpad or Magic Mouse, decaying smoothly, and a
                // Magic Mouse is often slid while it runs. Played at 120 Hz like the
                // player's display. The tail may finish the zoom for a moment, never
                // run on for its whole length, and never slide the view: the ground
                // point under the cursor when the fingers lifted stays put.
                Time.captureFramerate=120;
                var slips=new List<string>();
                IEnumerator Momentum(string label,float[] fingers,float start,float decay,int every,Vector2 slide)
                {
                    // From the opening view each time, well inside both zoom limits.
                    yield return CenterFor(game.Map.Layout.home,15,true);
                    var at=Open(Centre()+new Vector2(-160,80));
                    foreach (float w in fingers) { yield return PointFor(at,w); }
                    // The fingers lift.
                    var mark=Mark(at);
                    var lifted=Seen(mark);
                    float span=rig.Span, pan=0;
                    var pose=(rig.Focus,rig.Span);
                    int frames=0, moving=0;
                    for (float w=start;Mathf.Abs(w)>=.005f || frames%every!=0;frames++)
                    {
                        bool send=frames%every==0;
                        Point(at+slide*Mathf.Min(1,frames/60f),send ? w : 0);
                        if (send) w*=decay;
                        yield return null;
                        if (!(rig.Focus,rig.Span).Equals(pose)) moving=frames+1;
                        pose=(rig.Focus,rig.Span);
                        pan=Mathf.Max(pan,(Seen(mark)-lifted).magnitude);
                    }
                    int tail=frames;
                    Point(at+slide);
                    for (int i=0;i<30;i++,frames++)
                    {
                        yield return null;
                        if (!(rig.Focus,rig.Span).Equals(pose)) moving=frames+1;
                        pose=(rig.Focus,rig.Span);
                        pan=Mathf.Max(pan,(Seen(mark)-lifted).magnitude);
                    }
                    float more=100*(1-rig.Span/span);
                    Debug.Log($"CAMERA momentum {label}: after the fingers lifted the view moved for {moving/120f:F2} s of a {tail/120f:F2} s tail, " +
                        $"zoomed {more:F1}% further and slid the lifted point {pan:F1} px ({lens.pixelWidth}x{lens.pixelHeight})");
                    if (pan>2) slips.Add($"{label}: the tail slid the view {pan:F1} px");
                    if (moving>36) slips.Add($"{label}: the tail kept the view moving for {moving/120f:F2} s");
                }
                yield return Momentum("trackpad flick, cursor still",new[]{.04f,.08f,.12f,.16f,.2f,.24f,.27f,.3f,.3f,.29f},.28f,.955f,1,Vector2.zero);
                yield return Momentum("Magic Mouse flick, mouse slid 420 px",new[]{.2f,.24f,.21f,.25f,.22f,.23f,.2f,.22f},.21f,.965f,1,new Vector2(400,-120));
                yield return Momentum("trackpad, tail events at 60 Hz, cursor slid 360 px",new[]{-.1f,-.15f,-.2f,-.18f,-.22f,-.2f},-.2f,.93f,2,new Vector2(-300,200));
                {
                    // Slow deliberate scrolling at 120 Hz: uneven small steps with gaps.
                    yield return CenterFor(game.Map.Layout.home,15,true);
                    var at=Centre();
                    float[] slow={.012f,0,.008f,.015f,0,.01f,.006f,.018f,0,.009f,.011f,0};
                    int slowDead=0, sent=0;
                    for (int i=0;i<144;i++)
                    {
                        float w=slow[i%slow.Length], span=rig.Span;
                        yield return PointFor(at,w);
                        if (w==0) continue;
                        ++sent;
                        if (rig.Span==span) ++slowDead;
                    }
                    Debug.Log($"CAMERA momentum slow deliberate scroll at 120 Hz: {sent-slowDead} of {sent} small steps zoomed");
                    if (slowDead>0) slips.Add($"{slowDead} of {sent} slow deliberate trackpad steps did not zoom");
                }
                Need(slips.Count==0,"momentum: "+string.Join(" | ",slips));
                Time.captureFramerate=60;
                yield return Calm("momentum tails");
            }

            IEnumerable LoseFocus()
            {
                // 1. Focus lost mid-drag (middle button), then with Option and the left
                // button, which only selects. The releases go to another app; Option must not stay held.
                var a=Centre();
                var b=Open(a+new Vector2(140,70));
                yield return PointFor(a);
                yield return PointFor(a,0,false,true);
                for (int i=1;i<=8;i++) { yield return PointFor(Vector2.Lerp(a,b,i/8f),0,false,true); }
                Need(rig.Grabbing,"a middle drag did not grab the ground");
                FieldGame.FocusOverride=false;
                for (int i=0;i<10;i++) { yield return PointFor(b+new Vector2(i*9,0),0,false,true); }
                FieldGame.FocusOverride=true;
                yield return null;
                var heldView=SteadyField();
                yield return PointFor(a,middle:true);
                yield return PointFor(b,middle:true);
                Need(!rig.Grabbing,"held middle button restarted a drag after refocus");
                heldView("Held middle button on refocus");
                yield return PointFor(a);
                yield return PointFor(a,middle:true);
                Need(rig.Grabbing,"fresh middle press after refocus did not grab");
                // This time the button is released elsewhere without another mouse report.
                yield return Away(2);
                Need(!rig.Grabbing && !mouse.middleButton.isPressed,"a drag survived a window switch");
                yield return Calm("focus lost mid-drag");
                SendKeys(Key.LeftAlt);
                yield return PointFor(a);
                yield return PointFor(a,0,true);
                for (int i=1;i<=6;i++) { yield return PointFor(Vector2.Lerp(a,b,i/6f),0,true); }
                Need(!rig.Grabbing && field.Dragging,"an Option drag did not select like any other");
                yield return Away(8);
                Need(!keyboard.altKey.isPressed && !mouse.leftButton.isPressed,"Option or the button stayed held after a window switch");
                yield return PointFor(a);
                yield return PointFor(a,0,true);
                Need(!rig.Grabbing && field.Dragging,"after a switch a plain click still dragged the camera");
                yield return PointFor(a);
                yield return Calm("focus lost mid Option drag");

                // 2. Focus lost mid-zoom: a trackpad stream runs on through the switch
                // and its momentum tail lands after it.
                spot=Centre();
                float before=rig.Span;
                for (int i=0;i<10;i++) { yield return PointFor(spot,.3f); }
                Need(rig.Span<before,"a trackpad stream did not zoom");
                FieldGame.FocusOverride=false;
                for (int i=0;i<6;i++) { yield return PointFor(spot,.3f); }
                FieldGame.FocusOverride=true;
                for (float w=.25f;w>.004f;w*=.8f) { yield return PointFor(spot,w); }
                yield return TrackpadAlive("focus lost mid-zoom");
                yield return Calm("focus lost mid-zoom");

                // 3. Focus lost mid-glide.
                yield return ActFor(Action.Enemy,frames:3);
                yield return Away(10);
                yield return Calm("focus lost mid-glide");

                // 4. Focus lost while following someone at 4x.
                var rider=squads[0];
                field.Selection.Clear();
                field.Selection.Add(rider);
                field.Act(Action.Speed);
                field.Act(Action.Inspect,0);
                game.Move(rider,rider.Position+new Vector2(30,10));
                yield return Frames(60);
                Need(field.Following && field.Fast,"I did not ride along at 4x");
                yield return Away(10);
                Need(!field.Following,"following survived a window switch");
                field.Act(Action.Speed);
                yield return Calm("focus lost mid-follow at 4x");

                // 5. A key let go while Command is down: macOS may never deliver the
                // release, so the key reads held. It must stop when Command comes up,
                // and the watchdog must notice the ignored key within a second or two.
                var d=Key.D;
                yield return HoldKeys(10,Inward());
                var pan=Inward()==d ? d : Key.A;
                yield return HoldKeys(5,pan,Key.LeftMeta);
                yield return HoldKeys(1,pan);
                var stuck=rig.Focus;
                float clock=Time.realtimeSinceStartup;
                for (int i=0;i<150 || Time.realtimeSinceStartup<clock+2.2f;i++) yield return null;
                Need(rig.Focus==stuck,"a key whose release was lost under Command kept panning");
                Need(rig.Alarm!=null && rig.Alarm.StartsWith("ignored"),"the watchdog missed a held key the camera ignored");
                yield return Calm("key release lost under Command");

                // 6. Command-Tab with keys and buttons held; the releases go to the switcher.
                SendKeys(Key.W,Inward(),Key.LeftShift);
                yield return PointFor(a,0,true,frames:10);
                yield return HoldKeys(1,Key.W,Inward(),Key.LeftShift,Key.LeftMeta);
                yield return HoldKeys(1,Key.W,Inward(),Key.LeftShift,Key.LeftMeta,Key.Tab);
                Need(!field.Dragging,"Command-Tab left a box drag running");
                yield return Away(20);
                Need(!keyboard.anyKey.isPressed && !mouse.leftButton.isPressed,"keys or buttons stayed held after Command-Tab");
                yield return Calm("Command-Tab with keys and a button held");
                // Control-Tab without leaving the window: the held key waits for a fresh press.
                pan=Inward();
                yield return HoldKeys(5,pan);
                yield return HoldKeys(1,pan,Key.LeftCtrl);
                yield return HoldKeys(1,pan,Key.LeftCtrl,Key.Tab);
                yield return HoldKeys(1,pan);
                stuck=rig.Focus;
                yield return Frames(30);
                Need(rig.Focus==stuck,"a key held through Control-Tab kept panning");
                yield return Calm("Control-Tab with a key held");
                // A Tab that reads held (its release went elsewhere) must not switch the
                // controls off when Option is held during a camera drag.
                yield return HoldKeys(1,Key.Tab);
                SendKeys(Key.Tab,Key.LeftAlt);
                yield return PointFor(a);
                yield return PointFor(a,middle:true);
                yield return PointFor(b,middle:true);
                Need(field.Live && rig.Grabbing,"a stuck Tab with Option held switched the camera off");
                Point(b);
                yield return Calm("Option drag with a stuck Tab");
            }

            IEnumerable WheelAndPanels()
            {
                // 7. Trackpad streams: a fast stream, a momentum tail and a slow stream
                // all zoom on every frame over the field; over the panel none of it
                // zooms, and the tail carried onto the field is quiet only briefly.
                yield return CenterFor(game.Map.Layout.home,1,true);
                spot=Centre();
                float before;
                int dead=0, steps=0;
                IEnumerator Stream(float wheel)
                {
                    float span=rig.Span;
                    yield return PointFor(spot,wheel);
                    ++steps;
                    if (rig.Span==span) ++dead;
                }
                for (int i=0;i<40;i++) yield return Stream(.1f);
                // The momentum tail finishes the zoom briefly, then stops (see case 0).
                int before7=dead, tailSteps=0;
                for (float w=.1f;w>.006f;w*=.9f,tailSteps++) yield return Stream(w);
                int tailZoomed=tailSteps-(dead-before7);
                dead=before7;
                steps-=tailSteps;
                for (int i=0;i<60;i++) yield return Stream(-.02f);
                Need(dead==0,$"{dead} of {steps} deliberate trackpad steps over the field did not zoom");
                Need(tailZoomed<=6+13,$"a momentum tail zoomed on {tailZoomed} of {tailSteps} frames");
                yield return Calm("trackpad stream with a momentum tail");
                // Deliver the shortcut, drag movement and wheel notch together, before
                // the canvas has had a frame to put the new panel under the pointer.
                foreach (var (key,page) in new[] {
                    (Key.B,Action.Recruit),(Key.Z,Action.Build),
                    (Key.L,Action.Traffic),
                    (Key.M,Action.Chart) })
                {
                    // The log is narrower than the order cards.
                    var log=hud.Drawer.center;
                    var at=page==Action.Chart ? spot : page==Action.Traffic ? new Vector2(log.x,hud.h-log.y)*hud.Scale : side;
                    Need(hud.Hit(at,out bool label).action==Action.Ground || label,$"{key} started over a panel");
                    yield return PointFor(spot,middle:true);
                    Need(rig.Grabbing,$"could not grab the field before {key}");
                    var focus=rig.Focus;
                    before=rig.Span;
                    SendKeys(key);
                    yield return PointFor(at,1,middle:true);
                    Canvas.ForceUpdateCanvases();
                    Need(hud.OpenPanel==page && hud.Hit(at,out label).action!=Action.Ground && !label &&
                        !rig.Grabbing && rig.Focus==focus && rig.Span==before &&
                        rig.Wheel==WheelKind.Swallowed,$"{key} let a drag or wheel through the opening panel: {hud.OpenPanel}, {hud.Hit(at,out label)} {label} at {at}, "+
                        $"grabbing {rig.Grabbing}, view {rig.Focus-focus} and {rig.Span-before:F3} m, wheel {rig.Wheel}");
                    SendKeys();
                    Point(spot);
                    hud.Fold();
                    yield return null;
                }
                SendKeys(Key.Z);
                yield return PointFor(spot,1);
                Need(hud.OpenPanel==Action.Build && rig.AppliedWheel!=0,"build shortcut blocked zoom beside the drawer");
                SendKeys();
                yield return PointFor(spot);
                var panel=hud.ControlCenter(Action.Blueprint,(int)Works.Depot);
                Need(hud.Hit(panel,out _).action!=Action.Ground,"no panel at the sidebar point");
                before=rig.Span;
                for (int i=0;i<20;i++) { yield return PointFor(panel,.2f); }
                Need(rig.Span==before,"scrolling over a panel zoomed the field");
                yield return PointFor(spot,-.02f);
                Need(rig.Span>before,"reversing off a panel swallowed the first field zoom");
                yield return PointFor(panel,.2f);
                for (float w=.15f;w>.004f;w*=.8f) { yield return PointFor(spot,w); }
                yield return TrackpadAlive("tail carried off a panel");
                yield return Calm("trackpad tail carried off a panel");
                before=rig.Span;
                yield return PointFor(hud.ControlCenter(Action.ToggleScore),1);
                Need(rig.Span<before,"the score plate swallowed the wheel");

                // 8. Scrolling during a glide stops the glide and zooms by one notch.
                yield return ActFor(Action.Enemy,frames:3);
                before=rig.Span;
                yield return PointFor(spot,1);
                Need(Mathf.Abs(rig.Span/before-Mathf.Exp(-.18f))<.01f,$"a notch during a glide zoomed {rig.Span/before:F3}");
                yield return Calm("scroll during a glide");
            }

            IEnumerable EdgesAndRotation()
            {
                // 9. Zoom to both limits at the corners of the district, and pan into an edge.
                foreach (var corner in new[]{ Vector2.zero,new Vector2(game.Map.Size.Width,game.Map.Size.Height),new Vector2(0,game.Map.Size.Height) })
                {
                    yield return CenterFor(corner,1);
                    var at=Open(new Vector2(lens.pixelWidth*.15f,lens.pixelHeight*.2f));
                    for (int i=0;i<30;i++) { yield return PointFor(at,3); Finite("zoom in at a corner"); }
                    Need(rig.Span==FieldCamera.Closest,$"zoom stopped short of the closest view ({rig.Span:F2})");
                    at=Open(new Vector2(lens.pixelWidth*.6f,lens.pixelHeight*.85f));
                    for (int i=0;i<40;i++) { yield return PointFor(at,-3); Finite("zoom out at a corner"); }
                    float widest=rig.Span;
                    Need(widest==rig.Widest,$"zoom stopped short of the full district ({widest:F2} of {rig.Widest:F2})");
                    for (int i=0;i<5;i++) { yield return PointFor(at,-3); }
                    Need(rig.Span==widest,"zoom passed the widest view");
                    Point(at);
                    yield return Calm($"zoom limits at {corner}");
                }
                rig.Center(new Vector2(game.Map.Size.Width,game.Map.Size.Height*.5f),true);
                var outward=Inward()==Key.D ? Key.A : Key.D;
                yield return HoldKeys(90,outward,Key.LeftShift);
                Finite("pan into an edge");
                yield return Calm("pan into an edge");

                // 10. Rotation while zooming and dragging: the keys take over from the drag.
                yield return CenterFor(middle,1,true);
                spot=Centre();
                float bearing=rig.Bearing;
                float before=rig.Span;
                yield return PointFor(spot,0,false,true);
                for (int i=0;i<30;i++)
                {
                    SendKeys(Key.E);
                    yield return PointFor(spot+new Vector2(i*5,i*2),.3f,false,true);
                }
                Need(rig.Bearing!=bearing && rig.Span<before,"rotation and zoom fought a drag");
                SendKeys(Key.Q);
                for (int i=0;i<10;i++) { yield return PointFor(spot,-.3f,false,true); }
                Point(spot);
                yield return Calm("rotate while zooming and dragging");
            }

            IEnumerable MinimapDrags()
            {
                // 11. Minimap drags, one across a window switch, one ended by a pan key.
                var chart=Vector2.zero;
                for (float x=0;x<lens.pixelWidth && chart==Vector2.zero;x+=12)
                for (float y=0;y<lens.pixelHeight;y+=12)
                {
                    var p=new Vector2(x,y);
                    if (hud.OverChart(p) && hud.Hit(p,out _).action==Action.Map) { chart=p; break; }
                }
                Need(chart!=Vector2.zero,"no minimap found");
                yield return PointFor(chart);
                yield return PointFor(chart,0,true);
                var centred=rig.Focus;
                for (int i=1;i<=5;i++) { yield return PointFor(chart+new Vector2(i*3,i*2),0,true); }
                Need(rig.Focus!=centred,"a minimap drag did not move the view");
                yield return Away(6);
                yield return Calm("focus lost mid minimap drag");
                yield return PointFor(chart);
                yield return PointFor(chart,0,true,frames:3);
                SendKeys(Inward());
                yield return PointFor(chart+new Vector2(6,6),0,true,frames:2);
                yield return HoldKeys(1);
                centred=rig.Focus;
                for (int i=1;i<=5;i++) { yield return PointFor(chart+new Vector2(6+i*3,6),0,true); }
                Need(rig.Focus==centred,"a minimap drag went on after a pan key ended it");
                Point(chart);
                yield return Calm("minimap drag ended by a pan key");
                yield return PointFor(chart,0,true);
                Need(field.DraggingMap,"minimap did not capture a fresh press");
                yield return PointFor(Open(new Vector2(lens.pixelWidth*.5f,lens.pixelHeight*.5f)),0,true);
                Need(field.DraggingMap,"a minimap drag ended on the bare field");
                var mapView=SteadyField();
                yield return PointFor(hud.ControlCenter(Action.Menu),0,true);
                yield return PointFor(chart+new Vector2(6,6),0,true);
                Need(!field.DraggingMap,"returning over the minimap resumed a cancelled drag");
                mapView("Minimap drag crossed the menu");
                yield return PointFor(chart);
            }

            IEnumerable LoseFollowedUnit()
            {
                // 12. Following someone who dies, then someone whose unit is wiped out.
                foreach (bool wholeUnit in new[]{ false,true })
                {
                    var squad=squads[wholeUnit ? 2 : 1];
                    field.Selection.Clear();
                    field.Selection.Add(squad);
                    yield return ActFor(Action.Inspect,0,frames:40);
                    Need(field.Following,"I did not ride along");
                    yield return ActFor(Action.Traffic);
                    Need(hud.Dispatches && field.Following,"opening the log interrupted the ride");
                    Section unit=null;
                    foreach (var s in game.Sections(1)) if (s.Id==squad.Id) unit=s;
                    Need(unit!=null,"no section behind "+squad.Call);
                    foreach (var person in wholeUnit ? unit.People : new[]{ unit.People[0] })
                        if (person.Health!=Condition.Dead) person.ResolveInjury(game.Map,true,0);
                    // The player learns of it by report, as in play.
                    game.AdvanceUntil(30*Production.TicksPerSecond,()=>squad.People[0].Condition==Condition.Dead);
                    Need(squad.People[0].Condition==Condition.Dead,"the death was never reported");
                    if (wholeUnit) game.AdvanceUntil(90*Production.TicksPerSecond,()=>squad.Archived(game.Ticks));
                    if (wholeUnit) Need(squad.Archived(game.Ticks),"the wiped-out unit was never archived");
                    yield return Frames(3);
                    Need(!field.Following,wholeUnit ? "following survived the unit's loss" : "following survived the person's death");
                    Need(hud.Dispatches,"loss of the followed person closed the log");
                    field.Act(Action.Traffic);
                    // Calm waits in wall time. A fast player can replace the fallen leader and hand
                    // command back to the new recruit before we inspect the original vacancy.
                    int leader=squad.LeaderSlot, vacancy=squad.Reports[0].Key;
                    bool holdVacancy=!wholeUnit && !field.Paused;
                    if (!wholeUnit)
                    {
                        Need(leader!=0 && squad.Reports[leader].CanFollow && squad.Reports[0].Condition==Condition.Dead,
                            $"missing reported handover at {game.Ticks}, leader {leader}, member {vacancy} {squad.Reports[0].Condition}");
                        if (holdVacancy) field.Act(Action.Pause);
                    }
                    // Measure the stop before selecting the squad starts a new camera glide.
                    yield return Calm(wholeUnit ? "followed unit destroyed" : "followed person died");
                    if (!wholeUnit)
                    {
                        Need(squad.LeaderSlot==leader && squad.Reports[0].Key==vacancy && !squad.Reports[0].CanFollow,
                            $"changed handover during pause at {game.Ticks}, leader {squad.LeaderSlot}, slot 0 {squad.Reports[0].Key}");
                        Need(!hud.HasPanelControl(Action.Inspect,0),"A fallen soldier's portrait still offered Follow");
                        field.Act(Action.Group,squad.Id);
                        if (hud.UnitDetails) field.Act(Action.ToggleUnit);
                        yield return Frames(3);
                        yield return Click(Action.FieldOrders);
                        Need(!hud.HasPanelControl(Action.Inspect,0),"More still offered Follow for the fallen leader");
                        yield return Click(Action.Inspect,leader);
                        Need(field.Following && field.SelectedPerson==leader,"Follow missed the new leader");
                        field.Act(Action.Group,squad.Id);
                        yield return PressKey(Key.I);
                        Need(field.Following && field.SelectedPerson==leader,"I missed the new leader");
                        int count=0;
                        for (int n=0;n<squad.Reports.Length;n++) if (squad.Reports[n].CanFollow) ++count;
                        for (int n=1;n<=count;n++)
                        {
                            yield return PressKey(Key.RightArrow);
                            Need(field.Following && field.SelectedPerson!=0 && (field.SelectedPerson==leader)==(n==count),
                                "Arrow lost the squad or cycled through a vacancy");
                        }
                        yield return PressKey(Key.I);
                        Need(!field.Following,"I did not leave Follow");
                        Debug.Log($"CAMERA I picked slot {leader} after handover, arrows cycled {count} people and I returned");
                        field.Act(Action.Group,squad.Id);
                        Need(!field.Following,"returning to the squad did not end Follow");
                        if (hud.UnitDetails) field.Act(Action.ToggleUnit);
                        if (holdVacancy) field.Act(Action.Pause);
                    }
                }
            }

            IEnumerable MenusDuringGestures()
            {
                // 13. Menus opened mid-gesture.
                spot=Centre();
                yield return PointFor(spot,0,false,true);
                var beforeDragMenu=SteadyField();
                Point(spot+new Vector2(20,0),0,false,true);
                yield return HoldKeys(2,Key.F1);
                beforeDragMenu("Guide opened mid-drag");
                Need(field.Modal && !field.Live && !rig.Grabbing,"the guide opened over a live drag");
                var centred=rig.Focus;
                for (int i=0;i<10;i++) { yield return PointFor(spot+new Vector2(40+i*8,0),.4f,false,true); }
                Need(rig.Focus==centred,"the camera moved under a menu");
                yield return HoldKeys(1);
                yield return HoldKeys(1,Key.F1);
                Point(spot);
                yield return Calm("guide opened mid-drag");
                var pan=Inward();
                yield return HoldKeys(5,pan);
                yield return HoldKeys(2,pan,Key.F1);
                yield return HoldKeys(2,pan);
                yield return HoldKeys(2,pan,Key.F1);
                SendKeys(pan);
                Need(!field.Modal,"F1 did not close the guide");
                var stuck=rig.Focus;
                yield return Frames(20);
                Need(rig.Focus==stuck,"a key held across the guide panned once it closed");
                yield return Calm("key held across the guide");
                var beforeGuide=SteadyField();
                yield return PressKey(Key.F1);
                yield return HoldKeys(1,pan);
                yield return HoldKeys(1,pan,Key.Escape);
                yield return HoldKeys(1,pan);
                Need(!field.Modal,"Escape did not leave the guide");
                beforeGuide("Pan first pressed in the guide");
                yield return HoldKeys(1);
                yield return HoldKeys(1,pan);
                Need(rig.Steered,"A fresh pan after the guide was ignored");
                yield return HoldKeys(1);
                yield return PointFor(spot);
                yield return PointFor(spot,0,true);
                yield return PointFor(spot+new Vector2(60,40),0,true);
                Need(field.Dragging,"no box drag to interrupt");
                yield return ActFor(Action.Restart,frames:2);
                yield return ActFor(Action.Back);
                Need(!field.Dragging,"a box drag survived the restart question");
                Point(spot+new Vector2(60,40));
                yield return Calm("restart question mid box drag");
            }

            IEnumerable ResizeAndStall()
            {
                // 14. Window size changes and a full-screen switch while scrolling and dragging.
                var shapes=new[]{ CaptureBuffer(1000,900),CaptureBuffer(1920,1080) };
                foreach (var shape in shapes)
                {
                    field.Act(Action.Tab,hud.Tab);
                    CaptureTarget(shape);
                    yield return Frames(2);
                    var resized=SteadyField();
                    hud.Fold();
                    yield return null;
                    resized("Close after resize");
                    yield return ActFor(Action.Tab,hud.Tab,frames:2);
                    resized("Reopen after resize");
                    spot=Centre();
                    yield return PointFor(spot,0,false,true);
                    for (int i=0;i<6;i++) { yield return PointFor(spot+new Vector2(i*7,i*3),.2f,false,true); }
                    Point(spot);
                    yield return Calm($"window {shape.width}x{shape.height}");
                }
                spot=Centre();
                yield return PointFor(spot,0,false,true);
                lens.rect=new Rect(0,0,0,0);
                for (int i=0;i<5;i++) { yield return PointFor(spot+new Vector2(i*9,0),.5f,false,true); }
                field.SendMessage("OnApplicationFocus",true);
                lens.rect=new Rect(0,0,1,1);
                CaptureTarget(target);
                yield return PointFor(spot);
                foreach (var shape in shapes) shape.Release();
                yield return Calm("full-screen switch");

                // 15. Very long and very short frames, and a stopped clock.
                var pan=Inward();
                SendKeys(pan);
                Time.captureFramerate=2;
                for (int i=0;i<6;i++)
                {
                    var from=rig.Focus;
                    yield return PointFor(spot,.3f);
                    Finite("half-second frames");
                    Need((rig.Focus-from).magnitude<(rig.Span*1.12f+5)*rig.ShiftBoost/20,"a long frame replayed the stall");
                }
                Time.captureFramerate=0;
                System.Threading.Thread.Sleep(500);
                yield return null;
                Finite("a real half-second stall");
                Time.captureFramerate=1000;
                for (int i=0;i<30;i++) { yield return PointFor(spot,.05f); Finite("millisecond frames"); }
                Time.captureFramerate=60;
                SendKeys();
                Point(spot);
                yield return Calm("long and short frames");
            }

            IEnumerable EndWhileDragging()
            {
                // 16. The battle ends mid-drag with a key held; Enter starts again and
                // the held key waits for a fresh press on the new field.
                var pan=Inward();
                SendKeys(pan);
                yield return PointFor(spot,0,false,true);
                Point(spot+new Vector2(30,0),0,false,true);
                // The lens goes to the deciding place and nowhere else: neither the drag nor the key moves it.
                var last=(rig.Focus,rig.Bearing,rig.Pivot,rig.Span);
                var ended=game;
                game.DeclareWinner(1);
                yield return Frames(3);
                Need(field.Holding ? rig.Bearing==last.Bearing && (rig.Focus-field.DecidedAt).sqrMagnitude<=(last.Focus-field.DecidedAt).sqrMagnitude :
                    last==(rig.Focus,rig.Bearing,rig.Pivot,rig.Span),"the end of the battle let a drag or a key move the field");
                Need(field.Modal && !field.Live && !rig.Grabbing,"the end of the battle left a gesture live");
                // A key pressed in the first half second was meant for the battle. Then the page listens.
                while (field.HandsOff>0) yield return null;
                // While the deciding place is held, the first key only ends the hold.
                if (field.Holding)
                {
                    yield return HoldKeys(2,pan,Key.Enter);
                    SendKeys(pan);
                    yield return null;
                    Need(!field.Holding && game==ended,"a key did not end the hold, or did more than that");
                }
                yield return HoldKeys(2,pan,Key.Enter);
                SendKeys(pan);
                while (field.Menu==Panel.Loading) yield return null;
                Need(game!=ended && !field.Modal,"Enter did not start a new battle");
                var stuck=rig.Focus;
                yield return Frames(20);
                Need(rig.Focus==stuck,"a key held through the end screen panned the new field");
                Point(spot);
                yield return Calm("end of battle mid-drag");
            }
        }
    }
}
#endif
