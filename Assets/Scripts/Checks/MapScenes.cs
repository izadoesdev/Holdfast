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
        // Whoever builds the city's picture comes to rest: with a still camera nothing is laid out, however much of the city the
        // camera has seen, whatever was hit and wherever somebody looked in.
        static IEnumerator QuietMasons()
        {
            yield return Deploy(District.Fallujah);
            if (!field.Paused) field.Act(Action.Pause);
            var view=field.View;
            var town=game.Structures.Where(static s => s.City!=null).ToArray();
            Vector2 low=town.Aggregate(town[0].Center,static (v,s) => Vector2.Min(v,s.Center)), high=town.Aggregate(town[0].Center,static (v,s) => Vector2.Max(v,s.Center));
            for (int i=0;i<9;i++)
            {
                rig.Frame(new(Mathf.Lerp(low.x,high.x,(i%3+.5f)/3),Mathf.Lerp(low.y,high.y,(i/3+.5f)/3)),400);
                yield return Frames(300,()=>view.CityAtRest);
            }
            var at=(low+high)*.5f;
            var hurt=town.OrderBy(s => (s.Center-at).sqrMagnitude).Take(11).ToArray();
            foreach (var house in hurt) house.Integrity=.5f;
            foreach (float span in new[]{60f,150f,400f,900f,60f})
            {
                rig.Frame(at,span);
                yield return Frames(10);
                yield return Frames(900,()=>view.CityAtRest);
                Require(view.CityAtRest ? null : $"the city is still being built {span:F0} m wide: {view.CityReport()}");
                int begun=view.CityBegun;
                yield return Frames(60);
                Require(view.CityBegun==begun ? null : $"{view.CityBegun-begun} pieces of the city built again in 60 still pictures {span:F0} m wide: {view.CityReport()}");
                Debug.Log($"MASONS {span:F0} m: {view.CityReport()}");
                hurt[0].Integrity=1; // One is repaired and goes back into its block.
            }
        }

        static IEnumerator Terrain()
        {
            field.View.CheckGround();
            TerrainPace(game.Map.Layout);
            yield return Poses(trench:true);
            field.View.CheckGround();
            yield return Casualties(hillside:true);
        }

        static IEnumerator Sunlight()
        {
            // -daylight-map Foundry looks at the other district, whose sun stands lower.
            if (Value("-daylight-map") is {} place) yield return Deploy(Enum.Parse<District>(place));
            yield return Daylight();
        }

        static IEnumerator DistrictCheck(bool foundry)
        {
            if (Flag("-memory"))
            {
                yield return Memory();
                yield break;
            }
            var selection=foundry ? District.Foundry : District.RedSalt;
            string name=selection.ToString();
            yield return ActFor(Action.Setup);
            var pick=hud.ControlCenter(Action.District,(int)selection);
            var hit=hud.Hit(pick,out _);
            Require(hit==(Action.District,(int)selection) ? null : "District selector blocked");
            field.Act(hit.action,hit.value);
            yield return ActFor(Action.ChangeMode,(int)BattleMode.TownControl);
            Save(name+"Setup");
            var small=CaptureBuffer(844,390);
            CaptureTarget(small);
            yield return Frames(4);
            var deploy=hud.ControlCenter(Action.Deploy);
            Require(hud.Hit(deploy,out bool label).action==Action.Deploy && !label ? null : "Compact deployment blocked");
            Save(name+"Compact",small);
            CaptureTarget(target);
            field.Act(Action.Deploy);
            while (field.Menu==Panel.Loading) yield return null;
            yield return Frames(12);
            var loaded=game.Map.Layout;
            int beds=game.Own.Beds;
            Require(loaded.Id==selection && game.Towns.Count==5
                ? null : $"{loaded.Id}, {game.Towns.Count} towns, {game.OpeningCount} units at deployment");
            CheckOpening();
            yield return OpeningRoute(game.Towns.First(town=>town.Center==game.ForwardObjective(game.Viewer)),name);
            rig.Overview();
            yield return SaveAfter(110,name+"Overview");
            rig.Center(game.Towns[2].Center,true);
            yield return SaveAfter(12,name+"Centre");
            var gate=game.Towns[4].Center;
            yield return CenterFor(gate,12,true);
            Require((rig.Focus-gate).sqrMagnitude<1 ? null : "Final district outside camera bounds");
            Save(foundry ? "FoundryHeights" : "RedSaltEastGate");
            var thin=field.View.Thin(FieldView.WorksPaint);
            var veil=field.View.VeilOf(thin);
            Require(thin && veil && thin==field.View.Thin(FieldView.WorksPaint) ? null : "Contact paint was not shared");
            field.Act(Action.Menu);
            field.Act(Action.Restart);
            field.Act(Action.Confirm);
            while (field.Menu==Panel.Loading) yield return null;
            CaptureTarget(small);
            yield return Frames(4);
            CheckOpening();
            Save(name+"Restart",small);
            EndCapture(small);
            Require(game.Map.Layout.Id==loaded.Id && game.Own.Beds==beds ? null : "Restart changed district or beds");
            Require(!thin && !veil && field.View.Thin(FieldView.WorksPaint) ? null : "Contact paint did not renew on restart");
            if (foundry)
            {
                yield return FoundryStreets();
                yield return FoundryAftermath();
                yield return CraterCrossing();
                var deck=game.Bridges.First(b=>b.Open && !b.Temporary);
                var pair=game.StageCheck(game.Viewer,Role.Sniper,deck.Center);
                if (field.Minimal) yield return PressKey(Key.F2);
                field.Act(Action.Group,pair.Id);
                yield return Settle(deck.Center,18);
                Require(!field.Minimal && field.First?.Id==pair.Id && deck.Contains(pair.Position,deck.HalfWidth)
                    ? null : "No selected team on the bridge deck");
                yield return SavePosed("BridgeSelection");
                Passed("Headless check passed: Foundry setup, restart, demolition, structural fire, bridge and crater crossings");
                yield break;
            }
            using var market=DetailFilm.Open("SaltMarket");
            if (market!=null)
            {
                yield return CleanView();
                if (field.Paused) field.Act(Action.Pause);
                var battle=game;
                var crossing=battle.Towns[2].Center;
                var bazaar=crossing+new Vector2(-20,9);
                rig.Frame(bazaar,18);
                // The freight road passes the hall. Infantry approach through the south gate.
                var truck=battle.StageCheck(1,Role.Hauler,crossing+new Vector2(-22,-1));
                var foot=battle.StageCheck(1,Role.Line,crossing+new Vector2(2,-11));
                int staged=battle.Ticks;
                yield return Frames(60,()=>battle.Ticks!=staged);
                Require(battle.Ticks>staged ? null : "Salt Market clock did not start");
                var start=truck.Position;
                Require(battle.Move(battle.Groups[truck.Id],crossing+new Vector2(24,1)) ? null : "Freight road blocked");
                // Start the tracking shot on actual movement, after the driver's radio delay.
                yield return Frames(360,()=>!(truck.Position.x<start.x+.5f));
                Require(truck.Position.x>=start.x+.5f ? null : $"Market truck never departed {start}");
                // The driver's first report can arrive after the opening survey.
                field.Act(Action.Pause);
                yield return SettleSurvey();
                field.Act(Action.Pause);
                Require(battle.Move(battle.Groups[foot.Id],crossing+new Vector2(-3,17),true) ? null : "South gate blocked");
                using var pace=new FilmPace();
                market.StartSound();
                for (int i=0;i<360;i++)
                {
                    float t=Mathf.SmoothStep(0,1,i/239f);
                    var road=Vector2.Lerp(bazaar,crossing+Vector2.right*5,t)-rig.North*(.75f+10*t*(1-t));
                    // Pull out from the crossing to show all four market quarters.
                    float pull=Mathf.SmoothStep(0,1,(i-210)/134f);
                    yield return FrameFor(Vector2.Lerp(road,crossing,pull),(18+7*t)*Mathf.Pow(5.6f,pull),1);
                    yield return market.Record(true);
                    if (i==0) market.Still("SaltMarketHall");
                    if (i==120) market.Still("SaltMarketCrossing");
                    if (i==359) market.Still("SaltMarketDistrict");
                    if (i==239) Require(truck.Position.x>crossing.x && foot.Position.y>crossing.y ?
                        null : $"Market traffic stalled at {truck.Position} and {foot.Position}");
                }
            }
            Passed("Headless check passed: Red Salt setup and restart");
        }

        static IEnumerator CheckContacts()
        {
            if (!field.Paused) field.Act(Action.Pause);
            var friend=game.Groups[0].Position;
            var actor=game.StageCheck(-1,Role.Line,friend+new Vector2(3,1)).Leader;
            game.Tick();
            var home=actor.Position;
            // The player can pause on the very frame it comes into sight. It still arrives.
            yield return null;
            float arriving=field.View.DisplayedAlpha(actor.Key,out _);
            Require(arriving>0 && arriving<.9f ? null : $"New contact appeared at {arriving} in one frame");
            yield return Frames(9);
            Require(field.View.DisplayedAlpha(actor.Key,out var last)==1 ? null : "No visible actor");
            // Only sight brings a contact up. The camera finds one that is already in sight at full strength.
            var focus=rig.Focus;
            float span=rig.Span;
            yield return FrameFor(new Vector2(290,225),span,1);
            float away=field.View.DisplayedAlpha(actor.Key,out _);
            yield return FrameFor(focus,span,1);
            Require(away==0 && field.View.DisplayedAlpha(actor.Key,out _)==1 ? null : "Turning the camera faded a contact in");
            var old=new Sighting(actor.Key,0,"Earlier",home+Vector2.right*15,actor.Facing,Role.Line);
            Require(field.View.ContactPoint(old,out var point,out bool live) && live &&
                (point-home).sqrMagnitude<1 ? null : "Live marker stayed at an old report");
            actor.Previous=actor.Position=new Vector2(290,225);
            game.Tick();
            yield return Frames(9);
            float heldAlpha=field.View.DisplayedAlpha(actor.Key,out var hold);
            Require(field.View.ContactPoint(old,out point,out live) && point==old.Position && !live && heldAlpha==1 &&
                (last-hold).sqrMagnitude<.01f ? null : $"Brief gap: {heldAlpha}, {last} -> {hold}");
            Require(field.View.ContactMark(old,out var mark,out live,out bool held) && !live && held &&
                (mark-home).sqrMagnitude<1 ? null : "Window sign moved or stayed targetable during the held pose");
            actor.Previous=actor.Position=home;
            game.Tick();
            yield return Frames(6);
            Require(field.View.InSight.Contains(actor.Key) && field.View.DisplayedAlpha(actor.Key,out _)==1 ?
                null : "Brief gap did not resume cleanly");
            // Too far for a few steps in view. The last pose has to go before the live one comes up.
            var reported=new List<VisibleEnemy>();
            bool SeenAt(Vector2 at)
            {
                actor.Previous=actor.Position=at;
                game.AdvancePoseClock();
                game.VisibleEnemies(1,reported);
                return reported.Exists(e=>e.Key==actor.Key);
            }
            Vector2 aside=default;
            for (int i=0;i<8 && aside==default;i++)
            {
                var beside=home+new Vector2(Mathf.Cos(i*Mathf.PI/4),Mathf.Sin(i*Mathf.PI/4))*3.5f;
                if (game.Map.Routes.Nearest(beside,Travel.Foot,out beside) && (beside-home).sqrMagnitude>4 && SeenAt(beside)) aside=beside;
            }
            Require(aside!=default && SeenAt(home) ? null : "No second place in sight for the contact");
            yield return Frames(9);
            actor.Previous=actor.Position=new Vector2(290,225);
            game.AdvancePoseClock();
            yield return null;
            float was=field.View.DisplayedAlpha(actor.Key,out var stood);
            Require(was==1 && !field.View.InSight.Contains(actor.Key) ? null : "Lost contact was not held");
            actor.Previous=actor.Position=aside;
            game.AdvancePoseClock();
            for (int i=0;i<24;i++)
            {
                yield return null;
                float strength=field.View.DisplayedAlpha(actor.Key,out var stands);
                Require(was==0 || strength==0 || (stands-stood).sqrMagnitude<.04f ? null :
                    $"Contact jumped {(stands-stood).magnitude:F1} m when sight returned");
                Require(Mathf.Abs(strength-was)<.5f ? null : $"Contact went from {was:F2} to {strength:F2} in one frame");
                (was,stood)=(strength,stands);
            }
            Require(was==1 && (stood.Ground()-aside).sqrMagnitude<.01f ? null : $"Contact came back at {stood} and {was:F2}, not {aside}");
            actor.Previous=actor.Position=new Vector2(290,225);
            game.Tick();
            int halfway=Mathf.RoundToInt(.5f*(FieldView.ContactHold+FieldView.FadeEnd)/Skirmish.Step);
            game.AdvanceTicks(halfway-1);
            yield return null;
            float alpha=field.View.DisplayedAlpha(actor.Key,out _);
            Require(alpha>0 && alpha<1 ? null : $"No intermediate fade: {alpha}");
            yield return Frames(6);
            Require(field.View.DisplayedAlpha(actor.Key,out _)==alpha ? null : "Paused pose kept fading");
            game.AdvanceTicks(Mathf.CeilToInt(FieldView.FadeEnd/Skirmish.Step)-halfway+1);
            yield return null;
            Require(field.View.DisplayedAlpha(actor.Key,out _)==0 ? null : "Expired pose remained");
            Debug.Log("Last-pose check passed: arrival, brief loss, return near and far, gradual fade and expiry");
            yield return FogOfWar(actor);
        }

        static IEnumerator CheckOverview()
        {
            FirstDeliveries(5);
            game.Prebuild(Works.Bunkhouse);
            // The full display roster exceeds the convoy's two-squad reserve.
            var roster=new[]{Role.Line,Role.Line,Role.Medic,game.Company.LightTransport};
            game.Company.Supplies+=roster.Sum(role=>game.Company.UnitCost(role));
            game.Company.Personnel=roster.Sum(role=>game.Company.UnitPersonnel(role));
            foreach (Role type in roster)
            {
                string problem=game.Deploy(type,out var group);
                if(problem!=null) throw new Exception(problem);
                game.Move(group,new Vector2(107+group.Id*10,125+group.Id*6));
            }
            rig.Overview();
            game.AdvanceTicks(120);
            yield return SaveAfter(20,"Overview");
            yield return Sample("Overview",game.Own.Count);
            Save("OverviewSettled");
            yield return ActFor(Action.Chart);
            if (Flag("-map-cost")) yield return MapCost("open");
            Save("DispatchMap");
            var moving=game.Groups.First(g=>g.ActiveOrder && g!=field.First);
            var selected=field.First;
            int issued=moving.Issued;
            yield return HoverUnits();
            var entry=hud.ShortcutPoint(moving.Id);
            Require(!hud.OverChart(entry) && hud.Hit(entry,out _)==(Action.Group,moving.Id) ? null : "No map roster shortcut for moving squad");
            yield return PointFor(entry,frames:2);
            Save("MapRoute");
            Require(field.First==selected && moving.Issued==issued ? null : "Hovering a route changed the selection or orders");
            yield return Click(entry);
            yield return PointFor(hud.ControlCenter(Action.Map),frames:2);
            Save("MapRange");
            Require(hud.ExpandedMap && field.First==moving && moving.Issued==issued ? null : "Map selection closed the chart or issued an order");
            yield return DistrictZoom();
            Require(field.First==moving && moving.Issued==issued ? null : "Navigating the map changed squad orders");
            field.Act(Action.Chart);
            field.Act(Action.Group,game.Groups.First(g=>g.Role==Role.Line).Id);
            rig.Frame(game.Map.Size.Center);
            yield return Frames(15);
            Require(!rig.Covered && lens.cullingMask!=0 ? null : "Closing the district hid the field camera");
            yield return Sample("Market",game.Own.Count);
            Save("FullHUD");
            var line=field.First;
            var other=game.OwnGroups.Where(g=>g!=line && game.CanOrder(g))
                .OrderByDescending(g=>(g.Position-line.Position).sqrMagnitude).First();
            var orders=(line.Issued,other.Issued);
            var original=(rig.Focus,rig.Span);
            yield return PressKey(Key.LeftCtrl,Key.Digit9);
            field.Act(Action.Group,other.Id);
            yield return PressKey(Key.LeftMeta,Key.LeftShift,Key.Digit9);
            yield return PressKey(Key.Digit9);
            Require(field.Selection.SequenceEqual(new[]{line,other}) ? null : "Saved group lost its original or appended squad");
            yield return PressKey(Key.Digit9);
            for (int i=0;i<30 && rig.Gliding;i++) rig.Steer(.05f,default);
            yield return null;
            Save("ControlGroup");
            Debug.Log($"ControlGroup: view {rig.Span:F0} m at {rig.Focus}, free {hud.WideView}, squads at {line.Position} and {other.Position}");
            foreach (var g in new[]{line,other})
            {
                var screen=lens.WorldToScreenPoint(g.Position.World(game.Map.Elevation(g.Position)));
                Require(hud.Exposed(screen) ?
                    null : $"Double-tap left {g.Call} out of view at {screen}");
            }
            Require(orders==(line.Issued,other.Issued) ? null : "Group shortcuts issued orders");
            field.Act(Action.Group,line.Id);
            yield return FrameFor(original.Focus,original.Span,1);
            yield return CompactRoster();
        }

        static IEnumerator DistrictZoom()
        {
            var center=hud.ControlCenter(Action.Map);
            var cursor=center+new Vector2(26,-12);
            var anchor=hud.ToMap(cursor);
            float width=Vector2.Distance(anchor,hud.ToMap(center));
            var focus=rig.Focus;
            float span=rig.Span;
            yield return ZoomStreet(cursor,2);
            Require(hud.ZoomedDistrict && Vector2.Distance(hud.ToMap(cursor),hud.ToMap(center))<width*.3f ?
                null : "Wheel did not reach street detail");
            Require(field.Prefs.Anchor.Enabled || Vector2.Distance(hud.ToMap(cursor),anchor)<.1f ?
                null : $"Zoom moved the district point at {cursor} from {anchor} to {hud.ToMap(cursor)}");
            var point=hud.ToMap(center);
            var market=game.Map.Structures.First(b=>b.Model=="GrandBazaar");
            var roof=hud.ChartPixel(market.Center);
            yield return PointFor(roof,frames:2);
            Require(market.Contains(hud.ToMap(roof)) && hud.ChartHint()?.Contains(market.Name)==true ?
                null : $"Hover at {roof} missed {market.Name}, showed {hud.ChartHint()}");
            Save("MapStreet");
            if (Flag("-map-cost")) yield return MapCost("street");
            var delta=new Vector2(110,40);
            yield return Drag(center,center+delta);
            Require(Vector2.Distance(hud.ToMap(center+delta),point)<.15f ? null : "Map drag lost its street");
            point=hud.ToMap(center);
            yield return ChooseLayer(Action.MapLayer,(int)MapLayer.Control);
            Require(Vector2.Distance(hud.ToMap(center),point)<.15f ? null : "Control lost the zoomed map");
            Save("ControlStreet");
            if (Flag("-map-cost"))
            {
                yield return MapCost("control");
                yield return MapCost("pan",drag:true);
                Require(Vector2.Distance(hud.ToMap(center),point)<.15f ? null : "Round trip pan moved the district");
            }
            var jump=hud.ControlCenter(Action.MapInset)-hud.InsetSize()*.25f;
            var streetScale=Vector2.Distance(hud.ToMap(cursor),hud.ToMap(center));
            yield return Click(jump);
            Require(hud.ZoomedDistrict && Vector2.Distance(hud.ToMap(center),game.Map.Size.Center*.5f)<4 &&
                Mathf.Abs(Vector2.Distance(hud.ToMap(cursor),hud.ToMap(center))-streetScale)<.05f ?
                null : $"District inset landed at {hud.ToMap(center)} or lost zoom");
            Save("MapJump");
            yield return PressKey(Key.Minus);
            yield return SettleChart();
            Require(Vector2.Distance(hud.ToMap(cursor),hud.ToMap(center))>streetScale+.005f && rig.Focus==focus && rig.Span==span ?
                null : "Map keys missed the chart or moved the battlefield underneath");
            yield return Click(Action.Overview);
            Require(hud.ExpandedMap && !hud.ZoomedDistrict && !hud.HasPanelControl(Action.MapInset,0) &&
                Vector2.Distance(hud.ToMap(cursor),anchor)<.1f ?
                null : "Fit district did not recover the full map");
            yield return PressKey(Key.Backquote);
            Require(hud.ExpandedMap && rig.Focus==focus && rig.Span==span ? null : "Backtick on the whole map left it");
        }

        static IEnumerator FoundryStreets()
        {
            if (!field.Paused) field.Act(Action.Pause);
            yield return CleanView();
            var square=game.Towns[2].Center;
            var tower=game.Structures.Where(b=>b.Model=="Slab").OrderBy(b=>(b.Center-square).sqrMagnitude).First();
            var guards=game.StageCheck(1,Role.Line,tower.Door+(tower.Door-tower.Center).normalized*6);
            Require(game.Garrison(game.Groups[guards.Id],tower) ? null : "Apartment rejected squad");
            using var film=DetailFilm.Open("Foundry");
            int tucked=0;
            IEnumerator Roll(int frames,Vector2 a,float start,Vector2 b,float finish)
            {
                if (film==null) yield break;
                field.Act(Action.Pause);
                for (int i=0;i<frames;i++)
                {
                    float t=Mathf.SmoothStep(0,1,i/(frames-1f));
                    yield return FrameFor(Vector2.Lerp(a,b,t),Mathf.Lerp(start,finish,t),1);
                    yield return film.Record(true);
                    if (start<=13 && finish<=13) tucked+=field.View.CheckSill(guards,tower);
                }
                field.Act(Action.Pause);
            }
            WaitForPosts(tower,guards.People.Length,guards);
            Require(guards.People.All(p=>p.AtPost && p.Building==tower) ? null : "Guards never reached their windows");
            IEnumerator Still(string name,Vector2 at,float span)
            {
                yield return FrameFor(at,span,12);
                yield return SavePosed(name);
            }
            yield return SettleSurvey();
            yield return Still("UnionSquare",square,138);
            var frame=tower.Center+rig.North*9;
            using var pace=film!=null ? new FilmPace() : null;
            if (film!=null)
            {
                film.StartSound();
                yield return Roll(96,square,125,frame,51);
            }
            yield return Still("Apartments",frame,53);
            field.Act(Action.Group,guards.Id);
            yield return Still("TowerPosts",tower.Center,22);
            Require(field.OpenRoofs.Contains(tower.Id) ? null : "Tower did not cut away above the garrison");
            yield return Roll(54,tower.Center,22,tower.Center,18);
            bool lower=field.View.LookingDownstairs(tower);
            field.View.SwitchFloor(tower);
            yield return Still(lower ? "TowerUpper" : "TowerGround",tower.Center,22);
            Require(field.View.LookingDownstairs(tower)!=lower ? null : "Tower floor switch failed");
            yield return Roll(48,tower.Center,19,tower.Center,21);
            field.Selection.Clear();

            // Follow a real struck jamb through the simulation and the cut facade.
            int post=Vector2.Dot(tower.Facing(0),rig.North)<0 ? 0 : 1;
            var normal=tower.Facing(post);
            var tangent=Vector2.Perpendicular(normal);
            var port=tower.Port(post);
            port+=tangent*(Mathf.Sign(Vector2.Dot(tower.Center-port,tangent))*(tower.PortHalfWidth(post)+.24f));
            var at=port.World(tower.Foundation+tower.Floor+1.38f);
            var from=at+normal.World(0)*1.8f;
            var to=at-normal.World(0)*.36f;
            var hit=ShotPath.First(game.Map,from,to);
            Require(hit.Wall==tower ? null : $"No jamb at {port}");
            yield return Still("WallIntact",port,12);
            tucked+=field.View.CheckSill(guards,tower);
            yield return Roll(24,port,13,port,12);
            game.StageBreach(from,to,hit,guards.Leader);
            if (film==null) game.AdvanceTicks(12);
            else yield return Roll(18,port,12,port,12);
            Require(!ShotPath.First(game.Map,from,to).Blocked && tower.FractureCount>0 ?
                null : "The breach still stopped a shot");
            yield return Still("WallOpen",port,12);
            if (film==null) game.AdvanceSeconds(5);
            else yield return Roll(150,port,12,port,10);
            Require(ShotPath.First(game.Map,from,to).Passed ? null : "The opening sealed before repair");
            yield return Still("WallCleared",port,10);
            tucked+=field.View.CheckSill(guards,tower);
            Require(film==null || tucked>0 ? null : "The apartment film never showed a low guard");
            yield return Roll(66,port,10,frame,53);
            // Keep the view close behind, so that it has the pieces ready when half the
            // strength is gone. Film the corner coming down before following the fall.
            rig.Frame(frame,53);
            tower.PendingDamage=tower.Integrity;
            for (int i=0;i<15*Production.TicksPerSecond && !tower.Collapsed;i++)
            {
                int before=tower.Stage;
                game.Tick();
                if (i%4==0 || tower.Stage!=before) yield return null;
                if (before<2 && tower.Stage==2) yield return Roll(75,frame,53,frame,53);
            }
            Require(tower.Collapsed && tower.Inside==0 ? null : "Collapsed apartments remained occupied");
            yield return null;
            if (film==null) game.AdvanceTicks(Production.TicksPerSecond*3/2);
            else yield return Roll(45,frame,53,frame,53);
            yield return Still("TowerFall",frame,53);
            yield return Roll(105,frame,53,tower.Center,34);
            game.AdvanceSeconds(12);
            yield return Still("TowerRubble",tower.Center,34);
            yield return Roll(54,tower.Center,34,tower.Center,31);
            Debug.Log($"FOUNDRY {tower.Model} at {tower.Center}, {tower.Holders.Length} posts, {tucked} low rifle samples, breach at {hit.Point}");
        }

        // The demolition reel and its audio have closed. Follow a separate occupied street
        // with the normal observer rules, including the smoke obscuring its own source.
        static IEnumerator FoundryAftermath()
        {
            LowDetail();
            var north=rig.North;
            var (house,post,street)=(from b in game.Structures
                where b.TwoStorey && b.Integrity==1 && b.Inside==0 && b.Fire==null
                orderby (b.Center-game.Towns[2].Center).sqrMagnitude
                from i in Enumerable.Range(0,b.Holders.Length)
                where b.HasSill(i) && b.Storey(i)>0 && Vector2.Dot(b.Facing(i),north)<-.6f
                let port=StructureFire.Mouth(b,i)+b.Facing(i).World(0)*.24f
                let watch=port.Ground()-north*12
                where game.Map.ClearPlot(watch,4) && game.Map.ClearSight(watch,1.4f,port.Ground(),port.y-game.Map.Elevation(port.Ground()))
                select (b,i,watch)).FirstOrDefault();
            Require(house!=null ? null : "No visible upper window along a clear street");
            int impact=game.Ticks;
            game.Detonate(house.Post(post));
            Require(house.Fire!=null ? null : $"Mortar did not ignite {house.Model} at {house.Center}");
            game.StageCheck(game.Viewer,Role.Line,street,"Flint");
            var mouth=StructureFire.Mouth(house,house.Fire.Vents[0].post);
            var focus=mouth.Ground()+north*5;
            rig.Frame(focus,14);
            // The first seconds are smoke. Then the flames fill the window.
            game.AdvanceSeconds(7);
            yield return SettleSurvey();
            Require(field.View.Burning.Any(p=>(p.At-mouth).sqrMagnitude<1) ?
                null : $"No visible flames at {house.Model} window {mouth}");
            yield return SavePosed("WindowFire");

            var wide=focus+north*1.5f;
            using (var film=DetailFilm.Open("FoundryFire"))
            {
                if (film!=null)
                {
                    field.Act(Action.Pause);
                    film.StartSound();
                    for (int i=0;i<8*60;i++)
                    {
                        float t=Mathf.SmoothStep(0,1,i/(8*60-1f));
                        yield return FrameFor(Vector2.Lerp(focus,wide,t),Mathf.Lerp(12,16,t),1);
                        yield return film.Record();
                    }
                    field.Act(Action.Pause);
                }
                else game.AdvanceSeconds(8);
            }
            Require(!house.Collapsed && house.Integrity<1 && house.Fire?.Vents.Count>1 &&
                game.Map.Smoke.Any(c=>c.Side==0 && c.Tick>impact && (c.Origin-mouth).sqrMagnitude<1 && game.VisibleSmoke(c)) ?
                null : $"No visible smoke or spread in standing {house.Model} at {house.Center}");
            yield return FrameFor(wide,16,1);
            yield return SavePosed("FireSpread");
            yield return Settle(wide,44);
            yield return SavePosed("FireSpreadField");

            var road=game.Bridges.First(b=>b.Open && !b.Temporary);
            int vents=house.Fire.Vents.Count;
            var truck=game.StageCheck(game.Viewer,Role.Hauler,road.A-road.Axis*6);
            truck.Leader.Facing=road.Axis;
            float Along() => road.Along(truck.Position);
            Require(Along()<-BridgeSpan.HalfLength && game.Move(game.Groups[truck.Id],road.B+road.Axis*12)
                ? null : "Truck could not start the Foundry crossing");
            int deadline=game.Ticks+30*Production.TicksPerSecond;
            while (Along()<-BridgeSpan.HalfLength-4 && game.Ticks<deadline) game.Tick();
            yield return Settle(road.Center-road.Axis*5,20);
            bool deck=false;
            using (var film=DetailFilm.Open("FoundryBridge"))
            {
                if (film!=null) { field.Act(Action.Pause); film.StartSound(); }
                while (game.Ticks<deadline && Along()<BridgeSpan.HalfLength+5)
                {
                    if (film!=null) yield return null;
                    float along=film==null ? Along() : road.Along(field.View.FilmPosition(truck.Leader));
                    rig.Frame(road.Center+road.Axis*(along*.4f),18);
                    if (film!=null) yield return film.Record();
                    else game.Tick();
                    if (deck || Along()<0) continue;
                    Require(Along()<1 && road.Contains(truck.Position,road.HalfWidth)
                        ? null : $"Truck missed the deck at {truck.Position}");
                    deck=true;
                    yield return SavePosed("FoundryBridge");
                }
                if (film!=null) field.Act(Action.Pause);
            }
            Require(deck && Along()>=BridgeSpan.HalfLength+5 && truck.Leader.Mobile && road.Open
                ? null : $"Truck stopped at {truck.Position}, bridge {road.Center}");
            Debug.Log($"FOUNDRY {house.Model} fire at {mouth}, {vents} burning windows, truck crossed {road.Center}");
        }

        // Cross off-centre so the axles climb the lip at different times.
        static IEnumerator CraterCrossing()
        {
            var map=game.Map;
            var axis=rig.Right;
            var side=Vector2.Perpendicular(axis);
            var lane=game.OpenField(axis,p=>map.Routes.Cruise(p-axis*16,p+axis*16,avoidTrench:true) &&
                !map.Bridge(p) && !map.NearExcavation(p,12),district:true);
            var hit=lane-side*.8f;
            game.Detonate(hit,BlastCharge.Howitzer);
            var truck=game.StageCheck(game.Viewer,Role.Hauler,lane-axis*15);
            var driver=truck.Leader;
            driver.Facing=axis;
            float Along() => Vector2.Dot(driver.Position-lane,axis);
            game.AdvanceSeconds(2);
            Require(game.ObservedCraters.Shelters(hit) && game.Move(game.Groups[truck.Id],lane+axis*15)
                ? null : $"No surveyed shell hole or approach at {hit}");
            int deadline=game.Ticks+20*Production.TicksPerSecond;
            while (Along()<-9 && game.Ticks<deadline) game.Tick();
            yield return Settle(lane-axis*5,12);
            float drop=0,bank=0,inlet=driver.Velocity.magnitude,slow=inlet,exit=0;
            bool inside=false;
            using var film=DetailFilm.Open("CraterCrossing");
            if (film!=null) { field.Act(Action.Pause); film.StartSound(); }
            while (Along()<9 && game.Ticks<deadline)
            {
                if (film!=null) yield return null;
                float along=film==null ? Along() : Vector2.Dot(field.View.FilmPosition(driver)-lane,axis);
                rig.Frame(lane+axis*(along*.56f),12);
                if (film!=null) yield return film.Record();
                else game.Tick();
                var bed=driver.PhysicalBed(map);
                drop=Mathf.Max(drop,map.Natural(driver.Position)-bed.Height);
                bank=Mathf.Max(bank,Mathf.Abs(Vector2.Dot(side,bed.Slope)));
                if (Mathf.Abs(Along())<3) slow=Mathf.Min(slow,driver.Velocity.magnitude);
                if (Along()>5) exit=Mathf.Max(exit,driver.Velocity.magnitude);
                if (inside || Along()<0) continue;
                inside=true;
                yield return SavePosed("CraterAxles");
            }
            if (film!=null) field.Act(Action.Pause);
            string result=$"crater {hit}, dip {drop:F3} m, bank {Mathf.Atan(bank)*Mathf.Rad2Deg:F2} deg, speed {inlet:F2}/{slow:F2}/{exit:F2} m/s";
            Require(inside && Along()>=9 && driver.Mobile && drop>.025f && bank>.01f && slow<inlet && exit>slow
                ? null : $"Truck failed crossing at {driver.Position}, {result}");
            Debug.Log("FOUNDRY truck crossed "+result);
        }

        static IEnumerator FogOfWar(Person contact)
        {
            if (!field.Paused) field.Act(Action.Pause);
            field.Act(Action.Tab,hud.Tab); // Exercise fog changes on the minimap.
            // The known enemy HQ would keep a nearby plot contested throughout the test.
            var plot=game.OpenField(Vector2.right,p=>p.x>game.Map.Size.Center.x && !game.Map.OnRoad(p),district:true);
            int index=game.Rival.Sites.Count;
            game.Complete(new Assignment { Type=Works.ForwardBase, Side=game.Rival.Side, Start=plot, End=plot, Yaw=180 });
            var site=game.Rival.Sites[index];
            Require(!site.Seen ? null : "Expected an undiscovered second base");
            var scout=game.StageCheck(-1,Role.Line,site.Position+Vector2.right*10).Leader;
            rig.Frame((site.Position+scout.Position)*.5f,18);
            var state=game.StateHash();
            var prefs=field.Prefs;
            int page=Array.FindIndex(prefs.Pages,p=>Array.IndexOf(p.rows,prefs.FogOfWar)>=0);
            void SetFog(bool enabled)
            {
                field.Act(Action.Options);
                field.Act(Action.SettingsPage,page);
                field.Act(Action.SetPreference,Array.IndexOf(prefs.Rows,prefs.FogOfWar)*10+(enabled?1:0));
                field.Act(Action.Back);
            }
            // Match Sight.hlsl's linear-clamp sampler at mip zero. RG16 stores
            // current and previous light as two bytes centred on each 4 m cell.
            static Vector2 Sample(Texture2D map,Vector4 scale,Vector2 at)
            {
                int w=map.width,h=map.height;
                var pixels=map.GetPixelData<byte>(0);
                Vector2 Texel(int x,int y)
                {
                    int p=2*(y*w+x);
                    return new Vector2(pixels[p],pixels[p+1]) / 255f;
                }
                float u=Mathf.Clamp(at.x*scale.x*w-.5f,0,w-1),v=Mathf.Clamp(at.y*scale.y*h-.5f,0,h-1);
                int x0=(int)u,y0=(int)v,x1=Math.Min(x0+1,w-1),y1=Math.Min(y0+1,h-1);
                return Vector2.Lerp(Vector2.Lerp(Texel(x0,y0),Texel(x1,y0),u-x0),
                    Vector2.Lerp(Texel(x0,y1),Texel(x1,y1),u-x0),v-y0);
            }
            float Light(Texture2D pixels)
            {
                // The enemy base appears only with fog off. Compare the same
                // bare ground below and right of it at every aspect ratio.
                float ground=0;
                for (int x=2;x<=4;x++)
                for (int y=5;y<=7;y++)
                    ground+=pixels.GetPixel(pixels.width/2+pixels.height*x/20,pixels.height*y/20).grayscale/9;
                return ground;
            }
            float clear=0;
            for (int pass=0;pass<3;pass++)
            {
                bool reveal=pass==1;
                if (pass!=0) SetFog(!reveal);
                yield return SettleSurvey();
                if (pass==0)
                {
                    field.View.VerifySurvey(true);
                    yield return SettleSurvey();
                }
                var survey=(Texture2D)Shader.GetGlobalTexture("_SightMap");
                var settings=Shader.GetGlobalVector("_SightState");
                var near=game.Teams(game.Viewer)[0].Leader.Position;
                Require(survey!=null && survey.format==TextureFormat.RG16 &&
                    survey.width*4==game.Map.Width && survey.height*4==game.Map.Height ?
                    null : $"Fog pass {pass} survey {survey?.format} {survey?.width}x{survey?.height}");
                var patch=Sample(survey,settings,near);
                var hidden=Sample(survey,settings,site.Position);
                Require(field.View.SurveySettled() && settings.z==1 && settings.w==(reveal?0:1) &&
                    (reveal ? patch.x==0 && patch.y==0 : patch.x>.05f) && hidden.x==0 ?
                    null : $"Wrong ground survey after fog change {pass} settled={field.View.SurveySettled()} state={settings:F6} " +
                    $"leader {near} RG={patch:F6} site {site.Position} RG={hidden:F6}");
                Canvas.ForceUpdateCanvases();
                float alpha=field.View.DisplayedAlpha(scout.Key,out _);
                bool dot=field.Picture.TryGetValue(scout.Key,out var sighting);
                bool marker=hud.HasPanelControl(Action.Enemy,index);
                Require(field.Paused && state==game.StateHash() && !site.Seen &&
                    !game.Headquarters.KnownBases.ContainsKey(index) && !game.Headquarters.Contacts.ContainsKey(scout.Key) ?
                    null : "Changing fog changed the simulation or shared intelligence");
                Require(field.View.InSight.Contains(scout.Key)==reveal && alpha==(reveal?1:0) &&
                    marker==reveal && dot==reveal && (!dot || sighting.At==game.Ticks && sighting.Position==scout.Position) ?
                    null : $"Fog pass {pass} alpha={alpha} dot={dot} base={marker}");
                if (reveal) Save("FogOff",inspect:pixels=>clear=Light(pixels));
                else if (pass!=0) Save("FogOn");
            }
            // Move only the reports. No friendly eyes can see the scout or the base.
            var patrol=game.Groups[0];
            var home=patrol.Position;
            float darkestHeld=1, brightestHeld=0, brightestFog=0;
            foreach (var (name,ours,theirs,expected) in new[] {
                ("FogHeld",true,false,1), ("FogDeparted",false,false,1),
                ("FogContested",true,true,3), ("FogLost",false,true,2), ("FogRecovered",true,false,1)
            })
            {
                game.Tick();
                patrol.Position=ours ? site.Position : home;
                patrol.ReportedAt=game.Ticks;
                if (theirs) game.Headquarters.Contacts[contact.Key]=
                    new Sighting(contact.Key,game.Ticks,"Patrol",site.Position,contact.Facing,Role.Line);
                else game.Headquarters.Contacts.Remove(contact.Key);
                yield return SettleSurvey();
                byte zone=hud.ZoneAt(scout.Position);
                Require(hud.GroundOpacity==0 && zone==expected &&
                    !field.View.InSight.Contains(scout.Key) && !field.Picture.ContainsKey(scout.Key) &&
                    !game.Headquarters.KnownBases.ContainsKey(index) && !game.Headquarters.Contacts.ContainsKey(scout.Key) &&
                    !site.Seen && !hud.HasPanelControl(Action.Enemy,index) && field.View.DisplayedAlpha(scout.Key,out _)==0 ?
                    null : $"{name} zone {zone} exposed an unseen patrol or lost the frontier");
                Save(name,inspect:pixels=>
                {
                    float ground=Light(pixels);
                    if (zone==1)
                    {
                        darkestHeld=Mathf.Min(darkestHeld,ground);
                        brightestHeld=Mathf.Max(brightestHeld,ground);
                    }
                    else brightestFog=Mathf.Max(brightestFog,ground);
                });
            }
            Require(darkestHeld>brightestFog+.025f && clear>brightestHeld+.025f ? null :
                $"Ground light clear {clear:F3}, held {darkestHeld:F3}–{brightestHeld:F3}, contested or lost {brightestFog:F3}");
            // At its own loading bay the rival truck must use the rival's
            // schedule and model, then leave the view when fog returns.
            var delivery=game.Rival.Inbound;
            while (game.Ticks<DeliverySchedule.First*20 && delivery.State!=Freight.Unloading) game.Tick();
            Require(delivery.OnMap && delivery.State==Freight.Unloading ? null : "No delivery to rival yard");
            rig.Frame(delivery.Position,14);
            for (int fog=0;fog<=1;fog++)
            {
                SetFog(fog!=0);
                yield return Frames(2);
                Require(field.View.RivalDeliveryShown==(fog==0) ? null : "Wrong visibility for scheduled delivery");
                if (fog==0) Save("FogDelivery");
            }
            field.View.VerifySurvey(false);
            Debug.Log($"Fog of war passed: clear {clear:F3}, held ground {darkestHeld:F3} after departure and recovery vs disputed or lost {brightestFog:F3}, unchanged intelligence and rival freight");
        }

        // Model detail at the closest zooms: a squad and a carrier at the
        // forward base, the command post, and a farmhouse.
        static IEnumerator CloseUp()
        {
            game.AdvanceTicks(3100);
            game.Prebuild(Works.Bunkhouse);
            var home=game.Map.Layout.home;
            Group squad=null, carrier=null;
            foreach (Role type in new[]{ Role.Line,game.Company.LightTransport })
            {
                Require(game.Deploy(type,out var group));
                game.Move(group,home+new Vector2(type==Role.Line ? 6 : 12,-8));
                if (type==Role.Line) squad=group; else carrier=group;
            }
            var parked=home+new Vector2(12,-8);
            game.AdvanceUntil(150*Production.TicksPerSecond,()=>!((carrier.Position-parked).magnitude>3));
            var shots=new (string,Vector2,bool)[]{ ("CloseSoldiers",squad.Position,true), ("CloseCarrier",carrier.Position,true),
                ("CloseBase",home,false) };
            foreach (var (name,at,person) in shots)
            {
                rig.Inspect(at,person);
                yield return SaveAfter(60,name);
            }
            foreach (var house in game.Structures)
            {
                if (house.Model!="Farm") continue;
                rig.Inspect(house.Center,false);
                yield return SaveAfter(60,"CloseFarm");
                break;
            }
        }

        // -check-orders [-map Fallujah]: the same moment drawn in every order (VideoSettings.Order), all within one frame, so nothing
        // moves in between. The first order again at the end shows what a second drawing changes by itself.
        static IEnumerator Orders()
        {
            var map=Enum.Parse<District>(Value("-map") ?? nameof(District.Fallujah));
            yield return Deploy(map);
            // The same battle in every build, so that the first pictures of two builds can be laid side by side too.
            using var pace=new FilmPace();
            var game=Fresh(new MatchRules(BattleMode.TownControl),17);
            game.AdvanceSeconds(300);
            var picture=BeginCapture(1512,982);
            var pixels=new Texture2D(picture.width,picture.height,TextureFormat.RGB24,false);
            string worst=null;
            foreach (var (place,at) in new[]{ ("Yard",game.Company.Yard), ("Town",game.Towns[0].Center) })
            foreach (float span in new[]{ 12f,40,150,450,900 })
            {
                yield return FrameAfterSurvey(at,span);
                // Fire, smoke and dust of what goes on there.
                yield return ActFor(Action.Pause,frames:20);
                field.Act(Action.Pause);
                yield return new WaitForEndOfFrame();
                byte[] first=null;
                foreach (var order in new[]{ VideoSettings.Order.Primed,VideoSettings.Order.Primed,VideoSettings.Order.Free,VideoSettings.Order.Primed })
                {
                    field.Video.InOrder=order;
                    // Two surfaces in one place change over when the depth is worked out anew: a point here and there, 7 of 1.5 million at most.
                    float seen=Differs(order.ToString());
                    if (order==VideoSettings.Order.Free && seen>1e-5f) worst=$"without the depth handed on, {place} {span:0} m";
                }
                field.Video.InOrder=VideoSettings.Usual;
                // What is weighed in battle is drawn twice (ChipFight). Nobody may see it.
                var effects=field.View.Effects;
                foreach (FieldEffects.Layers layer in Enum.GetValues(typeof(FieldEffects.Layers)))
                {
                    effects.Twice=layer;
                    effects.DrawTwice();
                    if (Differs($"{layer} twice{effects.Told}",layer.ToString())>0) worst=$"with {layer} drawn twice, {place} {span:0} m";
                }
                effects.Twice=FieldEffects.Layers.None;
                // Other parts are left out of a picture, and the one before is shown again in its place.
                using (var lacking=new Lacking(field.View,rig,field.Video))
                {
                    while (lacking.Look()) { }
                    field.Video.Again.Now=HeldPicture.Turn.Keep;
                    Capture(picture,pixels);
                    field.Video.Again.Now=HeldPicture.Turn.Show;
                    for (var part=ChipWeigh.Part.Shadows;part<ChipWeigh.Part.Pixels;part++)
                    {
                        lacking.Without=(int)part;
                        if (Differs($"{ChipWeigh.Names[(int)part]}, the last one shown again",part.ToString())>0) worst=$"{ChipWeigh.Names[(int)part]}, {place} {span:0} m";
                    }
                    field.Video.Again.Now=HeldPicture.Turn.None;
                }

                // The share of points that somebody could tell from the first picture.
                float Differs(string drawn,string file=null)
                {
                    Capture(picture,pixels);
                    var now=pixels.GetRawTextureData();
                    if (first==null) { first=now; SavePixels(pixels,$"Order{map}{place}{span:0}"); return 0; }
                    int touched=0, seen=0, most=0;
                    for (int i=0;i<now.Length;i+=3)
                    {
                        int off=Mathf.Max(Mathf.Abs(now[i]-first[i]),Mathf.Abs(now[i+1]-first[i+1]),Mathf.Abs(now[i+2]-first[i+2]));
                        if (off>0) ++touched;
                        if (off>4) ++seen;
                        most=Mathf.Max(most,off);
                    }
                    float all=now.Length/3f;
                    Debug.Log($"ORDER {map} {place} {span:0} m {drawn}: {touched/all:P3} of the pixels differ, {seen/all:P3} by more than 4 of 255, at most {most}");
                    if (seen>0) SavePixels(pixels,$"Order{map}{place}{span:0}{file ?? drawn}");
                    return seen/all;
                }
            }
            Destroy(pixels);
            EndCapture(picture);
            Require(worst==null ? null : "Another picture "+worst);
        }

        static IEnumerator Daylight()
        {
            var sun=RenderSettings.sun;
            var prefs=field.Prefs;
            var land=game.Map.Layout.Id;
            float At(float hour) => Vale.SecondOf(land,hour);
            Require(prefs.Lighting.Value==VideoSettings.Cycle && Mathf.Abs(Vale.Hour(land,field.Phase)-game.Map.Layout.Land.Morning)<.05f
                ? null : "Expected morning at deployment");
            // The shared camera warmup has already consumed 25 frames.
            field.SetPhase(0);
            var start=sun.transform.forward;
            float before=field.Phase;
            yield return ActFor(Action.Speed,4,frames:15);
            Require(Mathf.Abs(field.Phase-before-1)<.01f && Vector3.Angle(start,sun.transform.forward)>.2f
                ? null : "Sun failed to follow match speed");
            field.Act(Action.Pause);
            float frozen=field.Phase;
            var direction=sun.transform.forward;
            yield return Frames(8);
            Require(field.Phase==frozen && sun.transform.forward==direction ? null : "Light drifted while paused");
            field.Act(Action.Speed,1);
            field.Act(Action.Pause);
            field.SetPhase(At(0));
            yield return SaveAfter(1,"NightOpening");
            var center=game.Map.Size.Center;
            yield return CenterFor(center,12,true);
            field.SetPhase(0);
            yield return null;
            var morning=sun.transform.forward;
            var dawn=lens.backgroundColor;
            Save("Morning");
            field.SetPhase(At(12));
            yield return null;
            float bright=sun.intensity;
            // 90 degrees less the latitude, plus the season's declination, in the south.
            float high=land==District.Foundry ? 90-50-8.4f : 90-31;
            Require(Mathf.Abs(Mathf.Asin(-sun.transform.forward.y)*Mathf.Rad2Deg-high)<.1f && sun.transform.forward.z>0
                ? null : $"The noon sun does not stand {high} degrees high in the south");
            Save("Noon");
            field.SetPhase(At(17));
            yield return null;
            Require(sun.transform.forward.x*morning.x<-.8f && sun.color.r>sun.color.b
                ? null : "Sunset did not reverse the shadows");
            Save("Sunset");
            field.SetPhase(At(18.5f));
            yield return SaveAfter(1,"Dusk");
            field.SetPhase(At(0));
            yield return null;
            Require(sun.color.r<sun.color.b && sun.intensity<bright && lens.backgroundColor.grayscale<dawn.grayscale &&
                Landscape.DaylightFactor==0 && Shader.GetGlobalVector("_FieldSky").w==1
                ? null : "Night did not reach the stationary camera or materials");
            Save("Night");
            field.SetPhase(Vale.Day);
            yield return null;
            Require(sun.transform.forward==morning && lens.backgroundColor==dawn ? null : "Lighting did not loop");
            if (Environment.GetEnvironmentVariable("SILTLINE_DAYLIGHT_REEL")=="1")
            {
                // A full orbit in 12 seconds at 30 fps, for inspecting
                // shadow continuity at both horizons and at midnight.
                var folder=Directory.CreateDirectory(Path.Combine(Application.dataPath,"../../../.captures"));
                using var film=File.Create(Path.Combine(folder.FullName,game.Map.Layout.Id+"Day.mjpeg"));
                var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                const int frames=360;
                for (int i=0;i<frames;i++)
                {
                    field.SetPhase(Vale.Day*i/frames);
                    yield return null;
                    Capture(target,pixels);
                    var frame=pixels.EncodeToJPG(94);
                    film.Write(frame,0,frame.Length);
                }
                Destroy(pixels);
            }
            field.Act(Action.SettingsPage,Array.FindIndex(prefs.Pages,p=>p.rows.Contains(prefs.Lighting)));
            int row=Array.IndexOf(prefs.Rows,prefs.Lighting);
            yield return ActFor(Action.SetPreference,row*10+Array.IndexOf(prefs.Lighting.Labels,"Moonlight"));
            field.SetPhase(At(12));
            yield return null;
            Require(Landscape.DaylightFactor==0 ? null : "Fixed moonlight changed with the clock");
            rig.Center(center,true);
            yield return SaveAfter(1,"MarketMoonlight");
        }
    }
}
#endif
