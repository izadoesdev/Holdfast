#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Debug = UnityEngine.Debug;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // -check-flow and -check-towns. No synthetic Act calls:
        // exercise the actual canvas, input events and the next Update after each action.
        sealed class FlowScenario
        {
            static UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset Pipeline =>
                (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            readonly Stopwatch clock=Stopwatch.StartNew();
            readonly Dictionary<string,double> peaks=new();
            // Zero in the first start, one in the second, which finds what the first one saved.
            readonly int read=Flag("-flow-read") ? 1 : 0;
            // What each start plays.
            Faction chosen => read==0 ? Faction.FreeTowns : Faction.Union;
            Difficulty difficulty => read==0 ? Difficulty.Regular : Difficulty.Easy;
            BattleMode mode => read==0 ? BattleMode.Holdout : BattleMode.Conquest;
            double last, menuMs, battleMs;
            string phase="launch";

            void Check(bool ok,string message)
            {
                if (!ok) throw new InvalidOperationException($"Flow {phase}, frame {Time.frameCount}: {message}");
            }

            void Frame(Panel expected)
            {
                Capture(lens.targetTexture);
                double now=clock.Elapsed.TotalMilliseconds;
                peaks.TryGetValue(phase,out double worst);
                peaks[phase]=Math.Max(worst,now-last);
                last=now;
                Check(field.Menu==expected,$"expected {expected}, got {field.Menu}");
                if (expected==Panel.Report) Check(field.Root==Panel.Report,"results still cover a running battle");
                if (expected!=Panel.Field) Check(!field.Live,"field controls active under menu");
                Check(!field.Dragging && rig?.Grabbing!=true && !field.Boxing,"gesture still active");
            }

            // The way to another scene and the scene itself. -flow-pictures keeps one picture of the page in between.
            IEnumerator Arrive(Panel at)
            {
                yield return null;
                bool wanted=Flag("-flow-pictures");
                while (field.Menu==Panel.Loading)
                {
                    Frame(Panel.Loading);
                    if (wanted && hud.Passage()>.3f)
                    {
                        wanted=false;
                        Picture("Page"+phase.Replace(" ","")+(read+1),true);
                    }
                    yield return null;
                }
                Frame(at);
            }

            // From the report to the place where the battle turned, to another minute and back to the camp.
            IEnumerator LookBack()
            {
                phase="look back";
                int end=game.Ticks;
                // Any key ends the way of the lens.
                IEnumerator Fly(System.Func<bool> there)
                {
                    yield return Release(Panel.Report);
                    Input(Key.RightShift);
                    for (int i=0;i<600 && !there();i++) { yield return null; Frame(Panel.Report); }
                    Check(there(),"the lens is still on its way");
                    yield return Release(Panel.Report);
                }
                yield return Press(click:Action.Review,id:field.Report.TurnId,at:Panel.Report);
                Check(field.Review!=null,"the sign of the deciding place leads nowhere");
                // Right after the end the lens is still over the field and glides there while the player already steers.
                yield return Fly(() => field.Reviewing && !rig.Gliding);
                var review=field.Review;
                Vector2 seen=lens.WorldToViewportPoint(review.At.World(game.Map.Natural(review.At))),free=hud.ReviewFrame.center;
                Check(rig.OnField && Vector2.Distance(seen,free)<.05f,$"the deciding place stands at {seen} of the picture instead of {free}");
                Picture("LookBack"+game.Rules.Mode);
                if (game.Rules.Towns)
                {
                    yield return Press(click:Action.Moment);
                    Check(!review.Playing && review.Tick==hud.TickAt(mouse.position.ReadValue()),$"the course was pressed, the field shows tick {review.Tick}");
                }
                yield return Release();
                bool playing=review.Playing;
                yield return Press(Key.Space);
                Check(review.Playing!=playing,"the pause key had no hold on the past");
                yield return Press(Key.Escape);
                Check(review.Over,"Escape stayed over the field");
                yield return Fly(() => field.Review==null);
                Check(!lens.orthographic && !rig.OnField,"the lens never came back to the camp");
                Check(game.Ticks==end,"the battle went on");
                yield return Release(Panel.Report);
            }

            void Input(Key key=Key.None,Action click=Action.Ground,int id=0,bool right=false,Key modifier=Key.None)
            {
                var keys=new KeyboardState();
                if (key!=Key.None) keys.Press(key);
                if (modifier!=Key.None) keys.Press(modifier);
                InputSystem.QueueStateEvent(keyboard,keys);
                var state=new MouseState{position=new Vector2(500,350)};
                if (click!=Action.Ground)
                {
                    state.position=click switch
                    {
                        Action.ToggleRoster => hud.UnitsButton(),
                        Action.ToggleScore => hud.ScoreButton(),
                        Action.MapLayer or Action.PinLayer when hud.LayersOpen => hud.LayerPoint(click,id),
                        Action.MapLayer when id==(int)MapLayer.Supply => hud.SuppliesButton(),
                        _ => hud.ControlCenter(click,id)
                    };
                    Check(hud.Hit(state.position,out _)==(click,id),"covered control "+click);
                    state=state.WithButton(right ? UnityEngine.InputSystem.LowLevel.MouseButton.Right :
                        UnityEngine.InputSystem.LowLevel.MouseButton.Left);
                }
                else if (right) state=state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right);
                InputSystem.QueueStateEvent(mouse,state);
            }

            // One frame with this down and nothing else. A named page has to be up after it.
            IEnumerator Press(Key key=Key.None,Action click=Action.Ground,int id=0,bool right=false,Key modifier=Key.None,Panel? at=null)
            {
                Input(key,click,id,right,modifier);
                yield return null;
                if (at is Panel page) Frame(page);
            }

            IEnumerator Release(Panel? at=null) => Press(at:at);

            IEnumerator Tap(Key key=Key.None,Action click=Action.Ground,int id=0,bool right=false,Key modifier=Key.None,Panel? at=null)
            {
                yield return Press(key,click,id,right,modifier,at);
                yield return Release(at);
            }

            IEnumerator TapOrder(Action action,int id=0,Panel? at=null)
            {
                var keys=field.Prefs.Keys;
                return Tap(keys.Physical(action,id),modifier:keys.Shifted(action,id)?Key.LeftShift:Key.None,at:at);
            }

            // The mouse on its own. What is down on the keyboard stays down.
            IEnumerator Aim(Vector2 at,bool left=false,bool right=false)
            {
                yield return PointFor(at,left:left,right:right);
            }

            IEnumerator ClickRight(Vector2 at)
            {
                yield return Aim(at,right:true);
                yield return Aim(at);
            }

            // Tries points of a grid on the screen until nothing lies under the pointer and the ground fits. It rests there.
            Vector2 ground;
            IEnumerator FindGround(Vector2 corner,Vector2 step,int across,int count,Func<bool> fits,string missing)
            {
                bool found=false;
                for (int i=0;i<count && !found;i++)
                {
                    ground=corner+Vector2.Scale(step,new Vector2(i%across,i/across));
                    yield return Aim(ground);
                    found=!field.OverHud && field.Hovered==null && field.HoveredWork==null && field.HoveredStructure==null && fits();
                }
                Check(found,missing);
            }

            // A journey of the lens takes less than a second and a half.
            IEnumerator Glide()
            {
                for (int i=0;i<90 && rig.Gliding;i++) yield return null;
            }

            void Picture(string name,bool jpg=false) => Save(name,lens.targetTexture,jpg);

            // Use the actual prompt, not a direct write to the preference store.
            // The other flow process should inherit the swap and put it back.
            IEnumerator ChangeKeys(bool read)
            {
                var prefs=field.Prefs;
                var keys=prefs.Keys;
                var defaults=new BattleKeys(false);
                const int smoke=(int)FieldOp.Smoke;
                bool Swapped() => keys.Label(Action.ForceTarget)==defaults.Label(Action.FieldPick,smoke) &&
                    keys.Label(Action.FieldPick,smoke)==defaults.Label(Action.ForceTarget);
                yield return Tap(click:Action.SettingsPage,id:Array.FindIndex(prefs.Pages,p=>p.rows==prefs.Controls),at:Panel.Options);
                yield return Tap(click:Action.EditKeys,at:Panel.Options);
                Check(hud.EditingKeys && Swapped()==read,"changed orders did not persist between launches");
                Check(keys.Physical(Action.AimMission)==keys.Physical(Action.ForceTarget) &&
                    keys.Label(Action.DroneStrike)==keys.Label(Action.ForceTarget),"changed focus key missed a weapon");
                int stand=BattleKeys.Index(Action.Posture,(int)Stance.Stand);
                Check(keys.Physical(Action.Posture,(int)Stance.Stand)==(read?Key.F7:Key.None),"optional posture did not persist");
                if (read)
                {
                    // A layout saved before Comma was offered can already use it for another order.
                    SavedOptions.Write("Key.NextAlert",(int)Key.Comma);
                    var upgraded=new BattleKeys();
                    Check(upgraded.Physical(Action.NextAlert)==Key.Comma &&
                        upgraded.Physical(Action.NextWaiting) is not (Key.None or Key.Comma) &&
                        upgraded.Physical(Action.Posture,(int)Stance.Stand)==Key.F7,"Adding a shortcut reset saved controls");
                    yield return Tap(click:Action.ResetKeys,at:Panel.Options);
                    for (int i=0;i<keys.Count;i++) Check(keys.Label(i)==defaults.Label(i),"reset missed "+keys.Name(i));
                }
                else
                {
                    int focus=BattleKeys.Index(Action.ForceTarget);
                    yield return Tap(click:Action.BindKey,id:focus,at:Panel.Options);
                    yield return Tap(Key.Digit1,at:Panel.Options);
                    Check(hud.HasPanelControl(Action.CancelKey,0) && !hud.HasPanelControl(Action.SwapKeys,0),
                        "a group number was taken by a field order");
                    yield return TapOrder(Action.FieldPick,smoke,at:Panel.Options);
                    Check(!Swapped() && hud.HasPanelControl(Action.SwapKeys,0),"conflict did not wait for confirmation");
                    Picture("SwapKeys");
                    yield return Tap(Key.Escape,at:Panel.Options);
                    Check(hud.EditingKeys && !Swapped(),"cancel did not return to unchanged keys");
                    yield return Tap(click:Action.BindKey,id:focus,at:Panel.Options);
                    yield return TapOrder(Action.FieldPick,smoke,at:Panel.Options);
                    yield return Tap(Key.Enter,at:Panel.Options);
                    Check(Swapped(),"confirm did not exchange both shortcuts");
                    yield return Tap(click:Action.KeyGroup,id:keys.Group(stand),at:Panel.Options);
                    yield return Tap(click:Action.BindKey,id:stand,at:Panel.Options);
                    yield return Tap(Key.F7,at:Panel.Options);
                    Check(keys.Physical(Action.Posture,(int)Stance.Stand)==Key.F7,"could not assign a posture");
                }
                yield return Tap(Key.Escape,at:Panel.Options);
                Check(!hud.EditingKeys,"back from key editor skipped Controls");
            }

            // The speeds open under the pointer.
            IEnumerator Rate(int id)
            {
                yield return Aim(hud.SpeedDial());
                yield return null;
                Input(click:Action.Speed,id:id);
            }

            IEnumerator Launch()
            {
                field=FindAnyObjectByType<FieldGame>();
                hud=FindAnyObjectByType<FieldHud>();
                lens=Camera.main;
                keyboard.MakeCurrent();
                mouse.MakeCurrent();
                // A machine without a screen reports no place for its mouse.
                Input();
                target=CaptureBuffer(1440,900);
                SetupCapture(target);
                string stamp=Value("-flow-start-ms");
                yield return Arrive(Panel.Main);
                menuMs=stamp==null ? Time.realtimeSinceStartupAsDouble*1000 : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-long.Parse(stamp);
                Check(game.Ticks==0,"title advanced time");
            }

            internal IEnumerator Run()
            {
                yield return Launch();
                yield return Title();
                if (read==1) yield return Continue();
                yield return Settings();
                yield return ChooseBattle();
                yield return Deploy();
                yield return LocalMenu();
                yield return Outcome();
                yield return Restart();
                yield return ReturnToTitle();
                yield return LeaveSaved();
                string result=FormattableString.Invariant($"menu={menuMs:F2} battle={battleMs:F2}");
                foreach (var pair in peaks) result+=FormattableString.Invariant($" {pair.Key}={pair.Value:F2}");
                Passed("Headless check passed: FLOW passed "+result);
            }

            IEnumerator Title()
            {
                // The title shows a whole camp, whatever the setting says. The battle below answers for the field.
                Check(field.Prefs.FogOfWar.Enabled==(read==0) && (field.View.Deserted || field.View.RevealEnemies==(read==1)),
                    "default or saved fog of war setting");
                Check(!field.Prefs.ShareMatches && field.Prefs.OffersSummaries==(read==0) && field.Prefs.Diagnostics.Enabled==(read==0),
                    "a first start must say what is shared before it shares, saved opt-out must survive relaunch");
                if (read==0)
                    foreach (bool on in new[]{false,true})
                    {
                        yield return Press(click:Action.Summaries,at:Panel.Main);
                        Check(field.Prefs.ShareMatches==on && field.Prefs.Diagnostics.Enabled && field.Prefs.OffersSummaries,"the switch on the title doesn't set what is shared");
                        yield return Release(Panel.Main);
                    }
                if (read==1)
                {
                    Check(field.Setup.Mode==BattleMode.Holdout && field.Setup.Rival==Difficulty.Regular && field.Setup.AlderFaction==Faction.FreeTowns,
                        $"battle not restored across processes: {field.Setup.Mode}, {field.Setup.Rival}, {field.Setup.AlderFaction}");
                    // The camera over the title never rests, and shadows reach as far as the picture before needed.
                    yield return new WaitForEndOfFrame();
                    float reach=field.Video.ShadowReach;
                    yield return null;
                    Check(field.Prefs.Distance.Value==90 && Pipeline.shadowDistance==reach,
                        $"shadows not restored across processes: {field.Prefs.Distance.Value} m saved, {Pipeline.shadowDistance} m drawn, {reach} m due");
                }
            }

            IEnumerator Continue()
            {
                phase="continue after quit";
                Check(field.OpenBattle!=null && hud.FocusedMenuAction==Action.Continue,"no saved battle on relaunch");
                var saved=field.OpenBattle;
                yield return Press(click:Action.Continue,at:Panel.Loading);
                Input(Key.Escape);
                yield return Arrive(Panel.Main);
                Check(field.OpenBattle==saved && field.ContinueProgress==null,"Esc lost the saved battle");
                yield return Release();
                Input(Key.Enter);
                yield return Arrive(Panel.Field);
                yield return Release();
                Check(field.Paused && game.Ticks==saved.Tick && saved.Tick==SavedOptions.Read("FlowTick",-1) &&
                    unchecked((int)game.LanFingerprint())==SavedOptions.Read("FlowHash",0),"quit changed the battle");
                Check((rig.Focus-saved.Focus).sqrMagnitude<.0001f && rig.Span==saved.Span &&
                    rig.Bearing==saved.Bearing && field.First?.Id==SavedOptions.Read("FlowGroup",-1),"lost view or selection");
                yield return LeaveField();
            }

            IEnumerator Settings()
            {
                phase="settings";
                Check(hud.FocusedMenuAction==(read==0 ? Action.Deploy : Action.Continue),"wrong first action on the title");
                while (hud.FocusedMenuAction!=Action.Options)
                {
                    int before=hud.MenuFocus;
                    yield return Press(Key.DownArrow,at:Panel.Main);
                    Check(hud.MenuFocus==before+1,"settings missing from title keyboard navigation");
                    yield return Release(Panel.Main);
                }
                yield return Tap(Key.Enter,at:Panel.Options);
                var prefs=field.Prefs;
                int graphics=Array.FindIndex(prefs.Pages,p=>p.rows==prefs.Graphics);
                yield return Press(Key.Tab,at:Panel.Options);
                Check(prefs.Page==graphics,"settings keyboard navigation missed Graphics");
                yield return Release(Panel.Options);
                int shadow=read==0?90:120;
                yield return Press(click:Action.SetPreference,id:Array.IndexOf(prefs.Graphics,prefs.Distance)*10+read,at:Panel.Options);
                Check(prefs.Distance.Value==shadow,$"shadow selection {prefs.Distance.Value}, expected {shadow}");
                float drawn=field.Video.ShadowReach;
                Check(drawn>=shadow*VideoSettings.Standing && Pipeline.shadowDistance==drawn,
                    $"applied shadow distance {Pipeline.shadowDistance}, expected {drawn} at the title");
                int savedDistance=SavedOptions.Read("ShadowRange",-1);
                Check(savedDistance==shadow,$"saved shadow distance {savedDistance}, expected {shadow}. Both flow runs need the same SILTLINE_FLOW_DIR.");
                yield return Release(Panel.Options);
                yield return ChangeKeys(read==1);
                int gameplay=Array.FindIndex(prefs.Pages,p=>Array.IndexOf(p.rows,prefs.FogOfWar)>=0);
                yield return Tap(click:Action.SettingsPage,id:gameplay,at:Panel.Options);
                int privacy=Array.IndexOf(prefs.Rows,prefs.Diagnostics)*10;
                yield return Press(click:Action.SetPreference,id:privacy+1,at:Panel.Options);
                Check(prefs.Diagnostics.Enabled && field.Recording && !prefs.ShareMatches,"local recording should not share");
                yield return Release(Panel.Options);
                yield return Tap(click:Action.SetPreference,id:privacy,at:Panel.Options);
                if (read==0) yield return Tap(click:Action.Defaults,at:Panel.Options);
                Check(!prefs.Diagnostics.Enabled && !field.Recording && !prefs.ShareMatches,"gameplay reset changed diagnostics");
                yield return Press(click:Action.SetPreference,id:Array.IndexOf(prefs.Rows,prefs.FogOfWar)*10+read,at:Panel.Options);
                Check(prefs.FogOfWar.Enabled==(read==1) && (field.View.Deserted || field.View.RevealEnemies==(read==0)),"live fog of war change");
                if (read==0) Picture("FogSettings");
                yield return Press(Key.Escape,at:Panel.Main);
            }

            IEnumerator ChooseBattle()
            {
                phase="setup";
                yield return Press(Key.DownArrow,at:Panel.Main);
                Check(hud.FocusedMenuAction==Action.Setup,"Change battle is not directly after Play");
                yield return Release();
                // Simultaneous input must not route the old title hit to the new panel.
                yield return Tap(Key.Enter,Action.Options,at:Panel.Setup);
                Check(field.SelectedLayout.Id==District.RedSalt && !hud.HasPanelControl(Action.District,0),
                    "setup offered a different battlefield");
                yield return Tap(click:Action.ChooseFaction,id:(int)chosen,at:Panel.Setup);
                yield return Press(click:Action.Rival,id:(int)difficulty,at:Panel.Setup);
                Check(field.Setup.Rival==difficulty,"rival selection ignored");
                yield return Release(Panel.Setup);
                yield return Press(click:Action.ChangeMode,id:(int)mode,at:Panel.Setup);
                Check(field.Setup.Mode==mode && game.Ticks==0,"setup not applied or time advanced");
            }

            IEnumerator Deploy()
            {
                phase="deploy";
                double start=clock.Elapsed.TotalMilliseconds;
                Input(Key.Enter);
                yield return Arrive(Panel.Field);
                Check(game.Rules.Mode==mode && game.Rules.Rival==difficulty && game.Own.Faction==chosen && !field.Paused,"wrong match");
                Check(!field.View.Deserted && field.View.RevealEnemies==(read==0),"the battle ignored the fog of war setting");
                yield return MoveAndPause(start,Action.Pause);
                yield return Press(Key.M,modifier:Key.LeftMeta);
                yield return Press(Key.Space,modifier:Key.RightCtrl);
                yield return Press(Key.Digit1,modifier:Key.RightMeta);
                Check(field.Paused && !hud.ExpandedMap && field.First==null,"system chord ran a field shortcut");
                yield return Release(Panel.Field);
                yield return DistrictOrders();
                yield return Resume();
            }

            // What a player does first in every battle, new or continued.
            IEnumerator MoveAndPause(double? start=null,Action button=Action.Ground)
            {
                Check(game.Rules.FreeTowns==(read==0),"faction lost on deploy or restart");
                Check(game.Map.Layout.Id==District.RedSalt,"wrong district on deploy or restart");
                game.CheckOpeningRoster();
                var focus=rig.Focus;
                yield return Press(Key.D,at:Panel.Field);
                Check(field.Live && rig.Focus!=focus && rig.Steered,"first camera input ignored");
                if (start is double began) battleMs=last-began;
                yield return Press(Key.Space,button,at:Panel.Field);
                Check(field.Paused,"pause ignored or toggled twice");
            }

            IEnumerator Resume()
            {
                yield return Press(Key.Space,at:Panel.Field);
                Check(!field.Paused,"resume ignored");
            }

            IEnumerator LocalMenu()
            {
                phase="local menu";
                var crew=game.StageCheck(1,Role.Mortar,game.Company.Yard);
                yield return Tap(click:Action.ToggleRoster,at:Panel.Field);
                yield return Tap(click:Action.Group,id:crew.Id,at:Panel.Field);
                yield return Tap(click:Action.AimMission,at:Panel.Field);
                yield return Press(click:Action.Menu,at:Panel.Pause);
                Check(field.Mode==Tool.AimMission,"opening the menu cancelled the tool");
                game.Groups[crew.Id].Safe=true;
                yield return Release(Panel.Pause);
                Check(field.Mode==Tool.Select && field.First==null,"stale field tool under the menu");
                yield return Press(click:Action.Options,at:Panel.Options);
            }

            IEnumerator Outcome()
            {
                // The results show the best vehicle. A helicopter has a sign where the others have a photograph.
                var pilot=game.StageCheck(1,Role.Apache,game.Company.Yard).People[0];
                game.Sections(-1)[0].People[0].Record(game.Ticks,BattleOutcome.Killed,new HitSource(pilot,BattleCause.Gunfire));

                // Advance under nested local menus as the shared LAN clock would.
                phase="outcome";
                if (mode==BattleMode.Holdout) game.StageLastEvacuation();
                else
                {
                    game.Rival.Sites[0].Lost=true;
                    game.Rival.Sites[0].Capture=1;
                }
                for (int i=0;i<20 && game.Winner==0;i++) game.Tick();
                Check(game.Winner==1,$"{mode} failed to settle under Options ({game.Result}, {game.Evacuated} groups home)");
                yield return Release(Panel.Report);
                Check(game.Winner==1,"missing victory");
                // A last click of the battle can land on a button of the page. It must not throw the result away.
                Check(field.HandsOff>0,"the report takes what was meant for the battle");
                Check(field.Holding || !field.MenuMotion,"the deciding moment was not held before the page");
                while (field.Holding) yield return null;
                field.HandsOff=float.MaxValue;
                yield return Press(click:Action.Confirm,at:Panel.Report);
                field.HandsOff=0;
                yield return Press(Key.Escape,at:Panel.Report);
                yield return Tap(click:Action.Confirm,right:true,at:Panel.Report);
                yield return Press(click:Action.Setup,at:Panel.Setup);
                yield return Press(Key.Escape,at:Panel.Report);
                // The same without the pointer: Enter alone would be the rematch, its neighbour is a new battle.
                yield return Press(Key.LeftArrow,at:Panel.Report);
                yield return Press(Key.Enter,at:Panel.Setup);
                yield return Press(Key.Escape,at:Panel.Report);
                yield return LookBack();
            }

            IEnumerator Restart()
            {
                phase="restart";
                var won=game;
                Input(Key.NumpadEnter);
                yield return Arrive(Panel.Field);
                Check(game!=won && game.Winner==0,"rematch not fresh");
                yield return MoveAndPause();
                yield return Release(Panel.Field);
                yield return Resume();
            }

            IEnumerator ReturnToTitle()
            {
                phase="return";
                var before=game;
                yield return LeaveField();
                Check(field.OpenBattle?.Tick==before.Ticks && hud.FocusedMenuAction==Action.Continue,
                    "the title did not keep the battle");
                phase="second";
                Input(Key.Enter);
                yield return Arrive(Panel.Field);
                yield return Release();
                Check(field.Paused && game!=before && game.LanFingerprint()==before.LanFingerprint(),
                    "return from the title changed the battle");
                yield return Press(Key.Space);
                Check(!field.Paused,"continued battle did not run");
                yield return Release();
                yield return MoveAndPause();
            }

            // The second start finds the battle, its group and its view again.
            IEnumerator LeaveSaved()
            {
                yield return Release();
                yield return Press(Key.Digit1);
                Check(field.First!=null,"could not pick the group to save");
                SavedOptions.Write("FlowGroup",field.First.Id);
                SavedOptions.Write("FlowTick",game.Ticks);
                SavedOptions.Write("FlowHash",unchecked((int)game.LanFingerprint()));
            }

            IEnumerator LeaveField()
            {
                yield return Tap(click:Action.Menu,at:Panel.Pause);
                yield return Press(click:hud.HasPanelControl(Action.Main,0) ? Action.Main : Action.Leave);
                if (field.Menu==Panel.Leave)
                {
                    yield return Release(Panel.Leave);
                    Input(click:Action.Main);
                }
                yield return Arrive(Panel.Main);
                Check(game.Ticks==0,"stale match on return");
            }

            IEnumerator FieldClick(Action action,int id=0) => Tap(click:action,id:id,at:Panel.Field);

            IEnumerator DistrictOrders()
            {
                phase="district";
                int paused=game.Ticks;
                bool free=game.Rules.FreeTowns;
                var steady=SteadyField();
                void CheckOrders(bool present,string panel)
                {
                    Check(present,"wrong faction choices in "+panel);
                    foreach (var unit in Profile.Orders)
                        if (!game.Own.Offers(unit) && hud.HasPanelControl(Action.Buy,unit.OrderId))
                            Check(false,$"{panel} offered unavailable {unit.Name}");
                }
                yield return FieldClick(Action.Tab,2);
                Check(hud.Keys && hud.Tab==2 && hud.HasPanelControl(Action.Buy,(int)Role.Line),"Infantry did not open the infantry page");
                int before=game.Company.Queue.Count;
                foreach (var (slot,model) in new[]{(0,Profile.Find(Role.Line)),(2,Profile.Find(Role.Guard))})
                foreach (var kit in new[]{model.OtherKit,model})
                {
                    if (hud.column.Folds || !hud.HasPanelControl(Action.Kit,kit.OrderId)) yield return FieldClick(Action.Kit,~slot);
                    yield return FieldClick(Action.Kit,kit.OrderId);
                    var body=hud.ControlCenter(Action.Buy,kit.OrderId);
                    Check(game.Company.Queue.Count==before && hud.Hit(body,out _)==(Action.Buy,kit.OrderId),
                        "Choosing a kit bought the unit or left the wrong card active");
                }
                yield return FieldClick(Action.Tab,FieldHud.SupportTab);
                steady("Support");
                CheckOrders(hud.HasPanelControl(Action.Buy,(int)Role.Hauler) &&
                    hud.HasPanelControl(Action.Buy,(int)Role.Ambulance) &&
                    hud.HasPanelControl(Action.Buy,Profile.FieldBus.OrderId)==free &&
                    hud.HasPanelControl(Action.AirView,0),"Support");
                var truck=hud.ControlCenter(Action.Buy,(int)Role.Hauler);
                int queued=game.Company.Queue.Count;
                yield return RefocusRight(truck);
                Check(hud.OpenPanel==Action.Support && hud.Hit(truck,out _)==(Action.Buy,(int)Role.Hauler) &&
                    game.Company.Queue.Count==queued,"refocus activated or covered the truck order");
                steady("Support refocus");
                yield return FieldClick(Action.Tab,3);
                CheckOrders(hud.HasPanelControl(Action.Buy,(int)Role.Warden)==free && hud.HasPanelControl(Action.Buy,(int)Role.Mole) &&
                    hud.HasPanelControl(Action.Buy,(int)Role.Tank) && hud.HasPanelControl(Action.Buy,(int)Role.IFV) &&
                    hud.HasPanelControl(Action.Buy,(int)Role.AFV)!=free,"Vehicles");
                yield return FieldClick(Action.Tab,2);
                CheckOrders(hud.HasPanelControl(Action.Buy,(int)Role.Mortar) && hud.HasPanelControl(Action.Buy,(int)Role.Sniper) &&
                    hud.HasPanelControl(Action.Buy,(int)Role.AntiArmor),"Infantry");
                Check(hud.HasPanelControl(Action.Buy,(int)Role.Drone) && hud.Keys,"missing drone crew");
                steady("Infantry orders");
                yield return FieldClick(Action.Tab,2);
                Check(!hud.Keys && hud.OpenPanel==Action.Ground,"infantry tab failed to close");
                steady("Close district orders");
                int jobs=game.WorksInProgress.Count;
                yield return Tap(Key.T);
                Check(field.First==null && field.Mode==Tool.Build && field.Shape==TrenchShape.Drawn &&
                    !hud.Keys && !hud.HasPanelControl(Action.Blueprint,(int)Works.Trench) &&
                    hud.HasPanelControl(Action.TrenchShape,(int)TrenchShape.Drawn) &&
                    hud.HasPanelControl(Action.TrenchShape,(int)TrenchShape.Straight) &&
                    hud.HasPanelControl(Action.TrenchShape,(int)TrenchShape.Zigzag),"trench tools need a selection or cover the field");
                yield return Press(Key.V);
                var start=field.WorldMouse;
                yield return Release();
                Check(field.Linking,"pinning a trench start failed");
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.V));
                yield return Aim(new Vector2(542,398));
                var corner=field.WorldMouse;
                yield return Release();
                var draft=field.Drawn();
                Check(draft.Count==3 && draft[0]==start && draft[1]==corner,"As drawn lost a pinned bend");
                yield return Tap(Key.Backspace);
                Check(field.Linking && field.Drawn().Count==2,"Backspace discarded the whole draft");
                yield return Press(right:true);
                yield return Release();
                Check(!field.Linking,"undo did not release the trench start");
                yield return FieldClick(Action.RepeatBuild);
                Check(field.RepeatBuild,"repeat ignored");
                yield return FieldClick(Action.Blueprint,(int)Works.Wire);
                Check(field.Mode==Tool.Build && field.Construction==Works.Wire && field.RepeatBuild && !hud.Keys &&
                    hud.HasPanelControl(Action.Blueprint,(int)Works.Trench) && !hud.HasPanelControl(Action.Blueprint,(int)Works.Wire) &&
                    !hud.HasPanelControl(Action.TrenchShape,(int)TrenchShape.Drawn),"switching fieldworks kept the previous tool");
                yield return FieldClick(Action.Blueprint,(int)Works.Trench);
                Check(field.Construction==Works.Trench && field.Shape==TrenchShape.Drawn && !field.Linking &&
                    game.WorksInProgress.Count==jobs,"switching tools placed work or kept a draft");
                yield return Press(Key.Escape);
                yield return Press(Key.Z);
                yield return Tap(Key.Digit3);
                Check(field.Mode==Tool.Build && field.Construction==Works.Bunkhouse && !field.RepeatBuild,
                    "bunkhouse shortcut or repeat reset failed");
                yield return FieldClick(Action.Back);
                Check(field.Mode==Tool.Select && game.WorksInProgress.Count==jobs,
                    "preview controls issued work or stayed armed");
                Check(hud.OpenPanel==Action.Ground && field.Paused && game.Ticks==paused,
                    "district orders left a drawer open or advanced paused time");
            }

            IEnumerator VisitAlerts(Town town)
            {
                phase="radio navigation";
                var desk=game.Headquarters;
                var unit=field.First;
                int order=unit.Issued;
                yield return Press(Key.Space);
                Check(field.Paused,"clock running");
                int tick=game.Ticks;
                Check(hud.HasPanelControl(Action.SupplyGroup,unit.Id),"no supply shortcut on the selected squad");
                yield return FieldClick(Action.Person);
                Check(field.SelectedPerson==0 && field.First==unit && !field.Following && unit.Issued==order,
                    "first portrait failed to inspect safely");
                rig.Frame(game.Towns[2].Center,78);
                var origin=rig.Focus;
                float heading=rig.Bearing;
                yield return Tap(Key.L,at:Panel.Field);
                var contest=desk.Log.Find(d=>d.Urgent && d.Position==town.Center);
                Check(contest.Serial>0 && hud.Dispatches,"missing contested town report");
                Picture("RadioLocations");

                // A fresh arrival between hit testing and input must not redirect the click.
                Input(click:Action.VisitReport,id:contest.Serial);
                var other=game.Towns[1];
                desk.LogAt(tick,DeskUpdate.Contested,other.Name+" contested",true,other.Center);
                yield return null;
                Input();
                // Take the supply-map baseline only once the trip from Salt Market has ended.
                yield return Glide();
                Frame(Panel.Field);
                var report=lens.WorldToScreenPoint(town.Center.World(game.Map.Elevation(town.Center)));
                Check(!rig.Gliding && !hud.Dispatches && field.CanReturn && field.Marker==town.Center && hud.Exposed(report) &&
                    Vector2.Distance(lens.ScreenToViewportPoint(report),hud.CommandView.center)<.06f,
                    "radio row moved to the wrong location");
                Check(rig.Span==FieldCamera.Opening && hud.HasPanelControl(Action.ReturnView,0),"radio trip needs a street view and a visible way back");
                Picture("RadioVisit");
                var steady=SteadyField();
                yield return FieldClick(Action.Chart);
                yield return FieldClick(Action.MapOptions);
                yield return FieldClick(Action.MapLayer,(int)MapLayer.Supply);
                var empty=hud.ControlCenter(Action.Map);
                while (hud.OverChart(empty) && hud.Hit(empty,out _).action!=Action.Map) empty.x+=16;
                Check(hud.SupplyOpen && hud.Hit(empty,out _).action==Action.Map,"no empty Supply ground");
                var ground=hud.ToMap(empty);
                yield return ClickRight(empty);
                yield return Tap(Key.C);
                Check(hud.SupplyOpen && !field.Aiming && unit.Issued==order && field.SelectedPerson==0,
                    "Supply right-click or an order key ordered the hidden selection");
                yield return Drag(empty,empty+Vector2.right*3);
                Check((hud.ToMap(empty)-ground).sqrMagnitude<.0001f && field.CanReturn && field.SelectedPerson==0,
                    "a short Supply click changed the survey, alert or inspection");
                yield return Drag(empty,empty-Vector2.right*40);
                yield return FieldClick(Action.Chart);
                Check(field.CanReturn && field.SelectedPerson==0,"Supply pan cleared the alert or inspection");
                steady("Return from Supply to a radio report");
                // N leads to a report for as long as reading it takes, in real time. The trips since then took longer, so it comes in again.
                void Again() => desk.LogAt(tick,DeskUpdate.Contested,other.Name+" contested",true,other.Center);
                Again();
                desk.LogAt(tick,DeskUpdate.Info,"Radio test",true);
                yield return Press(Key.N);
                // The latest located report wins. A second N visits the standing contest.
                Check(field.Marker==other.Center && field.Message.StartsWith(other.Name),$"N missed the latest located report: {field.Message}");
                yield return Release();
                yield return Press(Key.N);
                Check(field.Marker==town.Center,$"N went on to {field.Marker}, {field.Message}, not to the standing contest");
                yield return Release();
                yield return Tap(Key.L,at:Panel.Field);
                yield return Press(click:Action.ReturnView,at:Panel.Field);
                Input();
                yield return Glide();
                Check(!rig.Gliding && !field.CanReturn && Vector2.Distance(rig.Focus,origin)<1 && Mathf.Abs(rig.Span-78)<.1f,
                    "return lost the original view");
                Check(Mathf.Abs(Mathf.DeltaAngle(heading,rig.Bearing))<.01f,"return lost the original heading");
                yield return Tap(Key.L,at:Panel.Field);
                yield return Tap(click:Action.VisitReport,id:contest.Serial,at:Panel.Field);
                yield return Glide();
                yield return Tap(Key.L,at:Panel.Field);
                yield return Tap(click:Action.VisitReport,id:contest.Serial,at:Panel.Field);
                yield return Glide();
                Check(!field.CanReturn && Vector2.Distance(rig.Focus,origin)<1 && Mathf.Abs(rig.Span-78)<.1f,
                    "second click on the report did not return");
                Check(game.Ticks==tick && field.Paused && field.First==unit && unit.Issued==order,
                    "checking an alert changed time, selection or orders");
                yield return Tap(Key.Space);
            }

            void CheckTownView(Town town)
            {
                for (int i=0;i<Town.BlockCount;i++)
                {
                    var at=town.BlockCenter(i);
                    Check(hud.FieldViewport.Contains(lens.WorldToViewportPoint(at.World(game.Map.Elevation(at)))),
                        town.BlockName(i)+" was outside the town view");
                }
            }

            // The opening orders have scored for both sides. Keep this same public
            // picture for all three sizes, before the contest fixture changes it.
            IEnumerator TownTerritory(RenderTexture desktop,RenderTexture compact,RenderTexture small)
            {
                phase="town territory";
                var unit=field.First;
                var focus=rig.Focus;
                float span=rig.Span,bearing=rig.Bearing;
                bool details=hud.UnitDetails;
                int tab=hud.Tab;

                // Leaves the pointer in the corner, away from every panel.
                IEnumerator TapAside(Key key=Key.None,Action click=Action.Ground,int id=0)
                {
                    yield return Press(key,click,id);
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    yield return Aim(new Vector2(8,8));
                }

                Check(field.Paused && field.Selection.Count==1 && hud.ScoreOpen,"missing paused flag order");
                var state=game.StateHash();
                yield return TapAside(Key.Escape);
                Check(!hud.ScoreOpen && field.First==unit && hud.UnitDetails==details,"Esc did more than close the score");
                if (details) yield return TapAside(Key.Escape);
                yield return TapAside(Key.Escape);
                Check(field.First==null && hud.OpenPanel==Action.Ground && hud.TerritoryOpacity==0,
                    "close view did not return to plain terrain");

                // Turn the two home flags across the screen, then undo the same
                // camera input so the existing close-ups keep their original angle.
                void Turn(float spin)
                {
                    for (int i=0;i<42;i++) rig.Steer(.05f,new CameraInput{Spin=spin});
                }
                Turn(-1);
                var center=game.Towns[2].Center;
                float across=0,depth=0;
                foreach (var flag in game.Towns)
                {
                    var offset=flag.Center-center;
                    across=Mathf.Max(across,Mathf.Abs(Vector2.Dot(offset,rig.Right))+Town.SearchRadius);
                    depth=Mathf.Max(depth,Mathf.Abs(Vector2.Dot(offset,rig.North))+Town.SearchRadius);
                }
                IEnumerator FieldView(string name,Action panel)
                {
                    yield return Frames(4);
                    Check(hud.OpenPanel==panel && hud.Pinned==MapLayer.Field && hud.TerritoryOpacity==0 &&
                        hud.GroundOpacity==0 && !field.View.RevealEnemies,
                        "the wide view was coloured like a map in "+name);
                    bool friendly=false,hidden=false;
                    for (int i=0;i<game.Towns.Count;i++)
                    {
                        var flag=game.Towns[i];
                        var hit=hud.Hit(hud.ControlCenter(Action.TownLabel,i),out bool label);
                        Check(label && hit==(Action.TownLabel,i),"covered field flag "+flag.Name+" in "+name);
                        for (int b=0;b<Town.BlockCount;b++)
                        {
                            var block=flag.Block(b);
                            var intel=field.View.Observe(flag);
                            var zone=hud.ZoneAt(flag.BlockCenter(b));
                            friendly|=intel.Block(b)?.Scoring==game.Viewer && zone==1;
                            if (block.Scoring!=-game.Viewer || intel.Last(b).State!=null) continue;
                            Check(zone==0,"unseen street painted in "+name+" / "+flag.BlockName(b));
                            hidden=true;
                        }
                    }
                    Check(friendly && hidden,"missing observed or hidden street in "+name);
                    Picture(name);
                }

                foreach (var (target,suffix) in new[]{(compact,"Compact"),(small,"Small"),(desktop,"")})
                {
                    CaptureTarget(target);
                    // Frame the five flags once, with room for Recruit on the right.
                    float width=Mathf.Max(3.6f*across,2.9f*depth*target.width/target.height);
                    rig.Frame(center+rig.Right*(width*.15f),width*target.height/target.width);
                    yield return FieldView("TownTerritory"+suffix,Action.Ground);
                    var steady=SteadyField();
                    yield return TapAside(click:Action.Tab,id:2);
                    yield return FieldView("TownRecruit"+suffix,Action.Recruit);
                    steady("Recruit "+suffix);
                    var recruit=hud.ControlCenter(Action.Buy,(int)Role.Line);
                    Check(hud.Hit(recruit,out _)==(Action.Buy,(int)Role.Line),"covered recruit order "+suffix);
                    if (target==desktop)
                    {
                        if (hud.Tab!=tab) yield return TapAside(click:Action.Tab,id:tab);
                    }
                    // The tiles of a low window lie over the map until they are closed.
                    if (!hud.HasPanelControl(Action.MapOptions,0)) yield return TapAside(click:Action.Back);
                    yield return TapAside(click:Action.MapOptions);
                    yield return TapAside(click:Action.MapLayer,id:(int)MapLayer.Control);
                    Check(hud.ExpandedMap && hud.TerritoryOpacity==0 && hud.HasPanelControl(Action.PinLayer,(int)MapLayer.Control),
                        "Control map unavailable "+suffix);
                    Picture("TownControlMap"+suffix);
                    if (target!=desktop) yield return TapAside(Key.Escape);
                    else
                    {
                        // Same paused tick. Reveal a block of the rival's that none of ours has seen, then hide it again.
                        field.View.RevealEnemies=true;
                        yield return null;
                        yield return null;
                        Town rival=null;
                        int slot=-1;
                        foreach (var flag in game.Towns)
                            for (int b=0;b<Town.BlockCount;b++)
                                if (flag.Known(game.Viewer).Seen[b].State==null && flag.Block(b).Scoring==-game.Viewer) { rival=flag; slot=b; }
                        Check(rival!=null && hud.ZoneAt(rival.BlockCenter(slot))==2,"missing street with fog disabled");
                        Save("TownRevealed");
                        field.View.RevealEnemies=false;
                        yield return null;
                        yield return null;
                        Check(field.View.Observe(rival).Block(slot)==null && hud.ZoneAt(rival.BlockCenter(slot))==0,
                            "rival street persisted after losing observation");
                        Save("TownFogRestored");
                        // The chart keeps room for its own bars, so its middle is not the middle of the land. Point at the town itself.
                        var market=hud.ControlCenter(Action.Map);
                        var under=hud.ToMap(market);
                        var across40=hud.ToMap(market+new Vector2(40,40))-under;
                        market+=new Vector2((center.x-under.x)/across40.x,(center.y-under.y)/across40.y)*40;
                        under=hud.ToMap(market);
                        yield return ZoomStreet(market,5);
                        Check(hud.ZoomedDistrict && Vector2.Distance(hud.ToMap(market),center)<1,$"Control drifted off Salt Market: town at {center}, "+
                            $"under the pointer {under} before the wheel, {hud.ToMap(market)} after it, zoomed {hud.ZoomedDistrict}, map open {hud.ExpandedMap}");
                        Save("TownStreet");
                        yield return TapAside(click:Action.Overview);
                        Check(hud.ExpandedMap && !hud.ZoomedDistrict,"Control lost the full district");
                    }
                }

                yield return TapAside(click:Action.PinLayer,id:(int)MapLayer.Control);
                // Resolve the field labels after the press folds the chart.
                Canvas.ForceUpdateCanvases();
                var town=game.Towns[0];
                string ViewState() => $"{town.Name} at {town.Center}, focus {rig.Focus}, span {rig.Span:F2}, "+
                    $"gliding {rig.Gliding}, HUD inset {hud.Inset:F3}, panel {hud.OpenPanel}, "+
                    $"pin {hud.Pinned}, opacity {hud.TerritoryOpacity:F2}";
                Check(!hud.ExpandedMap && hud.Pinned==MapLayer.Control && hud.TerritoryOpacity>0 &&
                    hud.Inset==0,"wide pin did not restore the full field: "+ViewState());
                yield return TapAside(click:Action.TownLabel);
                Check(rig.Gliding,"flag click did not start navigation: "+ViewState());
                yield return Glide();
                Check(!rig.Gliding && Vector2.Distance(rig.Focus,town.Center)<1 &&
                    hud.Pinned==MapLayer.Control && hud.TerritoryOpacity>0,"flag click lost the pinned overlay: "+ViewState());
                CheckTownView(town);
                Save("TownBlocks",desktop);
                yield return FrameFor(town.Center,42,1);
                Check(rig.Span<62 && hud.Pinned==MapLayer.Control && hud.TerritoryOpacity>0,
                    "zooming to the street lost the pinned close overlay: "+ViewState());
                yield return TapAside(click:Action.MapOptions);
                yield return TapAside(click:Action.PinLayer);
                Check(hud.Pinned==MapLayer.Field && hud.TerritoryOpacity==0,"unpin left close territory visible: "+ViewState());
                Turn(1);
                yield return FrameFor(focus,62,1);
                Check(hud.GroundOpacity==0 && hud.TerritoryOpacity==0,"control obscured the unit view");
                yield return FrameFor(focus,300,1);
                Check(!hud.ExpandedMap && hud.GroundOpacity==0 && hud.TerritoryOpacity==0,
                    "zooming out turned the field into a map");
                rig.Frame(focus,span);
                yield return TapAside(click:Action.ToggleRoster);
                yield return TapAside(click:Action.Group,id:unit.Id);
                yield return TapAside(click:Action.ToggleRoster);
                if (details) yield return TapAside(click:Action.ToggleUnit);
                yield return TapAside(click:Action.ToggleScore);
                Check(field.Paused && game.StateHash()==state && field.First==unit && hud.UnitDetails==details &&
                    hud.ScoreOpen && hud.Tab==tab && rig.Focus==focus && rig.Span==span &&
                    Mathf.Abs(Mathf.DeltaAngle(bearing,rig.Bearing))<.01f,
                    "territory inspection changed the battle or selection");
            }

            // One battle for the towns and the rematch after it. Each step starts from the field the one before it left.
            internal IEnumerator TownBattle()
            {
                yield return Launch();
                yield return ChooseTowns();
                yield return Navigate();
                yield return OrderUnits();
                yield return ScoreFirst();
                yield return Contest();
                yield return WinTowns();
                yield return Rematch();
                yield return FaceGround();
                yield return OrderToFlag();
                yield return MarkVehicle();
                yield return MarkSoldier();
                yield return GuardPerimeter();
                yield return OrderCompany();
                yield return WarnOfEmptyGun();
                yield return CountHits();
                yield return VisitHull();
            }

            Town First => game.Towns[0];
            int Shortcut => PlayerCheck.field.Prefs.Fast.Value;
            int infantryId, paused;
            // The firing range beside the town, and the vehicle that is shot up on it.
            Vector2 axis, clear;
            Group struck;

            IEnumerator OpenControl()
            {
                yield return Tap(Key.M);
                yield return FieldClick(Action.MapOptions);
                yield return FieldClick(Action.MapLayer,(int)MapLayer.Control);
            }

            IEnumerator ChooseTowns()
            {
                phase="new battle";
                yield return Press(click:Action.Setup,at:Panel.Setup);
                Check(field.Setup.Towns && field.Setup.TownTarget==Town.Short,"wrong Town Control defaults");
                yield return Release(Panel.Setup);
                yield return Press(click:Action.TownGoal,id:Town.Standard,at:Panel.Setup);
                Check(field.Setup.TownTarget==Town.Standard,"standard goal ignored");
                yield return Release();
                yield return Press(click:Action.TownGoal,id:Town.Short,at:Panel.Setup);
                Check(field.Setup.TownTarget==Town.Short,"point goal ignored");
                Input(Key.Enter);
                yield return Arrive(Panel.Field);
                Check(game.Rules.Towns && game.Rules.TownTarget==Town.Short && game.Towns.Count==5 && !field.Paused,"wrong setup");
                Picture("TownOpening");
            }

            IEnumerator Navigate()
            {
                phase="navigation";
                yield return Press(click:Action.Pause,at:Panel.Field);
                Check(field.Paused,"pause button ignored");
                yield return Release();
                var inset=hud.ControlCenter(Action.Map);
                Check(hud.UnitShortcuts()>0,"army strip missing before hover");
                yield return HoverUnits();
                var strip=hud.ShortcutPoint(0);
                var score=hud.ScoreButton();
                int shortcuts=hud.UnitShortcuts();
                yield return FieldClick(Action.ToggleScore);
                Check(hud.UnitShortcuts()==shortcuts,"opening score hid army shortcuts");
                yield return HoverUnits();
                Check(hud.ScoreOpen && hud.OpenPanel==Action.Ground && hud.Inset==0 &&
                    hud.ControlCenter(Action.Map)==inset && hud.OverChart(inset) && shortcuts>0 &&
                    hud.UnitShortcuts()==shortcuts && hud.FirstShortcutAtEdge() && hud.ShortcutPoint(0)==strip &&
                    hud.Hit(strip,out _)==(Action.Group,0) && !hud.HasPanelControl(Action.Back,0),
                    "town forecast moved the map or unit strip, or opened a drawer");
                Check(hud.ScoreButton()==score,"second click would miss the score");
                yield return FieldClick(Action.ToggleScore);
                Check(!hud.ScoreOpen && field.Paused,"second score click did not fold the forecast");
                yield return FieldClick(Action.ToggleRoster);
                Check(hud.OpenPanel==Action.ToggleRoster && hud.ControlCenter(Action.Map)==inset,
                    "opening Units moved the minimap");
                yield return FieldClick(Action.ToggleScore);
                Check(hud.ScoreOpen && hud.OpenPanel==Action.ToggleRoster && hud.ControlCenter(Action.Map)==inset,
                    "forecast replaced the roster or minimap");
                yield return FieldClick(Action.ToggleRoster);
                paused=game.Ticks;
                int shortcut=Shortcut;
                Check(field.MatchSpeed==1,"match did not start at 1x");
                yield return Rate(FieldGame.HalfSpeed);
                yield return null;
                yield return Release();
                Check(field.Paused && field.MatchSpeed==.5f && game.Ticks==paused,"half speed changed paused time");
                Picture("HalfSpeedPaused");
                yield return Press(click:Action.Pause);
                Input();
                int slowStart=game.Ticks;
                yield return Frames(60);
                Check(!field.Paused && field.MatchSpeed==.5f && game.Ticks-slowStart==10,"half-speed simulation clock");
                yield return Press(Key.Period);
                Check(field.MatchSpeed==1,"half speed did not return to normal");
                yield return Press(Key.Space);
                paused=game.Ticks;
                foreach (float expected in new[]{.5f,.5f,1,2,3,4,4})
                {
                    yield return Release();
                    yield return Press(expected<1 ? Key.LeftBracket : Key.RightBracket);
                    Check(field.Paused && game.Ticks==paused && field.MatchSpeed==expected,
                        "stepping the paused clock to "+expected);
                }
                yield return Release();
                foreach (int rate in new[]{2,4,1,3})
                {
                    yield return Rate(rate);
                    yield return null;
                    Frame(Panel.Field);
                    yield return Release();
                    Check(field.Paused && game.Ticks==paused && field.MatchSpeed==rate &&
                        field.Prefs.Fast.Value==shortcut,"paused speed selection "+rate);
                }
                Picture("SpeedPaused");
                var beforeVisit=game.StateHash();
                yield return FieldClick(Action.MapLayer,(int)MapLayer.Supply);
                Check(hud.SupplyOpen && field.Paused,"supplies did not open the supply map");
                yield return Tap(Key.M,at:Panel.Field);
                Check(!hud.ExpandedMap,"supply map stayed open");
                yield return FieldClick(Action.Town,3);
                yield return Frames(24);
                Check(!hud.ScoreOpen && game.StateHash()==beforeVisit,"flag inspection kept the score open or changed the battle");
                CheckTownView(game.Towns[3]);
                yield return Press(Key.M,at:Panel.Field);
                Check(hud.ExpandedMap,"chart closed");
                Picture("TownChart");
                yield return Press(click:Action.TownLabel,id:2);
                Input();
                yield return Frames(24);
                Frame(Panel.Field);
                Check(!hud.ExpandedMap,"chart label left the map open");
                CheckTownView(game.Towns[2]);
                yield return Tap(click:Action.ToggleScore);
                yield return Press(click:Action.Town);
                Input();
                yield return Frames(24);
                Frame(Panel.Field);
                Check(field.Paused && game.Ticks==paused,"scoreboard click ended the pause");
                CheckTownView(First);
                infantryId=-1;
                foreach (var g in game.Groups) if (g.Role==Role.Line) infantryId=g.Id;
                Check(infantryId>=0,"no infantry");
                yield return Tap(click:Action.ToggleRoster);
                yield return Press(click:Action.Group,id:infantryId,at:Panel.Field);
            }

            IEnumerator OrderUnits()
            {
                phase="unit orders";
                var squad=game.Groups[infantryId];
                yield return Release();
                yield return Press(Key.LeftShift,Action.Group,2,at:Panel.Field);
                Check(field.Selection.Count==2 && !game.Groups[2].Stats.Human,"mixed selection missing");
                yield return Release();
                Check(!hud.UnitDetails && hud.HasPanelControl(Action.FieldOrders,0) &&
                    !hud.HasPanelControl(Action.Posture,(int)Stance.Prone),"mixed selection did not fold secondary orders into More");
                int previous=squad.Issued;
                yield return Press(Key.LeftShift,Action.Group,2);
                Check(field.First==squad && field.Selection.Count==1 && squad.Issued==previous,"removing a unit issued an order");
                yield return Release();
                yield return Tap(Key.LeftShift,Action.Group,2);
                Check(field.Selection.Count==2 && squad.Issued==previous,"restoring the mixed selection failed");
                yield return FieldClick(Action.FieldOrders);
                Check(hud.OpenPanel==Action.FieldOrders && !hud.UnitDetails && hud.HasPanelControl(Action.Posture,(int)Stance.Prone) &&
                    hud.HasPanelControl(Action.Suppress,0) && hud.HasPanelControl(Action.Tempo,(int)Tempo.Quiet) && squad.Issued==previous,
                    "More lost mixed-squad orders or changed the selected squad");
                yield return Press(click:Action.Posture,id:(int)Stance.Prone,at:Panel.Field);
                Check(game.Posture(squad)==Stance.Prone && game.Posture(game.Groups[2])==null,"mixed stance");
                for (int i=0;i<2;i++)
                {
                    yield return Release();
                    yield return Press(click:Action.Suppress,at:Panel.Field);
                    Check(game.SuppressionOrdered(field.Selection)==(i==0) && game.Posture(squad)==Stance.Prone,
                        "suppressive fire toggle or stance changed");
                }
                yield return Release();
                yield return FieldClick(Action.Tab,1);
                yield return Press(click:Action.Build,id:(int)Works.Trench,at:Panel.Field);
                Check(field.DiggingIn,"the trench card did not put the selected squad to digging");
                // Earlier jumps leave a way back of their own, so the view itself says whether the alert took it.
                var held=rig.Focus;
                yield return Press(Key.N);
                Check(field.DiggingIn && !rig.Gliding && Vector2.Distance(rig.Focus,held)<1,"alert interrupted the trench tool");
                yield return Press(Key.Escape,at:Panel.Field);
                Check(!field.DiggingIn && field.Selection.Count==2 && game.Posture(squad)==Stance.Prone,"Esc lost orders");
                yield return Release();
                yield return Tap(click:Action.ToggleRoster);
                yield return Tap(click:Action.Group,id:infantryId,at:Panel.Field);
                yield return FieldClick(Action.FieldOrders);
                yield return Press(click:Action.Posture,id:-1,at:Panel.Field);
                Check(game.Posture(squad)==null,"Auto ignored");
                yield return Release();
                yield return FieldClick(Action.FieldOrders);

                // Pick an uncovered roof near the objective through the native mouse path.
                float supplies=game.Supplies;
                Structure roof=null;
                foreach (var b in game.Structures)
                {
                    var p=lens.WorldToScreenPoint(b.Center.World(game.Map.Natural(b.Center)+.3f));
                    if (!b.Holdable || p.z<=0 || !lens.pixelRect.Contains(p) || hud.Hit(p,out _).action!=Action.Ground) continue;
                    if (b.Service!=null || b.Inside>0 || field.StructureUnder(p)!=b) continue;
                    // Hover before starting a new click on the roof.
                    yield return Aim(p);
                    if (field.Hovered!=null && field.Hovered.Garrison!=b.Id) continue;
                    Check(!mouse.leftButton.isPressed && field.HoveredStructure==b,"roof missed on hover");
                    roof=b;
                    yield return Aim(p,left:true);
                    Point(p);
                    break;
                }
                yield return null;
                Frame(Panel.Field);
                Check(roof!=null,$"no uncovered roof near {rig.Focus}");
                Check(field.House==roof && hud.HasPanelControl(Action.Reinforce,0) && !squad.Pending,
                    "left-click missed house options or issued an order");
                Check(hud.HasPanelControl(Action.Fortify,0)==(game.RefitError(roof,Works.Fortify)==null),
                    "Fortify ignored local control");
                yield return Release();
                var house=field.House;
                yield return Rate(4);
                yield return null;
                Frame(Panel.Field);
                Check(field.House==house && field.Paused && game.Ticks==paused && field.MatchSpeed==4,
                    "changing speed interrupted house orders");
                yield return Press(Key.LeftBracket);
                Check(field.MatchSpeed==3 && field.House==house,"slowing down interrupted house orders");
                yield return Release();
                yield return Press(click:Action.Reinforce,right:true,at:Panel.Field);
                Check(field.House==null && game.Supplies==supplies && !squad.Pending,"right-click confirmed house order");
                yield return Release();
                var partner=game.Groups[0];
                yield return FieldClick(Action.ToggleRoster);
                yield return Tap(Key.LeftShift,Action.Group,partner.Id);
                yield return FieldClick(Action.FieldOrders);
                yield return FieldClick(Action.OuterStreets);
                yield return Press(click:Action.Town,at:Panel.Field);
                bool Outer(Group g)
                {
                    int block=First.BlockAt(g.Destination);
                    return block>=0 && First.OuterPost(block)==g.Destination;
                }
                Check(Outer(squad) && Outer(partner) && squad.Destination!=partner.Destination,"outer street order missed its blocks");
                Picture("TownOuterStreets");
                yield return Release();
                yield return Press(Key.LeftShift,Action.Town,right:true,at:Panel.Field);
                Check(!hud.ScoreOpen && squad.Pending && partner.Pending &&
                    First.Contains(squad.Destination) && First.Contains(partner.Destination) &&
                    First.BlockAt(squad.Destination)!=First.BlockAt(partner.Destination),"town order did not split the two squads");
                yield return Release();
                yield return Tap(Key.LeftShift,Action.Group,partner.Id);
                Check(field.First==squad && field.Selection.Count==1,"lost the original squad after ordering both");
                yield return Press(Key.Space,at:Panel.Field);
                Check(!field.Paused && field.MatchSpeed==3,"resume at selected speed");
                Input();
                int resumedAt=game.Ticks;
                yield return Frames(12);
                Check(game.Ticks-resumedAt==12,"3x simulation clock");
                yield return Press(Key.Period);
                Check(field.MatchSpeed==1,"speed Shortcut did not return to normal");
                yield return Release();
                yield return Press(Key.Period);
                Check(field.MatchSpeed==Shortcut,"saved speed shortcut ignored");
            }

            IEnumerator ScoreFirst()
            {
                phase="control";
                // Fast-forward only the sim between frames. The first flag must be
                // reached on foot via the order above, not awarded by the fixture.
                // Capture after the first second, when elapsed time no longer equals the side ID.
                while (First.Claim<2 && game.Ticks<2400) game.Tick();
                Check(First.Claimant==game.Viewer && First.Claim>=2 && First.Income==0,"missing friendly capture phase");
                yield return Release(Panel.Field);
                if (hud.OpenPanel==Action.ToggleRoster) yield return FieldClick(Action.ToggleRoster);
                Picture("TownClaimBar");
                yield return FieldClick(Action.ToggleScore);
                Picture("TownClaim");
                while (game.CompanyScore==0 && game.Ticks<2400) game.Tick();
                Check(First.Owner==1 && game.CompanyScore>0,"infantry never scored");
                yield return Release(Panel.Field);
                var wide=lens.targetTexture;
                Save("TownPace",wide);
                var narrow=CaptureBuffer(844,390);
                var small=CaptureBuffer(585,338);
                try
                {
                    CaptureTarget(narrow);
                    yield return Frames(4);
                    Frame(Panel.Field);
                    for (int i=0;i<game.Towns.Count;i++)
                        Check(hud.Hit(hud.ControlCenter(Action.Town,i),out _)==(Action.Town,i),"compact flag covered "+i);
                    Save("TownPaceCompact",narrow);
                    // The two opening marches can finish a few seconds apart on Red Salt.
                    while (game.RivalScore==0 && game.Ticks<6000) game.Tick();
                    Debug.Log($"FLOW the rival scores first at {game.Seconds:F0} s, we have {game.CompanyScore}");
                    Check(game.RivalScore>0,$"rival infantry never scored in {game.Seconds:F0} s, holds {System.Linq.Enumerable.Count(game.Towns,t => t.Owner<0)} towns");
                    yield return Press(Key.Space);
                    yield return TownTerritory(wide,narrow,small);
                    Input(Key.Space);
                }
                finally
                {
                    CaptureTarget(wide);
                    narrow.Release();
                    Destroy(narrow);
                    small.Release();
                    Destroy(small);
                }
                yield return null;
                Input();
                Check(!field.Paused && field.MatchSpeed==Shortcut,"territory inspection changed the clock");
            }

            IEnumerator Contest()
            {
                phase="control";
                var contested=game.StageTownContest();
                Check(First.Contested && First.Scoring==0,"contest did not interrupt income");
                yield return null;
                Frame(Panel.Field);
                Picture("TownContest");
                yield return OpenControl();
                Check(hud.ExpandedMap && hud.ContestedAt(contested),"control map missed contested town");
                Picture("TownControl");
                yield return Tap(click:Action.PinLayer,id:(int)MapLayer.Control);
                Check(!hud.ExpandedMap && hud.FieldLayer==MapLayer.Control && hud.ContestedAt(contested),"field overlay missed contest");
                Picture("ControlField");
                yield return Release();
                yield return FieldClick(Action.MapOptions);
                yield return Press(click:Action.PinLayer);
                Check(hud.FieldLayer==MapLayer.Field,"control overlay stayed pinned");
                yield return VisitAlerts(First);
            }

            IEnumerator WinTowns()
            {
                phase="town victory";
                game.FinishTownCheck();
                yield return null;
                while (field.Holding) yield return null;
                Frame(Panel.Report);
                Check(!hud.HasPanelControl(Action.NextAlert,0),"live controls on the results log");
                Check(game.Result==Ending.TownsWon && game.CompanyScore>=game.Rules.TownTarget,"missing point victory");
                field.HandsOff=0;
                yield return LookBack();
            }

            IEnumerator Rematch()
            {
                phase="town rematch";
                var won=game;
                Input(Key.Enter);
                yield return Arrive(Panel.Field);
                Check(game!=won && game.Rules.Towns && game.Rules.TownTarget==Town.Short && game.Winner==0 &&
                    game.CompanyScore==0 && game.RivalScore==0,"stale score or mode");
                Check(field.MatchSpeed==1,"rematch retained fast forward");
                foreach (var flag in game.Towns)
                    Check(flag.Owner==0 && !flag.Contested && flag.Claim==0,"stale "+flag.Name);
            }

            IEnumerator FaceGround()
            {
                phase="ground facing";
                yield return Release();
                if (!field.Paused) { Input(Key.Space); yield return null; }
                yield return Press(Key.N);
                Check(!field.CanReturn && field.Message.Contains("No alert"),"rematch retained radio locations");
                yield return Release();
                yield return Tap(click:Action.ToggleRoster);
                yield return Tap(click:Action.Group,id:infantryId);
                yield return Press(Key.LeftShift,Action.Group,2);
                Input();
                yield return Frames(36);
                Check(field.Selection.Count==2 && field.Paused,"missing paused pair");
                // Capture advances in fixed steps even while the battle is paused.
                IEnumerator PreviewTime(float seconds)
                {
                    float end=Time.unscaledTime+seconds;
                    while (Time.unscaledTime<end) yield return null;
                }
                IEnumerator DragOut(Vector2 from,Vector2 to)
                {
                    yield return Aim(from,right:true);
                    yield return Aim(to,right:true);
                    yield return PreviewTime(.12f);
                }
                yield return FindGround(new Vector2(350,240),new Vector2(65,54),10,80,
                    () => field.Selection.TrueForAll(g => game.Map.PassableGoal(field.WorldMouse,g.Stats.Travel)),"no ground for facing test");
                Vector2 press=ground, turn=new(94,47), drag=press+turn;
                var first=field.Selection[0];
                var second=field.Selection[1];
                var anchor=field.WorldMouse;
                yield return DragOut(press,drag);
                Frame(Panel.Field);
                Check(field.Aiming && field.AimHeading.sqrMagnitude>.99f && !first.Pending && !second.Pending,"premature move");
                Check(hud.MoveSignCount==2 && field.MovePreviewAt==anchor && Vector2.Dot(field.MoveFront,field.AimHeading)>.99f,
                    "the drag did not turn both places around the pressed point");
                Picture("MoveFacing");
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
                yield return null;
                yield return Aim(drag);
                Check(!field.Aiming && field.Selection.Count==2 && !first.Pending && !second.Pending &&
                    field.MovePreview.Count==0 && hud.MoveSignCount==0,"cancelled move committed or left signs");
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return DragOut(press,drag);
                Check(field.MovePreview.Count==2,"no formation after cancelling and aiming again");
                var leftGoal=field.MovePreview[0].Point;
                var rightGoal=field.MovePreview[1].Point;
                Check(leftGoal!=rightGoal && field.MovePreview[0].Unit==first && field.MovePreview[1].Unit==second,
                    "formation lost a unit or assigned one point twice");
                yield return Aim(drag);
                Check(!field.Aiming && first.Pending && second.Pending && first.Destination==leftGoal &&
                    second.Destination==rightGoal,"drag sent different destinations than the preview");
                Frame(Panel.Field);
                Check(hud.MoveSignCount==2,"release dropped the settling signs");
                yield return PreviewTime(.51f);
                Frame(Panel.Field);
                Check(hud.MoveSignCount==0,"settling signs survived half a second");
                yield return Aim(press,right:true);
                Check(field.AimHeading==default && field.MovePreview.Count==2,"ordinary click retained facing");
                leftGoal=field.MovePreview[0].Point;
                rightGoal=field.MovePreview[1].Point;
                yield return Aim(press);
                Check(first.Destination==leftGoal && second.Destination==rightGoal,"ordinary click changed the shown places");
                var carrier=game.StageCheck(1,Role.IFV,game.Company.Yard);
                game.Tick();
                var vehicle=game.Groups[carrier.Id];
                field.Selection.Clear();
                field.Selection.Add(vehicle);
                for (int n=1;n<=2;n++)
                {
                    if (n==2)
                    {
                        field.Selection.Insert(0,first);
                        // A group shows its vehicles on the ground only from close by.
                        rig.Frame(rig.Focus,55);
                        yield return Glide();
                        Check(!rig.Gliding && !rig.Wide,$"the lens stays {rig.Span:F0} m wide");
                    }
                    // Adding the vehicle changes world labels and the HUD. Pick
                    // fresh open ground with clearance for both formation slots.
                    yield return FindGround(new Vector2(500,330),new Vector2(44,37),8,64,
                        () => game.Map.PassableGoal(field.WorldMouse,vehicle.Stats.Travel),"no vehicle slot");
                    (press,drag)=(ground,ground+turn);
                    yield return DragOut(press,drag);
                    Frame(Panel.Field);
                    Check(field.Aiming && field.View.ArrivalCount==1,$"missing vehicle preview n={n} selection={field.Selection.Count} aiming={field.Aiming} heading={field.AimHeading}");
                    var body=field.View.ArrivalBody(0);
                    Check(hud.MoveSignCount==(n==1?0:n),"arrival signs did not match the selection");
                    var expected=n==1 ? game.MoveGoal(field.AimPoint) : field.MovePreview[1].Point;
                    var facing=n==1 ? field.AimHeading : field.MoveFront;
                    Check((body.position.Ground()-expected).magnitude<.01f &&
                        Vector2.Dot(-body.forward.Ground(),facing)>.95f,"preview slot or orientation");
                    Picture(n==1?"ArrivalVehicle":"ArrivalMixed");
                    if (n==1)
                    {
                        yield return Aim(press,right:true);
                        Check(field.View.ArrivalCount==0,"preview remained below drag threshold");
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
                        yield return null;
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    }
                    yield return Aim(drag);
                    Check(!field.Aiming && !body.gameObject.activeSelf && field.View.ArrivalCount==0,"preview survived release");
                    if (n==2)
                        Check((vehicle.Destination-expected).magnitude<.1f,"order did not match preview");
                }
            }

            IEnumerator OrderToFlag()
            {
                phase="vehicle flag order";
                var truck=game.Groups[2];
                int issued=truck.Issued;
                yield return Press(Key.Digit3);
                Check(field.Selection.Count==1 && field.First==truck && truck.Role==Role.Hauler,
                    "shortcut 3 did not select the starting truck");
                yield return Release();
                yield return Tap(click:Action.ToggleScore);
                yield return Press(click:Action.Town,right:true,at:Panel.Field);
                Check(truck.Issued>issued && truck.Pending && truck.Destination==game.Towns[0].Center &&
                    field.PriorityMessage && field.Message.Contains("infantry"),"vehicle flag order or guidance missing");
                Picture("TownVehicle");
            }

            IEnumerator MarkVehicle()
            {
                phase="AT vehicle priority";
                axis=rig.Right;
                clear=game.OpenField(axis);
                var atTeam=game.StageCheck(1,Role.AntiArmor,clear-axis*10);
                var ifv=game.StageCheck(-1,Role.IFV,clear+axis*10).Leader;
                game.Tick();
                field.Selection.Clear();
                field.Selection.Add(game.Groups[atTeam.Id]);
                rig.Frame(ifv.Position,32);
                yield return Release();
                Check(field.View.DisplayedAlpha(ifv.Key,out var hull)>0,"IFV is missing from the field");
                Vector2 aim=lens.WorldToScreenPoint(hull+Vector3.up);
                int before=field.First.Issued;
                yield return ClickRight(aim);
                Check(atTeam.ForcedTarget?.Key==ifv.Key && !field.Aiming && field.First.Issued==before,
                    "right-clicking an IFV issued a move or missed the live hull");
                Picture("AtVehiclePriority");

                phase="fire controls";
                yield return Tap(click:Action.HoldFire);
                Check(atTeam.HoldFire && !atTeam.ForcedTarget.HasValue,"hold fire did not cancel the mark");
                yield return TapOrder(Action.FieldPick,(int)FieldOp.Smoke);
                Check(field.Mode==Tool.FieldPoint && field.FieldChoice==FieldOp.Smoke && atTeam.HoldFire,
                    "smoke key did not open its target picker or changed a fire order");
                yield return Tap(Key.Escape);
                yield return TapOrder(Action.ForceTarget);
                Check(field.Mode==Tool.ForceTarget,"target picker shortcut missing");
                yield return Tap(Key.Escape);
                Check(field.Mode==Tool.Select && atTeam.HoldFire && field.First.Issued==before,
                    "cancel changed the fire order or route");
                yield return Press(click:Action.ForceTarget);
                Vector2 empty=lens.WorldToScreenPoint(hull-axis.World(0)*8);
                yield return Aim(empty);
                yield return Aim(empty,left:true);
                Check(field.Mode==Tool.ForceTarget && !field.PriorityMessage && atTeam.HoldFire &&
                    !atTeam.ForcedTarget.HasValue && field.First.Issued==before,"empty pick masked the next hover or changed orders");
                yield return Aim(aim);
                yield return Aim(aim,left:true);
                yield return Aim(aim);
                Check(field.Mode==Tool.Select && !atTeam.HoldFire && atTeam.ForcedTarget?.Key==ifv.Key,
                    "left-click failed to release hold fire and target the displayed hull");
                yield return TapOrder(Action.ClearFire);
                Check(!atTeam.HoldFire && !atTeam.ForcedTarget.HasValue && field.First.Issued==before,
                    "fire at will did not preserve the movement order");
            }

            IEnumerator MarkSoldier()
            {
                phase="mixed fire orders";
                var rifles=game.StageCheck(1,Role.Line,clear-axis*6);
                var unarmed=game.StageCheck(1,Role.Hauler,clear-axis*14);
                var soldier=game.StageCheck(-1,Role.Sniper,clear+axis*2).Leader;
                soldier.Team.OrderedStance=Stance.Prone;
                soldier.Stance=Stance.Prone;
                game.Tick();
                field.Selection.Clear();
                field.Selection.Add(game.Groups[rifles.Id]);
                field.Selection.Add(game.Groups[unarmed.Id]);
                rig.Frame(soldier.Position,24);
                yield return Release();
                // His body takes its place at the end of the first frame that shows him.
                yield return null;
                Check(field.View.TargetBounds(soldier.Key,out var targetFrame,out var targetBox) &&
                    targetBox.size.y<1 && targetBox.max.z>.8f,"missing prone infantry target");
                var aimCenter=targetFrame.TransformPoint(targetBox.center);
                Vector2 chest=lens.WorldToScreenPoint(aimCenter);
                yield return Aim(lens.WorldToScreenPoint(targetFrame.TransformPoint(new Vector3(0,.2f,.8f))));
                Check(hud.EnemyUnderPointer(out var pickedAt)?.Key==soldier.Key && (pickedAt-aimCenter).sqrMagnitude<.0001f,
                    "clicking a prone soldier's legs missed or moved the reticle off the body");
                int truckOrder=game.Groups[unarmed.Id].Issued;
                yield return ClickRight(chest);
                Check(rifles.ForcedTarget?.Key==soldier.Key && !unarmed.ForcedTarget.HasValue &&
                    game.Groups[unarmed.Id].Issued==truckOrder,"mixed click missed a soldier or moved an unarmed truck");
                yield return TapOrder(Action.HoldFire);
                Check(rifles.HoldFire && !unarmed.HoldFire,"hold fire shortcut reached the wrong units");
                yield return Tap(click:Action.FireAtWill);
                Check(!rifles.HoldFire && !rifles.ForcedTarget.HasValue,"automatic fire button left an order active");

                // Keep the sighting and lens. The same man's legs now lie below the old ground.
                phase="prone soldier in a crater";
                var bowl=soldier.Position;
                game.Crater(bowl.World(game.Map.CollisionFloor(bowl)),BlastCharge.Hellfire);
                Check(game.Map.GroundHeight(bowl)<game.Map.Elevation(bowl)-.4f,"the shell hole was not observed");
                yield return null;
                // He lies on the floor of the hole at the end of that frame.
                yield return null;
                Check(field.View.TargetBounds(soldier.Key,out targetFrame,out targetBox),"lost the prone soldier in the shell hole");
                yield return Aim(lens.WorldToScreenPoint(targetFrame.TransformPoint(new Vector3(0,.2f,.8f))));
                var floorPoint=rig.PointerPoint(field.Pointer,out _);
                Check(floorPoint.y<game.Map.Elevation(floorPoint.Ground())-.2f &&
                    targetFrame.TransformPoint(targetBox.center).y<aimCenter.y-.2f &&
                    field.View.Pick(field,field.Pointer).enemy is int proneSlot &&
                    field.View.EnemyPoses[proneSlot].Key==soldier.Key,
                    "picking stopped above the prone soldier in the crater");
                int strikeKey=field.AirGroundKey();
                Check(strikeKey==game.Map.Size.StrikePointKey(floorPoint.Ground()) &&
                    game.Map.Size.TryStrikePoint(strikeKey,out var strikeAt) &&
                    field.View.AirSurface(strikeAt,out bool strikeRoof).y==game.Map.GroundHeight(strikeAt) && !strikeRoof,
                    "the drone marker missed the surveyed floor under the pointer");
            }

            IEnumerator GuardPerimeter()
            {
                phase="town perimeter";
                field.Selection.Clear();
                var market=game.Towns[2];
                rig.Frame(market.Center,185);
                game.StageTownPatrol(1,market);
                game.StageCheck(1,Role.Line,market.BlockCenter(0));
                void Advance(int seconds)
                {
                    int end=(game.Ticks/Production.TicksPerSecond+seconds)*Production.TicksPerSecond;
                    while (game.Ticks<end && game.Winner==0) game.Tick();
                }
                Advance(Town.Seconds);
                Check(market.Owner==1 && market.Income==1 && market.Scoring==0,"rear capture timer or early payment");
                Advance(1);
                Check(market.Held(1)==1 && market.Scoring==1,"one block inside friendly territory did not score");
                yield return OpenControl();
                Check(hud.ExpandedMap && hud.HasPanelControl(Action.PinLayer,(int)MapLayer.Control),"missing town control map");
                Picture("TownRear");
                int points=game.CompanyScore;
                game.Headquarters.Receive(new Sighting(game.Teams(-1)[0].Leader.Key,game.Ticks,"Scout",market.Center+Vector2.up*86,
                    Vector2.left,Role.Line),game.Ticks);
                Advance(1);
                yield return null;
                Check(market.RequiredBlocks(1)==2 && market.Held(1)==1 && market.Income==0 &&
                    game.CompanyScore==points,"one block scored beside an enemy approach");
                Picture("TownFront");
                game.StageCheck(1,Role.Guard,market.BlockCenter(2));
                Advance(Town.Seconds+1);
                yield return null;
                Check(market.RequiredBlocks(1)==2 && market.Held(1)==2 && market.Scoring==1 &&
                    game.CompanyScore==points+1,"second block did not restore income at the front");
                Picture("TownReinforced");
            }

            IEnumerator OrderCompany()
            {
                phase="group orders at maximum span";
                yield return Press(Key.M);
                Input();
                field.Selection.Clear();
                var mix=new[]{Role.Line,Role.Guard,Role.Medic,Role.Tank,Role.IFV,Role.Mortar};
                for (int i=0;i<24;i++)
                {
                    var role=mix[i%mix.Length];
                    var muster=game.Company.Yard+new Vector2(i%6-2.5f,i/6-1.5f)*13;
                    var added=game.StageCheck(1,role,muster);
                    field.Selection.Add(game.Groups[added.Id]);
                }
                game.Tick();
                yield return FrameFor(game.Map.Size.Center,rig.Widest,1);
                var page=new Vector2(lens.pixelWidth,lens.pixelHeight);
                yield return FindGround(Vector2.Scale(new Vector2(.42f,.44f),page),Vector2.Scale(new Vector2(.024f,.025f),page),8,40,
                    () => !field.HoveredOrderTarget && !field.ShowTrench,"no open ground for the wide group order");
                var press=ground;
                yield return Aim(press,right:true);
                Frame(Panel.Field);
                Check(field.Aiming && field.MovePreview.Count==24 && hud.MoveSignCount==24 &&
                    field.View.ArrivalCount==0,"missing wide signs or a close vehicle ghost at maximum span");
                Picture("ArrivalCompany");
                yield return Tap(Key.Escape,at:Panel.Field);
                Check(!field.Aiming && hud.MoveSignCount==0,"cancel left wide signs");
            }

            IEnumerator WarnOfEmptyGun()
            {
                phase="mixed selection with one empty gun";
                var dry=field.Selection[9];
                var tank=game.Teams(1)[dry.Id];
                tank.Leader.Ammo=tank.Leader.BlastAmmo=0;
                game.Headquarters.Receive(new RollCall(tank,game.Ticks+1),game.Ticks+1);
                game.Tick();
                yield return null;
                Frame(Panel.Field);
                Check(hud.WarnsOfEmptyGun(dry),"mixed selection lost the empty gun warning");
            }

            IEnumerator CountHits()
            {
                phase="successive damage reports";
                struck=field.Selection[3];
                var armor=game.Teams(1)[struck.Id];
                field.Selection.Clear();
                rig.Frame(struck.Position,9);
                void HitHull(int damage)
                {
                    armor.Leader.Position+=Vector2.right*.2f;
                    armor.Leader.Wound(false,game.Ticks,damage);
                    armor.Leader.Crew.Treat(); // Isolate hull reports from random crew loss.
                    game.Tick();
                    game.Headquarters.Receive(new RollCall(armor,game.Ticks),game.Ticks);
                }
                for (int i=0;i<3;i++) HitHull(1);
                yield return null;
                Frame(Panel.Field);
                Check(hud.SingleDamageAlert(struck,"Hull hit ×3"),"repeated hits did not follow the last fix");
                int strength=struck.Durability;
                HitHull(struck.Hull-strength/3);
                yield return null;
                Frame(Panel.Field);
                Check(hud.SingleDamageAlert(struck,"On fire"),"low hull did not replace the hit count");
                HitHull(strength);
                yield return null;
                Frame(Panel.Field);
                Check(hud.SingleDamageAlert(struck,"Destroyed"),"wreck kept an earlier hit alert");
            }

            IEnumerator VisitHull()
            {
                phase="visit an abandoned hull after its crew has left the roster";
                var abandoned=game.Teams(1)[struck.Id+1];
                var former=game.Groups[abandoned.Id];
                game.AbandonVehicle(abandoned.Leader);
                game.Headquarters.Receive(new RollCall(abandoned,game.Ticks),game.Ticks);
                var call=game.Headquarters.Log.Find(d=>d.Kind==DeskUpdate.Abandoned && d.Unit==former.Id);
                Check(call.Position==abandoned.Position && former.LostAt>=0,"missing fix for the abandoned hull");
                while (!former.Archived(game.Ticks) && game.Winner==0) game.Tick();
                rig.Frame(game.Towns[2].Center,60);
                yield return Tap(Key.L,at:Panel.Field);
                Check(former.Archived(game.Ticks) && hud.Dispatches,"lost crew still on roster");
                yield return Tap(click:Action.ReportFilter,id:1,at:Panel.Field);
                // The fighting has gone on since, and its reports push this one down the list.
                for (int i=1;!hud.HasPanelControl(Action.VisitReport,call.Serial) && hud.HasPanelControl(Action.ReportScroll,i);i++)
                {
                    yield return Tap(click:Action.ReportScroll,id:i);
                }
                yield return Press(click:Action.VisitReport,id:call.Serial);
                Input();
                yield return Glide();
                Frame(Panel.Field);
                var wreck=lens.WorldToScreenPoint(abandoned.Position.World(game.Map.Elevation(abandoned.Position)));
                Check(field.Marker==call.Position && hud.Exposed(wreck),"archived crew report missed the hull");
            }
        }
    }
}
#endif
