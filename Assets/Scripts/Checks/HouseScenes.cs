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
        static Assignment AwaitFortification(Structure house,int visit)
        {
            var job=game.WorksInProgress.Find(w=>w.Building==house);
            game.AdvanceUntil((90+game.WorkSeconds(job))*Production.TicksPerSecond,()=>house.Fortification>visit);
            return job;
        }

        static IEnumerator CheckFortification()
        {
            var house=game.Structures.Where(b=>b.Model=="Farm").OrderBy(b=>(b.Door-game.Own.Depot.Position).sqrMagnitude).First();
            var team=game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*6);
            var crew=game.Groups[team.Id];
            field.Act(Action.Group,crew.Id);
            yield return InspectFor(house.Center,false,60);
            mouse.MakeCurrent();
            IEnumerator HouseOrder()
            {
                var at=(Vector2)lens.WorldToScreenPoint(house.Center.World(game.Map.Natural(house.Center)+2));
                yield return PointFor(at,frames:2);
                var state=new LowLevel.MouseState { position=at };
                InputSystem.QueueStateEvent(mouse,state.WithButton(LowLevel.MouseButton.Right));
                yield return null;
                SendKeys();
                // A house is taken when the button comes up: let go where it was pressed, as a click does.
                yield return PointFor(at);
                yield return PointFor(new Vector2(1090,50));
            }
            float before=game.Supplies;
            yield return HouseOrder();
            Require(field.House==null && crew.Target==house.Id && game.WorksInProgress.Count==0 && game.Supplies==before
                ? null : "Right-click did not send the crew directly into free cover");
            game.AdvanceUntil(950,()=>house.Inside>=team.People.Length);
            Require(house.Inside==team.People.Length ? null : "Squad failed to enter");
            before=game.Supplies;
            int issued=crew.Issued;
            yield return ActFor(Action.Structure,house.Id);
            yield return Click(Action.Fortify);
            Require(game.WorksInProgress.Count==1 && game.Supplies==before-Structure.Price ? null : "Explicit fortification did not start one job");
            var job=game.WorksInProgress[0];
            game.AdvanceUntil(180*Production.TicksPerSecond,()=>job.Excavating);
            yield return null;
            Require(job.Building==house && job.Excavating && job.Progress>0 && crew.Issued==issued ? null :
                $"Fortification displaced the garrison or never started / {game.ExcavatorStatus(job)}");
            Save("CrewShelter");
            game.AdvanceUntil((5+game.WorkSeconds(job))*Production.TicksPerSecond,()=>house.Fortification!=0);
            Require(house.Fortification==1 && house.Inside==team.People.Length && crew.Issued==issued ? null : "Garrison lost during fortification");
        }

        static IEnumerator CheckAdaptation()
        {
            FirstDeliveries(1);
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && (house==null || (b.Door-game.Own.Depot.Position).sqrMagnitude<(house.Door-game.Own.Depot.Position).sqrMagnitude)) house=b;
            game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*8);
            mouse.MakeCurrent();
            yield return InspectFor(house.Center,false,60);
            var housePoint=lens.WorldToScreenPoint(house.Center.World(game.Map.Natural(house.Center)+4));
            yield return PointFor(housePoint);
            var houseView=SteadyField();
            yield return ActFor(Action.Structure,house.Id);
            houseView("Open house orders");
            yield return Click(Action.DismissHouse);
            Require(field.House==null ? null : "Close left house orders open");
            houseView("Dismiss house orders");
            yield return PointFor(housePoint);
            yield return ActFor(Action.Structure,house.Id,frames:4);
            houseView("Reopen house orders");
            foreach (var option in new[]{Works.Clinic,Works.Bunkhouse,Works.Depot,Works.Relay})
                Require(hud.HasPanelControl(Action.Adapt,(int)option)?null:"Missing conversion "+option);
            Save("HouseServices");
            yield return Click(Action.Adapt,(int)Works.Depot);
            Require(game.WorksInProgress.Count==1 && game.WorksInProgress[0].Type==Works.Depot &&
                game.WorksInProgress[0].Building==house ? null : "Depot conversion click missed");
            game.Cancel(game.WorksInProgress[0]);
            field.Act(Action.Build);
            yield return ActFor(Action.Blueprint,(int)Works.Clinic);
            Require(field.Mode==Tool.Build ? null : "Could not start conversion");
            yield return Escape();
            houseView("Cancel conversion");
            Require(field.Mode==Tool.Select && hud.OpenPanel==Action.Ground ? null : "Conversion did not close");
            field.Act(Action.Build);
            field.Act(Action.Blueprint,(int)Works.Clinic);
            var at=(Vector2)lens.WorldToScreenPoint(house.Center.World(game.Map.Natural(house.Center)+4));
            yield return PointFor(at,frames:10);
            Require(field.Conversion==house && field.Invalid==null?null:"No conversion preview "+field.Invalid);
            Save("Convert");
            yield return Click(at);
            Require(game.WorksInProgress.Count==1 && game.WorksInProgress[0].Conversion?null:"House click missed");
            Point(new Vector2(1100,50));
            game.AdvanceUntil(1400,()=>house.Service!=null);
            Require(house.Service?.Plan.Medical==true?null:"Medbay not completed");
            yield return SaveAfter(50,"Medbay");
            if (!field.Paused) field.Act(Action.Pause);
            var clinic=house.Service;
            var clinicView=SteadyField();
            yield return Click(Action.Care,game.Sites.IndexOf(clinic));
            clinicView("Medbay");
            Require(hud.Clinic==clinic && hud.HasPanelControl(Action.CareTeam,0)?null:"Missing medbay controls");
            game.Company.Supplies=500;
            game.Company.Personnel=0;
            yield return Click(Action.CareTeam);
            var ward=game.Wards.Of(clinic);
            Require(ward.Requested && ward.Order==null?null:"No waiting request for medic team / "+ward.Status);
            yield return PointFor(new Vector2(8,24));
            Save("CareWaiting");
            game.Company.Personnel=30;
            game.AdvanceTicks(25);
            Require(ward.Order!=null?null:"Medic team did not enter the FOB queue");
            yield return Click(Action.CareTeam);
            Require(!ward.Requested && game.Company.Supplies==500 && game.Company.Personnel==30?
                null:"Medical cover cancellation failed to restore resources");
            var outside=game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*27,"Willow");
            outside.Leader.Wound(false);
            game.AdvanceUntil(70,()=>game.Groups[outside.Id].Wounded!=0);
            var patient=game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*2).Leader;
            patient.Wound(false);
            game.AdvanceTicks(18);
            yield return Click(Action.CareTeam);
            yield return PointFor(new Vector2(8,24),frames:8);
            Require(ward.Treating>0 && ward.Patient==patient.Name && ward.Progress>0 && ward.Order!=null?
                null:"Medbay patient missing / "+ward.Patient+" / "+ward.Status);
            Save("CareTeam");
            yield return CompactStation("CareNarrow",Action.SendToCare,outside.Id);
            yield return Click(Action.SendToCare,outside.Id);
            Require(game.Groups[outside.Id].Pending && Vector2.Distance(game.Groups[outside.Id].Destination,clinic.Position)<game.Company.CareReach(clinic)?
                null:"Send here missed the medbay");
            var woundedSquad=game.Groups[outside.Id];
            // The same order again would change nothing, so it stops first.
            game.Stop(woundedSquad);
            int sentFromWard=woundedSquad.Issued;
            field.Act(Action.Back);
            yield return ActFor(Action.Group,outside.Id);
            Require(hud.Clinic==null && hud.DisplayedCare==clinic ? null : "Wounded squad did not offer the nearest medbay");
            yield return Click(Action.SendToCare,outside.Id);
            Require(hud.Clinic==null && field.First==woundedSquad && woundedSquad.Issued==sentFromWard+1 &&
                Skirmish.InCareRange(game.Company,clinic,woundedSquad.Destination,out _) ? null :
                $"Squad care shortcut missed the medbay: page {(hud.Clinic==null ? "closed" : "open")}, {field.First?.Call} selected, {woundedSquad.Issued-sentFromWard} new orders, "+
                $"to {woundedSquad.Destination}, {(woundedSquad.Destination-clinic.Position).magnitude:F1} m from the medbay, says {woundedSquad.Activity}");
            field.Act(Action.Care,game.Sites.IndexOf(clinic));
            game.AdvanceUntil(1200,()=>ward.Team!=null);
            Require(ward.Recovered>0 && ward.Team!=null?null:"Medbay did not recover patient and muster team");
            yield return SaveAfter(8,"CareReady");
            // The medics must reach the base before the ward can issue a move.
            var medics=ward.Team;
            game.AdvanceUntil(120*Production.TicksPerSecond,()=>ward.Team!=medics || medics.Issued!=0);
            Require(ward.Team==medics && medics.Staffing==ward.Request && medics.Issued>0 &&
                medics.Order==Intent.Move && Skirmish.InCareRange(game.Company,clinic,medics.Destination,out _)
                ? null : $"No medbay dispatch / {ward.Status} / {medics.Position} to {medics.Destination}");
            game.AdvanceUntil(1200,()=>ward.Team!=medics || Dispatched(medics));
            Require(hud.Clinic==clinic && ward.Team==medics ? null : "Lost the open medbay's team");
            yield return FirstLeg(medics,"CareFirstLeg");
            yield return PointFor(lens.WorldToScreenPoint(field.View.Anchor(medics)),frames:3);
            Require(field.Hovered==medics && hud.Clinic==clinic ? null : "Medics not hovered with the medbay open");
            Save("CareFirstLegHover");
            Point(new Vector2(8,24));
            field.Act(Action.Back);
            foreach (var type in new[]{Works.Bunkhouse,Works.Depot,Works.Relay})
            {
                var site=game.Prebuild(type);
                yield return InspectFor(site.Position,false,60);
                Save(type.ToString());
            }
        }

        // Crossing the door precedes reaching a post.
        static void WaitForPosts(Structure building,int expected,Section arriving=null)
        {
            for (int i=0;i<120*Production.TicksPerSecond && game.Winner==0;i++)
            {
                game.Tick();
                if (building.Inside!=expected || building.Holders.Count(p=>p is { AtPost:true })!=expected) continue;
                Debug.Log($"HOUSES {building.Name}: {expected} at posts after {(i+1)*Skirmish.Step:F1}s");
                return;
            }
            foreach (var p in building.Holders)
                if (p is { AtPost:false })
                    Debug.Log($"HOUSES waiting for {p.Team.Id}/{p.Slot} at {p.Position}, {p.Duty}, {p.IndoorPosition}");
            if (arriving!=null)
            {
                var report=game.Groups[arriving.Id];
                var routes=game.Map.Routes;
                Debug.Log($"HOUSES {report.Activity} / {report.Feedback} ordered {report.Issued}, received {arriving.LastReceived}, door {building.Door} open {routes.Free(building.Door,Travel.Foot)}");
                foreach (var p in arriving.People)
                    Debug.Log($"HOUSES {p.Slot}: {p.Position} to {p.Goal}, {p.Health} {p.Duty}, post {p.Post}, connected {routes.Reachable(p.Position,building.Door,Travel.Foot)}");
            }
            Require($"{building.Name} holds {building.Inside}/{expected}, {building.Holders.Count(p=>p is { AtPost:true })} at posts, winner {game.Winner}");
        }

        static IEnumerator Buildings()
        {
            FirstDeliveries(3);
            Require(game.Deploy(Role.Line,out var squad));
            Require(game.Deploy(Role.Line,out var extra));
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && (house==null || (b.Door-squad.Position).sqrMagnitude<(house.Door-squad.Position).sqrMagnitude)) house=b;
            if (!game.Garrison(squad,house) || !game.Garrison(extra,house)) throw new Exception("Hold order refused");
            int expected=Mathf.Min(house.Capacity,squad.People.Length+extra.People.Length);
            game.AdvanceUntil(90*Production.TicksPerSecond,()=>house.Inside>=expected);
            game.AdvanceSeconds(20);
            Require(house.Inside==expected ? null : $"Only {house.Inside}/{expected} reached {house.Name}");
            field.Act(Action.Group,squad.Id);
            rig.Inspect(house.Center,false);
            yield return SaveAfter(60,"Garrison");

            field.Selection.Clear();
            mouse.MakeCurrent();
            yield return Frames(40);
            var roof=lens.WorldToScreenPoint(house.Center.World(game.Map.Natural(house.Center)+3.6f));
            LowLevel.InputState.Change(mouse.position,(Vector2)roof);
            yield return SaveAfter(30,"Hover");

            for (int visit=0;visit<2;visit++)
            {
                Require(game.Refit(house,Works.Fortify).Error);
                AwaitFortification(house,visit);
                game.AdvanceSeconds(4);
            }
            LowLevel.InputState.Change(mouse.position,new Vector2(1100,250));
            yield return SaveAfter(30,"Fortified");

            house.Integrity=.34f;
            yield return SaveAfter(10,"Damaged");

            rig.Overview();
            yield return SaveAfter(60,"Holdings");

            // The other side takes a building; it shows only once seen.
            Structure held=null;
            for (int i=0;i<20*420 && held==null;i++)
            {
                game.Tick();
                foreach (var b in game.Structures) if (b.Side<0 && b.Inside>=3) held=b;
                if (i%(20*30)==0) Debug.Log($"BUILDINGS rival at {game.Seconds:F0} s: {game.Teams(-1).Count(s=>!s.Wiped)} units, {game.Structures.Count(b=>b.Side<0)} houses, most men in one {game.Structures.Where(b=>b.Side<0).Select(b=>b.Inside).DefaultIfEmpty().Max()}");
            }
            if (held==null) throw new Exception("Resident commander held no building");
            game.Move(squad,held.Door+(held.Door-held.Center).normalized*18);
            bool seen=false;
            for (int i=0;i<20*240 && !seen;i++)
            {
                game.Tick();
                foreach (var c in game.Headquarters.Contacts.Values) seen|=held.Contains(c.Position,.5f);
            }
            rig.Frame(held.Center);
            yield return SaveAfter(60,"Enemy");
            rig.Overview();
            yield return SaveAfter(60,"EnemyHeldBuildingOverview");

            // Freeze both empty posts before the first crew review. As in BuildingChecks,
            // stage the report and capture without waiting for another battle.
            if (!field.Paused) field.Act(Action.Pause);
            var rival=game.Prebuild(game.Foe,Works.Outpost);
            var lost=game.Prebuild(Works.Outpost);
            Require(rival?.Host!=null && lost?.Host!=null ? null : "No ground for both outposts");
            rival.Seen=true;
            lost.Lost=true;
            lost.Capture=1;
            Point(new Vector2(8,24));

            void CheckBadge(Site site,bool detail=true)
            {
                var mesh=hud.canvasRenderer.GetMesh();
                var uv=mesh.uv;
                var vertices=mesh.vertices;
                // Match submitted glyphs, including a duplicate with no hitbox.
                const int book=0,heavy=1;
                int After(int i,string text,int face)
                {
                    foreach (char c in text)
                    {
                        if (c==' ') continue;
                        if (i>=uv.Length) return -1;
                        // A line break takes the place of the separator between facts.
                        if (face==book && c=='·' && vertices[i].y<vertices[i-4].y) continue;
                        int pixel=hud.GlyphOffset(face,FieldHud.Index(c));
                        var glyph=new Vector2((pixel%2048)/2048f,1-(pixel/2048)/4096f);
                        if (uv[i]!=glyph) return -1;
                        i+=4;
                    }
                    return i;
                }
                string claim=site==rival?"Enemy":"Lost";
                string title=detail ? $"{site.Name} · {claim}" : site.Name;
                string report=detail ? $"No report · {site.Host.Capacity} posts · bunker" : claim;
                int first=-1,count=0;
                for (int i=0;i<uv.Length;i+=4)
                    if (After(i,site.Name,heavy)>=0) { first=i; ++count; }
                Require(count==1 ? null : $"{title} at {lens.pixelWidth}: {count} nameplates");
                int second=After(first,title,heavy);
                int end=second<0 ? -1 : After(second,report,book);
                Require(end>=0 && vertices[first].y>vertices[second].y ?
                    null : $"Expected {title} above {report} at {lens.pixelWidth}");
                var colors=mesh.colors32;
                Require(colors[first].a==colors[second].a ? null : $"{report} faded separately from {title}");

                void CheckRow(int i,(Action,int) expected)
                {
                    var center=(vertices[i]+vertices[i+2])*.5f;
                    Vector2 point=hud.canvas.worldCamera.WorldToScreenPoint(hud.rectTransform.TransformPoint(center));
                    var hit=hud.Hit(point,out bool label);
                    string row=$"{lens.pixelWidth} {title} {(i==first?"title":"report")} at {point}";
                    Require(label && hit==expected ? null : $"{row} expected field {expected}, got {hit} (field={label})");
                    Debug.Log($"{row} hits {hit}");
                }
                var host=(Action.Structure,site.Host.Id);
                var nameHit=site==rival ? (Action.Enemy,game.Foe.Sites.IndexOf(site)) : host;
                CheckRow(first,nameHit);
                // Each 64-texel glyph quad contains a 48-texel em. Check the drawn
                // baselines, including every continuation of the building report.
                float em=(vertices[first].y-vertices[first+2].y)*48/64;
                for (int i=second;i<end;i+=4)
                {
                    float step=vertices[i-4].y-vertices[i].y;
                    if (step==0) continue;
                    Require(step>=Mathf.Floor(em) ? null : $"{title} at {lens.pixelWidth}: {step} px between rows of {em} px type");
                    CheckRow(i,detail ? host : nameHit);
                }
            }

            // The reading floor can wrap a report that fits in one line at full size.
            var compact=CaptureBuffer(844,430);
            try
            {
                foreach (var buffer in new[]{target,compact})
                {
                    CaptureTarget(buffer);
                    foreach (var site in new[]{lost,rival})
                    {
                        yield return FrameFor(site.Position,30,5);
                        if (buffer==compact) Save(site==rival?"RivalPostCompact":"LostPostCompact",buffer);
                        else Canvas.ForceUpdateCanvases();
                        var size=hud.rectTransform.rect.size;
                        Require((size-new Vector2(buffer.width,buffer.height)).sqrMagnitude<1 ? null : $"Unexpected post HUD size {size}");
                        CheckBadge(site);
                    }
                }
                foreach (int span in new[]{54,60,62})
                {
                    yield return FrameFor(rival.Position,span,5);
                    Save("RivalPostSpan"+span,compact);
                    CheckBadge(rival,detail:false);
                }
            }
            finally
            {
                EndCapture(compact);
            }
        }

        // Four squads hold one two-storey farmhouse: the first pair takes windows on both
        // floors, the second fills the rest and spills outside. The roof lifts on the garrison with
        // the upper floor, then the ground floor under a hovered window. The house gets
        // sandbags and boards, two resident sections open fire and the garrison ducks
        // below the sills between rounds. Empty houses show their furnishings.
        // Two squads in one house and one in the street, picked with the mouse from every height the field is played at.
        static IEnumerator Inside()
        {
            var houses=game.Structures.Where(b=>b.Model=="Farm" && b.Holdable && b.Service==null && b.Inside==0)
                .OrderBy(b=>(b.Door-game.Own.Depot.Position).sqrMagnitude).Take(2).ToArray();
            var (house,empty)=(houses[0],houses[1]);
            var way=(house.Door-house.Center).normalized;
            var mates=new[]{(Role.Sniper,"Aspen"),(Role.AntiArmor,"Brook")}
                .Select(squad=>game.Groups[game.StageCheck(1,squad.Item1,house.Door+way*4,squad.Item2).Id]).ToArray();
            foreach (var mate in mates) Require(game.Garrison(mate,house) ? null : mate.Call+" was refused at the door");
            game.AdvanceUntil(120*Production.TicksPerSecond,()=>mates.All(g=>g.Garrison==house.Id && g.Held==g.Present));
            Require(mates.All(g=>g.Garrison==house.Id && g.Held==g.Present) ? null : "The squads never got into "+house.Name);
            if (!field.Paused) field.Act(Action.Pause);

            string at=null;
            string Chosen() => $"{at}: {(field.Selection.Count==0 ? "nobody" : string.Join(", ",field.Selection.Select(g=>g.Call)))} selected, {(field.House==null ? "no panel" : "panel of "+field.House.Name)}";
            void Expect(string what,bool panel,params Group[] squads) =>
                Require(field.House==house==panel && field.Selection.Count==squads.Length && squads.All(field.Selection.Contains) ? null : $"{what} · {Chosen()}");
            // Two clicks with this between them are two decisions, not one double click.
            IEnumerator Pause()
            {
                float until=FilmTime.Now+field.Prefs.DoubleClick.Value*.001f+.05f;
                while (FilmTime.Now<until) yield return null;
            }
            IEnumerator Nobody()
            {
                field.Selection.Clear();
                if (field.House!=null) field.Act(Action.DismissHouse);
                yield return PointFor(new Vector2(8,24));
                yield return Pause();
            }
            Vector2 On(Structure b,float height) => lens.WorldToScreenPoint(b.Center.World(b.Foundation+b.Height*height));
            // A spot of the house that no sign covers.
            Vector2 Wall(Structure b)
            {
                for (float height=.9f;height>0;height-=.1f)
                    if (On(b,height) is var p && hud.Hit(p,out _).action==Action.Ground && field.StructureUnder(p)==b) return p;
                Require($"{at}: signs cover all of {b.Name}");
                return default;
            }
            IEnumerator Around(Rect box)
            {
                yield return Drag(box.min,box.max);
                yield return PointFor(box.max,frames:2);
            }

            foreach (float span in new[]{24f,60f,110f,220f})
            {
                at=$"{span} m";
                yield return Nobody();
                yield return FrameFor(house.Center,span,60);
                // From high up the signs are larger than the house, and take the clicks for it.
                if (span<200) yield return Walls();
                yield return Signs();
            }

            // Pointing at the house opens it and moves the signs, so the free spot is looked for once more before the press.
            IEnumerator ClickWall(bool shift=false)
            {
                yield return PointFor(Wall(house),frames:20);
                yield return Click(Wall(house),shift);
            }

            IEnumerator Walls()
            {
                yield return ClickWall();
                Expect("One click on the wall takes the first squad",false,mates[0]);
                Save($"Inside{rig.Span:0}");
                yield return Pause();
                yield return ClickWall();
                Expect("The next click takes the next squad",false,mates[1]);
                yield return Pause();
                yield return ClickWall();
                Expect("Behind the last squad comes the house",true,mates[1]);
                yield return Click(Action.HoldFire);
                Require(field.House==null ? null : "An order on the strip only shut the house panel");
                // Only a squad that got the order shows this button, and it puts the squad back.
                yield return Click(Action.FireAtWill);

                yield return Nobody();
                yield return PointFor(Wall(house),frames:20);
                var quick=Wall(house);
                yield return Click(quick);
                yield return Click(quick);
                Expect("A double click takes everyone inside",false,mates);

                yield return Nobody();
                yield return ClickWall(shift:true);
                yield return ClickWall(shift:true);
                Expect("Shift adds one squad after the other",false,mates);

                yield return FrameFor(empty.Center,rig.Span,60);
                yield return Nobody();
                yield return Click(Wall(empty));
                Require(field.House==empty && field.Selection.Count==0 ? null : "A click on an empty house opens it · "+Chosen());
                yield return Escape();
                yield return FrameFor(house.Center,rig.Span,60);
            }

            IEnumerator Signs()
            {
                // Every sign at the house takes a hit as large as in the open, and answers in its middle.
                yield return Nobody();
                var open=hud.OpenSign;
                bool shared=hud.HouseSignShown(house);
                Require(shared || mates.All(g=>hud.CounterShown(g.Id)) ? null : at+": a squad in the house has no sign");
                for (int i=0;i<(shared ? 1 : mates.Length);i++)
                {
                    var sign=shared ? (Action.Structure,house.Id) : (Action.Unit,mates[i].Id);
                    yield return Nobody();
                    var size=hud.HitSize(sign);
                    Require(size.x>=open.x-.01f && size.y>=open.y-.01f ? null : $"{at}: {sign} is {size}, a sign in the open {open}");
                    yield return Click(sign.Item1,sign.Id);
                    Expect("The sign takes its squad",false,mates[i]);
                    if (!shared) continue;
                    yield return Pause();
                    yield return Click(sign.Item1,sign.Id);
                    Expect("The shared sign goes on to the next squad",false,mates[1]);
                }

                yield return Nobody();
                var corners=Enumerable.Range(0,8).Select(i=>(Vector2)lens.WorldToScreenPoint(house.Corner(i%4).World(house.Foundation+(i<4 ? 0 : house.Height)))).ToArray();
                var frame=Rect.MinMaxRect(corners.Min(p=>p.x),corners.Min(p=>p.y),corners.Max(p=>p.x),corners.Max(p=>p.y));
                // Start on open ground, beyond the signs.
                for (int i=0;i<20 && (hud.Hit(frame.min,out _).action!=Action.Ground || i==0);i++)
                    frame=Rect.MinMaxRect(frame.x-9,frame.y-9,frame.xMax+9,frame.yMax+9);
                frame=Rect.MinMaxRect(Mathf.Max(frame.x,9),Mathf.Max(frame.y,9),Mathf.Min(frame.xMax,lens.pixelWidth-9),Mathf.Min(frame.yMax,lens.pixelHeight-9));
                yield return Around(frame);
                Expect($"A box over the house takes everyone inside, let go over {hud.Hit(frame.max,out _).action}",false,mates);
            }
        }

        static IEnumerator Houses()
        {
            mouse.MakeCurrent();
            var away=new Vector2(1110,14);
            Point(away);
            FirstDeliveries();
            var squads=new Group[4];
            for (int n=0;n<squads.Length;n++)
            {
                AwaitRecruit(Role.Line);
                Require(game.Deploy(Role.Line,out squads[n]));
            }
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && (house==null || (b.Door-squads[0].Position).sqrMagnitude<(house.Door-squads[0].Position).sqrMagnitude)) house=b;
            Motion crossing=default;
            for (int n=0;n<squads.Length;n++)
            {
                Require(game.Garrison(squads[n],house) ? null : $"Squad {n} hold order refused");
                if (n!=1) continue;
                for (int i=0;i<20*120 && house.Inside<squads[0].People.Length+squads[1].People.Length;i++)
                {
                    game.Tick();
                    if (crossing.CrossingDoor) continue;
                    var pose=game.FriendlyMotion(squads[0],0,1);
                    if (pose.CrossingDoor && (pose.Position-house.Doorway).sqrMagnitude<1) crossing=pose;
                }
            }
            WaitForPosts(house,house.Capacity);
            int upstairs=0;
            for (int i=0;i<house.Capacity;i++) if (house.Holders[i]!=null && house.Holders[i].Inside && house.Storey(i)>1) ++upstairs;
            Require(house.Inside==house.Capacity && upstairs>=4 ? null : $"{house.Name} holds {house.Inside}/{house.Capacity}, {upstairs} upstairs");
            float early=FieldView.ContactAlpha(Mathf.Lerp(FieldView.ContactHold,FieldView.FadeEnd,.25f));
            float late=FieldView.ContactAlpha(Mathf.Lerp(FieldView.ContactHold,FieldView.FadeEnd,.75f));
            Require(FieldView.ContactAlpha(.1f)==1 && FieldView.ContactAlpha(FieldView.ContactHold)==1 &&
                early<1 && early>late && late>0 && FieldView.ContactAlpha(FieldView.FadeEnd)==0
                ? null : "Last-pose fade not bounded");
            Debug.Log($"HOUSES {house.Name}: {house.Inside}/{house.Capacity} inside, {upstairs} upstairs");

            Vector2 Window(int post) => lens.WorldToScreenPoint(house.Window(post).World(game.Map.Natural(house.Center)+house.Floor+house.Storey(post)+1.2f));
            int Find(bool upper) { for (int i=0;i<house.Capacity;i++) if ((house.Storey(i)>1)==upper) return i; return 0; }
            IEnumerator Shot(string name,Vector2 cursor,int frames=40)
            {
                Point(cursor);
                yield return SaveAfter(frames,name);
            }
            field.Act(Action.Group,squads[0].Id);
            yield return InspectFor(house.Center,false,60);
            yield return Shot("HouseUpper",Window(Find(true)));
            yield return Shot("HouseGround",Window(Find(false)));
            var outsideSquad=squads.First(s=>s.Present>s.Held);
            field.Act(Action.Group,outsideSquad.Id);
            yield return PointFor(Window(Find(false)),frames:2);
            var room=hud.ReportedRoom(house);
            int available=Mathf.Max(0,house.Capacity-squads.Where(g=>g.Garrison==house.Id).Sum(g=>g.Held));
            Require(room.HasValue && room.Value.free==available &&
                room.Value.outside==Mathf.Max(0,outsideSquad.Present-outsideSquad.Held-available) ?
                null : "Entry forecast disagreed with the garrison reports");
            Save("HouseCapacity");
            field.Act(Action.Group,squads[0].Id);
            // Close up, the camera looks at the upper floor, then the ground floor.
            var up=rig.North*6.5f;
            yield return InspectFor(house.Center+up,true,60);
            yield return Shot("HouseUpperClose",Window(Find(true)));
            yield return InspectFor(house.Center,true,60);
            yield return Shot("HouseGroundClose",Window(Find(false)));
            keyboard.MakeCurrent();
            int levels=house.RoofAccess ? 3 : 2;
            int Level() => field.View.LookingDownstairs(house) ? 0 : field.View.LookingAtRoof(house) ? 2 : 1;
            for (int toggle=0;toggle<levels;toggle++)
            {
                int level=Level();
                yield return HoldKeys(1,Key.V);
                yield return HoldKeys(20);
                Require(Level()==(level+1)%levels && field.Mode==Tool.Select ? null : "V did not switch occupied floors");
                if (Level()==2) Save("HouseRoofClose");
            }
            int lower=field.View.GlassIndices(house,false), upperCount=field.View.GlassIndices(house,true);
            Debug.Log($"SASH remaining indices ground={lower} upstairs={upperCount}");
            Require(lower==0 && upperCount==0 ? null : "Occupied window still has glazing");
            foreach (var other in game.Structures)
                if (other!=house && other.Model=="Farm" && other.Inside==0)
                    Require(field.View.GlassIndices(other,false)>0 ? null : "Shared glass changed on another house");
            var anchors=new List<(Group group,int index,Vector2 at)>();
            foreach (var group in squads)
                for (int i=0;i<group.People.Length;i++)
                    if (game.FriendlyMotion(group,i,1).Building==house.Id)
                        anchors.Add((group,i,field.View.Member(group,i).Ground()));
            Require(anchors.Count==house.Capacity ? null : $"Only {anchors.Count} window anchors");
            float movement=0;
            for (int n=0;n<180;++n)
            {
                yield return null;
                foreach (var anchor in anchors)
                    movement=Mathf.Max(movement,(field.View.Member(anchor.group,anchor.index).Ground()-anchor.at).magnitude);
            }
            Debug.Log($"SASH maximum planted movement {movement:F3} m");
            Require(movement<=.16f ? null : "Foot sliding at window");
            int overflow=0;
            foreach (var group in squads)
            for (int i=0;i<group.People.Length;i++)
            {
                var m=game.FriendlyMotion(group,i,1);
                if (m.Building>=0) continue;
                ++overflow;
                Debug.Log($"HOUSES overflow {group.Id}/{i}: {m.Pose} {m.Stance} {(m.Position-house.Center).magnitude:F1} m from the centre");
            }
            Require(overflow>0 && overflow+house.Inside==squads.Sum(g=>g.People.Length) ? null : $"Unexpected overflow: {overflow}");
            field.Selection.Clear();
            rig.Frame(house.Center);
            yield return Shot("HouseOverflow",away,60);
            // The floor chosen with V outlasts eight seconds of looking elsewhere. After that the pointer opens floors again.
            yield return Frames(9*Mathf.Max(30,Time.captureFramerate),()=>field.OpenRoofs.Contains(house.Id));

            // Exercise the same projected marks on an occupied, rotated facade.
            var outward=(house.Door-house.Center).normalized.World(0);
            float ground=game.Map.Natural(house.Center);
            Vector3 Front(float x,float y) => house.ToWorld(new Vector2(x,-house.Half.y)).World(ground+y);
            var normal=(house.ToWorld(Vector2.down)-house.Center).World(0).normalized;
            bool Supported(float depth) => field.View.WallClearance(house.Id,Front(1,1.8f)+normal*depth,normal,.01f)>0;
            Require(!Supported(.0025f) && Supported(.0015f) && !Supported(-.0025f) && Supported(-.0015f)
                ? null : "Rotated plaster lost the 2 mm impact tolerance on one side");
            bool Stamp(float x,float y,float size=0,float depth=.5f)
            {
                var p=Front(x,y);
                var shot=new Shot(p+outward*4,p-outward*depth,1,game.Ticks,false,true,Weapon.Rifle,Strike.Wall,wallId:house.Id);
                return field.View.MarkForCheck(shot,size);
            }
            Require(!Stamp(0,1.7f) && !Stamp(-1.947f,1.8f) && !Stamp(1.947f,1.8f,.7f)
                ? null : "Mark attached to door or window");
            Require(!Stamp(1,10) && !Stamp(1,1.8f,0,-.15f) ? null : "Mark extrapolated or clamped onto facade");
            Require(!Stamp(1.6f,4.7f) && Stamp(0,4.7f) ? null : "Upper wall or sash misidentified");
            Require(Stamp(-1,1.8f) && Stamp(1,1.8f) && Stamp(-1.947f,.92f,.7f) && Stamp(.59f,1.65f,.7f)
                ? null : "Solid plaster missing on occupied house");
            field.SetPhase(field.Phase+.1f);
            yield return Frames(2);
            int marks=field.View.VisibleWallSectors(house.Id);
            Require(marks>=48 ? null : $"Only {marks} visible wall sectors");
            var oldPosition=lens.transform.position;
            var oldRotation=lens.transform.rotation;
            float oldSize=lens.orthographicSize, oldFov=lens.fieldOfView;
            var look=(Vector3.down*.25f-outward).normalized;
            lens.transform.SetPositionAndRotation(Front(0,2.2f)-look*8,Quaternion.LookRotation(look));
            PhotoSize(3.9f,8);
            Save("WallMarks");
            Require(crossing.CrossingDoor ? null : "Missing entrance crossing");
            field.View.ReplayEntry(house,crossing);
            Require(!Stamp(0,1.7f,.7f) && field.View.VisibleWallSectors(house.Id)==marks ? null : "Mark on open door");
            Save("WallOpen");
            lens.transform.SetPositionAndRotation(oldPosition,oldRotation);
            (lens.orthographicSize,lens.fieldOfView)=(oldSize,oldFov);

            for (int visit=0;visit<2;visit++)
            {
                Require(game.Refit(house,Works.Fortify).Error);
                var job=AwaitFortification(house,visit);
                Require(house.Fortification==visit+1 ? null :
                    $"House work stalled on visit {visit+1} at {job.Progress:P0}");
                game.AdvanceSeconds(4);
                field.Act(Action.Group,squads[0].Id);
                yield return InspectFor(house.Center,true,50);
                yield return Shot(visit==0 ? "HouseSandbags" : "HouseBunkered",Window(Find(false)));
                Require(field.View.VisibleWallSectors(house.Id)==0 ? null : "Wall marks floating in cutaway");
            }

            bool Showing(int level) => field.OpenRoofs.Contains(house.Id) && Level()==level;
            string Seen() => $", but {(field.OpenRoofs.Contains(house.Id) ? "open" : "closed")} at level {Level()} with the pointer on {(field.HoveredStructure==house ? "it" : field.HoveredStructure?.Name ?? "nothing")}";
            Require(Showing(0) ? null : "Expected the ground floor before the house encounter"+Seen());
            // The downstairs cut hides the upper figures and stops sampling their poses.
            // Open both storeys before the encounter, then cut downstairs on pause.
            IEnumerator ShowFloor(bool upper)
            {
                yield return CenterFor(upper ? house.Center+up : house.Center,40);
                // A window that slides under a resting pointer is not chosen, so the view comes to rest first and then the pointer goes there.
                yield return PointFor(Window(Find(upper)),frames:40);
                yield return posed;
            }
            field.Act(Action.Pause);
            yield return ShowFloor(true);
            Require(Showing(1) ? null : "Expected the upper floor before the house encounter"+Seen());
            field.Act(Action.Pause);

            // Press opposite corners so the two pairs of walls have independent
            // contacts. One patrol can be down before the other wings react.
            for (int i=1;i<4;i+=2)
            {
                var corner=house.Corner(i);
                var front=(corner-house.Center).normalized;
                var enemy=game.StageCheck(-1,Role.Line,corner+front*11);
                foreach (var p in enemy.People) p.Facing=-front;
            }
            int most=0, fired=0, together=0, firstFrame=-1;
            for (int frame=0;frame<2400;frame++)
            {
                yield return Drawn();
                int tick=game.Ticks;
                int ducked=0, firing=0;
                float strain=0;
                foreach (var h in house.Holders)
                {
                    if (h is not { AtPost:true, Mobile:true } || h.Team.Side!=game.Viewer || house.IsRoof(h.Post)) continue;
                    var pose=game.FriendlyMotion(game.OwnGroups[h.Team.Id],h.Slot,1);
                    if (pose.Pose!=Duty.Holding || pose.Diving || pose.Throwing) continue;
                    if (pose.Ducked) ++ducked;
                    else if (pose.Firing) ++firing;
                    strain=Mathf.Max(strain,h.Strain);
                }
                most=Mathf.Max(most,ducked);
                fired=Mathf.Max(fired,firing);
                if (firing>0) together=Mathf.Max(together,ducked);
                if (ducked>=3 && firing>=1 && Showing(firstFrame<0 ? 1 : 0))
                {
                    if (firstFrame>=0)
                    {
                        if (frame-firstFrame<150) continue;
                        Save("HouseFirefightLate");
                        break;
                    }
                    field.Act(Action.Pause);
                    // This pause lands after the canvas drew. Refresh it without advancing the pose.
                    hud.SetVerticesDirty();
                    Save("HouseFirefightUpper");
                    yield return ShowFloor(false);
                    Require(field.Paused && Showing(0) && game.Ticks==tick ? null :
                        $"House cutaway at level {Level()}, tick {game.Ticks}, expected downstairs at {tick}");
                    Save("HouseFirefight");
                    firstFrame=frame;
                    Debug.Log($"HOUSES firefight both floors at tick {tick}: {ducked} down below the sills, {firing} firing, most strain {strain:F2}");
                    field.Act(Action.Pause);
                }
            }
            Require(firstFrame>=0 ? null : $"no firefight from cover: at most {most} ducked, {fired} firing, {together} ducked during firing, floor {Level()}, house {house.Inside}, winner {game.Winner}, span {rig.Span}, time {game.Seconds}");
            // The staged visitors are near the yard. Freeze the simulation for
            // the architecture tour so a match-end panel cannot hide the rooms.
            Require(game.Winner==0 ? null : "House scenario ended before inspection");
            if (!field.Paused) field.Act(Action.Pause);
            yield return InspectFor(house.Window(Find(false)),true,40);
            yield return Shot("HouseWindow",Window(Find(false)),20);

            // Sample the new street, village, industrial and commercial models
            // alongside the original district buildings on the same trip.
            field.Selection.Clear();
            foreach (var model in new[]{"Farm","Mill","Barn","GoodsHall","Tenement","Schoolhouse","LoomWorks","PostOffice"})
            {
                Structure empty=null;
                foreach (var b in game.Structures)
                    if (b.Model==model && b!=house && b.Inside==0 && !b.Collapsed) { empty=b; break; }
                if (empty==null) continue;
                rig.Inspect(empty.Center,false);
                if (empty.Plan!=null) yield return Shot(model+"Exterior",away,60);
                else yield return Frames(60);
                // Hover an upstairs window for the upper floor, a ground one for below.
                for (int floor=empty.TwoStorey ? 1 : 0;floor>=0;floor--)
                {
                    // A window can project under the sidebar or another roof.
                    // Verify the actual hover before saving an interior view.
                    bool opened=false;
                    for (int post=0;post<empty.Capacity;++post)
                    {
                        if (empty.Level(post)!=floor || !empty.Available(post)) continue;
                        var at=lens.WorldToScreenPoint(empty.Window(post).World(game.Map.Natural(empty.Center)+empty.Floor+empty.Storey(post)+1.2f));
                        yield return PointFor((Vector2)at,frames:4);
                        if (field.HoveredStructure!=empty) continue;
                        if (empty.TwoStorey && field.View.LookingDownstairs(empty)!=(floor==0)) continue;
                        opened=true;
                        yield return Shot(model+(floor==1 ? "RoomsUpper" : "Rooms"),(Vector2)at);
                        break;
                    }
                    Require(opened ? null : $"Could not inspect {empty.Name}, floor {floor}");
                }
            }
            foreach (var terrace in game.Structures)
            {
                if (!terrace.RoofAccess || terrace.Inside!=0) continue;
                rig.Inspect(terrace.Center+rig.North*6.5f,true);
                yield return Shot("TerraceExterior",away,60);
                break;
            }
            rig.Overview();
            yield return PointFor(away,frames:60);
            Require(rig.Wide ? null : "House capture never reached district zoom");
            int interiors=0;
            foreach (var r in FindObjectsByType<MeshRenderer>())
                if (r.enabled && r.name.Contains("_Rooms")) ++interiors;
            Debug.Log($"HOUSES district view draws {interiors} interiors");
            Require(interiors==0 ? null : $"{interiors} interiors drawn at district zoom");

            // At district zoom the panes themselves are too small to see.
            // Check the lamps that light the ground through a repair.
            var farm=game.Structures.First(b=>b.Integrity==1 && b.Fortification==0 && b.Inside==0 && field.View.Lamplit(b));
            foreach (float health in new[]{.65f,.4f,.15f,1f})
            {
                farm.Integrity=health;
                yield return Drawn();
                Require(field.View.Lamplit(farm)==!farm.Damaged ? null : $"Incorrect window light at integrity {health}");
            }
            Debug.Log("HOUSES window light survived minor damage, went out with the glass and returned on repair");

            // Both facades lose their front upper corner in the same frame.
            // Repair makes the plaster usable again without reviving old holes.
            var walls=game.Structures.Where(b=>(b.Model is "Farm" or "Mill") &&
                b.Integrity==1 && b.Fortification==0 && b.Inside==0).Take(2).ToArray();
            bool UpperMark(Structure b)
            {
                var p=b.ToWorld(new Vector2(2.5f,-b.Half.y)).World(game.Map.Natural(b.Center)+4.6f);
                var axis=(b.ToWorld(Vector2.down)-b.Center).World(0);
                return field.View.MarkForCheck(new Shot(p+axis,p-axis,1,game.Ticks,false,true,Weapon.Rifle,
                    Strike.Wall,wallId:b.Id),0);
            }
            foreach (var b in walls) Require(UpperMark(b) ? null : $"Missing upper plaster on {b.Name}");
            var counts=walls.Select(b=>field.View.VisibleWallSectors(b.Id)).ToArray();
            foreach (var b in walls) b.Integrity=.4f;
            yield return Drawn();
            for (int i=0;i<walls.Length;i++)
            {
                var b=walls[i];
                Require(!UpperMark(b) && field.View.VisibleWallSectors(b.Id)<counts[i] ? null : $"Mark over breach on {b.Name}");
                counts[i]=field.View.VisibleWallSectors(b.Id);
                b.Integrity=1;
            }
            yield return Drawn();
            for (int i=0;i<walls.Length;i++)
                Require(field.View.VisibleWallSectors(walls[i].Id)==counts[i] && UpperMark(walls[i])
                    ? null : $"Repair retained old wall marks or lost support on {walls[i].Name}");

            // After the farmhouse fight the rival can already cover the market.
            // Test entry and collapse on a fresh street with no other orders.
            Fresh(new MatchRules(BattleMode.Conquest,versus:true));
            yield return null;
            var bazaar=game.Structures.Single(b=>b.Model=="GrandBazaar");
            var guards=game.StageCheck(1,Role.Line,bazaar.Door+new Vector2(10,-2));
            var unit=game.Groups[guards.Id];
            Require(game.Garrison(unit,bazaar) ? null : "Grand bazaar hold order refused");
            WaitForPosts(bazaar,guards.People.Length,guards);
            field.Act(Action.Group,guards.Id);
            rig.Inspect(bazaar.Center,false);
            yield return Shot("GrandBazaarGarrison",away,60);
            Require(field.OpenRoofs.Contains(bazaar.Id) && guards.People.All(p=>p.Building==bazaar && p.AtPost)
                ? null : "Could not inspect the Grand bazaar garrison");

            field.Selection.Clear();
            bazaar.BreakOrigin=bazaar.Doorway;
            bazaar.PendingDamage=1;
            game.AdvanceUntil(15*Production.TicksPerSecond,()=>bazaar.Collapsed);
            Require(bazaar.Collapsed && bazaar.Inside==0 && guards.Garrison==null
                ? null : "Collapsed Grand bazaar still holds a garrison");
            foreach (var p in guards.People)
                Require(!p.Inside && p.Building==null && game.Map.Routes.Reachable(p.Position,bazaar.Door,Travel.Foot)
                    ? null : $"Guard {p.Slot} stranded at {p.Position} after the Grand bazaar collapsed");
            yield return Shot("GrandBazaarCollapsed",away);
            // Wait for the last wave of dust to clear the far side of the building.
            game.AdvanceSeconds(7);
            yield return Shot("GrandBazaarSettled",away);
            var debris=FindObjectsByType<MeshRenderer>().FirstOrDefault(r=>r.enabled && r.name.EndsWith("_Rubble") &&
                (r.bounds.center.Ground()-bazaar.Center).sqrMagnitude<.01f);
            bool Blocked(float y) => ShotPath.Crosses(game.Map,bazaar,bazaar.Door.World(y),bazaar.Center.World(y));
            // The heap runs out beyond the walls and rises to a ridge. A round meets it as high as the law says it lies on that way.
            float crest=float.MinValue, stops=float.MinValue;
            for (int i=0;i<=40;i++)
            {
                var at=Vector2.Lerp(bazaar.Door,bazaar.Center,i/40f);
                crest=Mathf.Max(crest,game.Map.Natural(at)+bazaar.HeapUnder(at,60));
            }
            for (float y=game.Map.Natural(bazaar.Center);y<crest+6;y+=.05f) if (Blocked(y)) stops=y;
            string heap=$"heap to {crest:F2} m by the law, a round is stopped up to {stops:F2} m, drawn "+
                (debris ? $"{debris.name} to {debris.bounds.max.y:F2} m, half {debris.localBounds.extents}" : "without a rubble mesh")+$", walls {bazaar.Half}, runs out {bazaar.Toe:F2} m";
            Debug.Log("HOUSES Grand bazaar: "+heap);
            Require(bazaar.Spill>0 ? Mathf.Abs(stops-crest)<.35f ? null : "Settled Grand bazaar: "+heap :
                debris && (debris.localBounds.extents.Ground()-bazaar.Half).sqrMagnitude<.01f && Mathf.Abs(stops-debris.bounds.max.y)<.1f
                ? null : "Settled Grand bazaar: "+heap);
        }
    }
}
#endif
