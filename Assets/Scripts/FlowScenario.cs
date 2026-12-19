#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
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
    // Standalone macOS player: -batchmode -check-flow. No synthetic Act calls:
    // exercise the actual canvas, input events and the next Update after each action.
    public sealed class FlowScenario : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (!Application.isBatchMode || !(SavedOptions.Flag("-check-flow") || SavedOptions.Flag("-check-towns"))) return;
            var root=new GameObject("Flow scenario");
            DontDestroyOnLoad(root);
            root.AddComponent<FlowScenario>();
        }

        static UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset Pipeline =>
            (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        FieldGame field;
        FieldHud hud;
        Keyboard keyboard;
        Mouse mouse;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Dictionary<string,double> peaks=new();
        double last, menuMs, battleMs;
        string phase="launch";

        void OnEnable() => Application.logMessageReceived+=Fail;
        void OnDisable() => Application.logMessageReceived-=Fail;
        static void Fail(string text,string trace,LogType type)
        {
            if (type==LogType.Exception || type==LogType.Error || type==LogType.Assert) Application.Quit(1);
        }

        void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException($"Flow {phase}, frame {Time.frameCount}: {message}");
        }

        void Frame(Panel expected)
        {
            var lens=Camera.main;
            PlayerCheck.Capture(lens,lens.targetTexture);
            double now=clock.Elapsed.TotalMilliseconds;
            peaks.TryGetValue(phase,out double worst);
            peaks[phase]=Math.Max(worst,now-last);
            last=now;
            Check(field.Menu==expected,$"expected {expected}, got {field.Menu}");
            if (expected==Panel.Report) Check(field.Root==Panel.Report,"results still cover a running battle");
            if (expected!=Panel.Field) Check(!field.Live,"field controls active under menu");
            Check(!field.Dragging && field.Rig?.Grabbing!=true && !field.Boxing,"gesture still active");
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
                state.position=hud.ControlCenter(click,id);
                Check(hud.Hit(state.position,out _)==(click,id),"covered control "+click);
                state=state.WithButton(right ? UnityEngine.InputSystem.LowLevel.MouseButton.Right :
                    UnityEngine.InputSystem.LowLevel.MouseButton.Left);
            }
            InputSystem.QueueStateEvent(mouse,state);
        }

        IEnumerator Start()
        {
            Application.runInBackground=true;
            Time.captureFramerate=60; // fixed movement step; all measurements use wall time
            field=FindAnyObjectByType<FieldGame>();
            hud=FindAnyObjectByType<FieldHud>();
            keyboard=Keyboard.current??InputSystem.AddDevice<Keyboard>();
            mouse=Mouse.current??InputSystem.AddDevice<Mouse>();
            keyboard.MakeCurrent();
            mouse.MakeCurrent();
            var lens=Camera.main;
            PlayerCheck.SetupCapture(lens,hud,PlayerCheck.CaptureBuffer(1440,900));
            var args=Environment.GetCommandLineArgs();
            int stamp=Array.IndexOf(args,"-flow-start-ms"), read=Array.IndexOf(args,"-flow-read")>=0?1:0;
            yield return null;
            while (field.Menu==Panel.Loading) { Frame(Panel.Loading); yield return null; }
            Frame(Panel.Main);
            menuMs=stamp<0?Time.realtimeSinceStartupAsDouble*1000:
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-long.Parse(args[stamp+1]);
            Check(field.Game.Ticks==0,"title advanced time");
            if (SavedOptions.Flag("-check-towns"))
            {
                yield return TownBattle();
                PlayerCheck.Passed("Headless check passed: TOWNS default, navigation, orders, contest, scoring, victory and rematch");
                Application.Quit();
                yield break;
            }
            Check(field.Prefs.FogOfWar.Enabled==(read==0) && field.View.RevealEnemies==(read==1),
                "default or saved fog of war setting");
            Check(read==0 ? field.Prefs.ShareMatches : !field.Prefs.Diagnostics.Enabled,
                "fresh installation must share, saved opt-out must survive relaunch");
            if (read==1)
                Check(field.Prefs.Distance.Value==90 && Pipeline.shadowDistance==90 &&
                    field.Setup.Mode==BattleMode.Holdout && field.Setup.Rival==Difficulty.Regular &&
                    field.Setup.AlderFaction==Faction.FreeTowns,
                    "settings not restored across processes");

            phase="settings";
            Check(hud.FocusedMenuAction==Action.Deploy,"title did not start on Play");
            while (hud.FocusedMenuAction!=Action.Options)
            {
                int before=hud.MenuFocus;
                Input(Key.DownArrow);
                yield return null;
                Frame(Panel.Main);
                Check(hud.MenuFocus==before+1,"settings missing from title keyboard navigation");
                Input();
                yield return null;
                Frame(Panel.Main);
            }
            Input(Key.Enter);
            yield return null;
            Frame(Panel.Options);
            Input();
            yield return null;
            Frame(Panel.Options);
            var prefs=field.Prefs;
            int graphics=Array.FindIndex(prefs.Pages,p=>p.rows==prefs.Graphics);
            Input(Key.DownArrow);
            yield return null;
            Frame(Panel.Options);
            Check(prefs.Page==graphics,"settings keyboard navigation missed Graphics");
            Input();
            yield return null;
            Frame(Panel.Options);
            int shadow=read==0?90:120;
            Input(click:Action.SetPreference,id:Array.IndexOf(prefs.Graphics,prefs.Distance)*10+read);
            yield return null;
            Frame(Panel.Options);
            Check(Pipeline.shadowDistance==shadow && SavedOptions.Read("ShadowRange",-1)==shadow,"live shadow change");
            Input();
            yield return null;
            Frame(Panel.Options);
            int gameplay=Array.FindIndex(prefs.Pages,p=>Array.IndexOf(p.rows,prefs.FogOfWar)>=0);
            Input(click:Action.SettingsPage,id:gameplay);
            yield return null;
            Frame(Panel.Options);
            Input();
            yield return null;
            Frame(Panel.Options);
            int privacy=Array.IndexOf(prefs.Rows,prefs.Diagnostics)*10;
            Input(click:Action.SetPreference,id:privacy+1);
            yield return null;
            Frame(Panel.Options);
            Check(prefs.Diagnostics.Enabled && field.Recording && !prefs.ShareMatches,"local recording should not share");
            Input();
            yield return null;
            Frame(Panel.Options);
            Input(click:Action.SetPreference,id:privacy);
            yield return null;
            Frame(Panel.Options);
            Input();
            yield return null;
            Frame(Panel.Options);
            if (read==0)
            {
                Input(click:Action.Defaults);
                yield return null;
                Frame(Panel.Options);
                Input();
                yield return null;
                Frame(Panel.Options);
            }
            Check(!prefs.Diagnostics.Enabled && !field.Recording && !prefs.ShareMatches,"gameplay reset changed diagnostics");
            Input(click:Action.SetPreference,id:Array.IndexOf(prefs.Rows,prefs.FogOfWar)*10+read);
            yield return null;
            Frame(Panel.Options);
            Check(prefs.FogOfWar.Enabled==(read==1) && field.View.RevealEnemies==(read==0),"live fog of war change");
            if (read==0) PlayerCheck.Save(lens,lens.targetTexture,"FogSettings");
            Input(Key.Escape);
            yield return null;
            Frame(Panel.Main);
            phase="setup";
            Input(Key.DownArrow);
            yield return null;
            Frame(Panel.Main);
            Check(hud.FocusedMenuAction==Action.Setup,"Change battle is not directly after Play");
            Input();
            yield return null;
            // Simultaneous input must not route the old title hit to the new panel.
            Input(Key.Enter,Action.Options);
            yield return null;
            Frame(Panel.Setup);
            Input();
            yield return null;
            Frame(Panel.Setup);
            Check(field.SelectedLayout.Id==District.RedSalt && !hud.HasPanelControl(Action.District,0),
                "setup offered a different battlefield");
            var chosen=read==0 ? Faction.FreeTowns : Faction.Union;
            Input(click:Action.ChooseFaction,id:(int)chosen);
            yield return null;
            Frame(Panel.Setup);
            Input();
            yield return null;
            Frame(Panel.Setup);
            var difficulty=read==0?Difficulty.Regular:Difficulty.Easy;
            Input(click:Action.Rival,id:(int)difficulty);
            yield return null;
            Frame(Panel.Setup);
            Check(field.Setup.Rival==difficulty,"rival selection ignored");
            Input();
            yield return null;
            Frame(Panel.Setup);
            var mode=read==0?BattleMode.Holdout:BattleMode.Conquest;
            Input(click:Action.ChangeMode,id:(int)mode);
            yield return null;
            Frame(Panel.Setup);
            Check(field.Setup.Mode==mode && field.Game.Ticks==0,"setup not applied or time advanced");

            phase="deploy";
            double start=clock.Elapsed.TotalMilliseconds;
            Input(Key.Enter);
            yield return null;
            while (field.Menu==Panel.Loading) { Frame(Panel.Loading); yield return null; }
            Frame(Panel.Field);
            Check(field.Game.Rules.Mode==mode && field.Game.Rules.Rival==difficulty && field.Game.Own.Faction==chosen && !field.Paused,"wrong match");
            for (int battle=0;battle<3;battle++)
            {
                Check(field.Game.Rules.FreeTowns==(read==0),"faction lost on deploy or restart");
                Check(field.Game.Map.Layout.Id==District.RedSalt,"wrong district on deploy or restart");
                field.Game.CheckOpeningRoster();
                var focus=field.Rig.Focus;
                Input(Key.D);
                yield return null;
                Frame(Panel.Field);
                Check(field.Live && field.Rig.Focus!=focus && field.Rig.Steered,"first camera input ignored");
                if (battle==0) battleMs=last-start;
                Input(Key.Space,battle==0 ? Action.Pause : Action.Ground);
                yield return null;
                Frame(Panel.Field);
                Check(field.Paused,"pause ignored or toggled twice");
                if (battle==2) break;
                if (battle==0)
                {
                    Input(Key.M,modifier:Key.LeftMeta);
                    yield return null;
                    Input(Key.Space,modifier:Key.RightCtrl);
                    yield return null;
                    Input(Key.Digit1,modifier:Key.RightMeta);
                    yield return null;
                    Check(field.Paused && !hud.ExpandedMap && field.First==null,"system chord ran a field shortcut");
                }
                Input();
                yield return null;
                Frame(Panel.Field);
                if (battle==0) yield return DistrictOrders();
                Input(Key.Space);
                yield return null;
                Frame(Panel.Field);
                Check(!field.Paused,"resume ignored");
                if (battle==0)
                {
                    phase="local menu";
                    var game=field.Game;
                    var crew=game.StageCheck(1,Role.Mortar,game.Company.Yard);
                    Input(click:Action.ToggleRoster);
                    yield return null;
                    Input();
                    yield return null;
                    Frame(Panel.Field);
                    Input(click:Action.Group,id:crew.Id);
                    yield return null;
                    Input();
                    yield return null;
                    Frame(Panel.Field);
                    Input(click:Action.AimMission);
                    yield return null;
                    Input();
                    yield return null;
                    Frame(Panel.Field);
                    Input(click:Action.Menu);
                    yield return null;
                    Frame(Panel.Pause);
                    Check(field.Mode==Tool.AimMission,"opening the menu cancelled the tool");
                    game.Groups[crew.Id].Safe=true;
                    Input();
                    yield return null;
                    Frame(Panel.Pause);
                    Check(field.Mode==Tool.Select && field.First==null,"stale field tool under the menu");
                    Input(click:Action.Options);
                    yield return null;
                    Frame(Panel.Options);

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
                    Input();
                    yield return null;
                    Frame(Panel.Report);
                    Check(game.Winner==1,"missing victory");
                    Input(Key.Escape);
                    yield return null;
                    Frame(Panel.Report);
                    Input(click:Action.Confirm,right:true);
                    yield return null;
                    Frame(Panel.Report);
                    Input();
                    yield return null;
                    Input(click:Action.Setup);
                    yield return null;
                    Frame(Panel.Setup);
                    Input(Key.Escape);
                    yield return null;
                    Frame(Panel.Report);
                    phase="restart";
                    Input(Key.NumpadEnter);
                    yield return null;
                    while (field.Menu==Panel.Loading) { Frame(Panel.Loading); yield return null; }
                    Frame(Panel.Field);
                    Check(field.Game!=game && field.Game.Winner==0,"rematch not fresh");
                }
                else
                {
                    phase="return";
                    Input(click:Action.Menu);
                    yield return null;
                    Frame(Panel.Pause);
                    Input();
                    yield return null;
                    Frame(Panel.Pause);
                    Input(click:Action.Leave);
                    yield return null;
                    Frame(Panel.Leave);
                    Input();
                    yield return null;
                    Frame(Panel.Leave);
                    Input(click:Action.Main);
                    yield return null;
                    while (field.Menu==Panel.Loading) { Frame(Panel.Loading); yield return null; }
                    Frame(Panel.Main);
                    Check(field.Game.Ticks==0,"stale match on return");
                    phase="second";
                    Check(hud.FocusedMenuAction==Action.Deploy,"Play not focused after leaving a match");
                    Input(Key.Enter);
                    yield return null;
                    while (field.Menu==Panel.Loading) { Frame(Panel.Loading); yield return null; }
                    Frame(Panel.Field);
                }
            }
            string result=FormattableString.Invariant($"menu={menuMs:F2} battle={battleMs:F2}");
            foreach (var pair in peaks) result+=FormattableString.Invariant($" {pair.Key}={pair.Value:F2}");
            PlayerCheck.Passed("Headless check passed: FLOW passed "+result);
            Application.Quit();
        }

        IEnumerator FieldClick(Action action,int id=0)
        {
            Input(click:action,id:id);
            yield return null;
            Input();
            yield return null;
            Frame(Panel.Field);
        }

        IEnumerator DistrictOrders()
        {
            phase="district";
            var game=field.Game;
            int paused=game.Ticks;
            bool free=game.Rules.FreeTowns;
            var steady=PlayerCheck.SteadyField(field);
            void CheckOrders(bool present,string panel)
            {
                Check(present,"wrong faction choices in "+panel);
                foreach (var unit in Profile.Orders)
                    if (!game.Own.Offers(unit) && hud.HasPanelControl(Action.Buy,unit.OrderId))
                        Check(false,$"{panel} offered unavailable {unit.Name}");
            }
            yield return FieldClick(Action.Tab,FieldHud.SupportTab);
            steady("Support");
            CheckOrders(hud.HasPanelControl(Action.Buy,(int)Role.Hauler) &&
                hud.HasPanelControl(Action.Buy,(int)Role.Ambulance) &&
                hud.HasPanelControl(Action.Buy,Profile.FieldBus.OrderId)==free &&
                hud.HasPanelControl(Action.AirView,0),"Support");
            var truck=hud.ControlCenter(Action.Buy,(int)Role.Hauler);
            int queued=game.Company.Queue.Count;
            yield return PlayerCheck.RefocusRight(field,mouse,truck);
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
            Input(Key.T);
            yield return null;
            Input();
            yield return null;
            Check(field.First==null && field.Mode==Tool.Build && field.Shape==TrenchShape.Drawn &&
                !hud.Keys && !hud.HasPanelControl(Action.Blueprint,(int)Works.Trench) &&
                hud.HasPanelControl(Action.TrenchShape,(int)TrenchShape.Drawn) &&
                hud.HasPanelControl(Action.TrenchShape,(int)TrenchShape.Straight) &&
                hud.HasPanelControl(Action.TrenchShape,(int)TrenchShape.Zigzag),"trench tools need a selection or cover the field");
            Input(Key.V);
            yield return null;
            var start=field.WorldMouse;
            Input();
            yield return null;
            Check(field.Linking,"pinning a trench start failed");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.V));
            InputSystem.QueueStateEvent(mouse,new MouseState{position=new Vector2(542,398)});
            yield return null;
            var corner=field.WorldMouse;
            Input();
            yield return null;
            var draft=field.Drawn();
            Check(draft.Count==3 && draft[0]==start && draft[1]==corner,"As drawn lost a pinned bend");
            Input(Key.Backspace);
            yield return null;
            Input();
            yield return null;
            Check(field.Linking && field.Drawn().Count==2,"Backspace discarded the whole draft");
            yield return FieldClick(Action.UndoPoint);
            Check(!field.Linking,"undo did not release the trench start");
            yield return FieldClick(Action.RepeatBuild);
            Check(field.RepeatBuild,"repeat ignored");
            Input(Key.Escape);
            yield return null;
            Input(Key.Z);
            yield return null;
            Input(Key.Digit3);
            yield return null;
            Input();
            yield return null;
            Check(field.Mode==Tool.Build && field.Construction==Works.Bunkhouse && !field.RepeatBuild,
                "bunkhouse shortcut or repeat reset failed");
            yield return FieldClick(Action.FitNearby);
            Check(field.FitNearby,"nearby placement unavailable");
            yield return FieldClick(Action.Back);
            Check(field.Mode==Tool.Select && !field.FitNearby && game.WorksInProgress.Count==jobs,
                "preview controls issued work or stayed armed");
            Check(hud.OpenPanel==Action.Ground && field.Paused && game.Ticks==paused,
                "district orders left a drawer open or advanced paused time");
        }

        IEnumerator VisitAlerts(Town town)
        {
            phase="radio navigation";
            var game=field.Game;
            var desk=game.Headquarters;
            var unit=field.First;
            int order=unit.Issued;
            var rig=field.Rig;
            Input(Key.Space);
            yield return null;
            Check(field.Paused,"clock running");
            int tick=game.Ticks;
            Check(hud.HasPanelControl(Action.SupplyGroup,unit.Id),"no supply shortcut on the selected squad");
            yield return FieldClick(Action.Person);
            Check(field.SelectedPerson==0 && field.First==unit && !field.Following && unit.Issued==order,
                "first portrait failed to inspect safely");
            rig.Frame(game.Towns[2].Center,78);
            var origin=rig.Focus;
            Input(Key.L);
            yield return null;
            Input();
            yield return null;
            Frame(Panel.Field);
            var contest=desk.Log.Find(d=>d.Urgent && d.Position==town.Center);
            Check(contest.Serial>0 && hud.Dispatches,"missing contested town report");
            PlayerCheck.Save(rig.Lens,rig.Lens.targetTexture,"RadioLocations");

            // A fresh arrival between hit testing and input must not redirect the click.
            Input(click:Action.VisitReport,id:contest.Serial);
            var other=game.Towns[1];
            desk.LogAt(tick,other.Name+" contested",true,other.Center);
            yield return null;
            Input();
            // Take the supply-map baseline only once the trip from Salt Market has ended.
            for (int i=0;i<90 && rig.Gliding;i++) yield return null;
            Frame(Panel.Field);
            Check(!rig.Gliding && !hud.Dispatches && field.CanReturn && Vector2.Distance(rig.Focus,town.Center)<1,
                "radio row moved to the wrong location");
            PlayerCheck.Save(rig.Lens,rig.Lens.targetTexture,"RadioVisit");
            var steady=PlayerCheck.SteadyField(field);
            yield return FieldClick(Action.Chart);
            yield return FieldClick(Action.MapLayer,(int)MapLayer.Supply);
            var empty=hud.ControlCenter(Action.Map);
            while (hud.OverChart(empty) && hud.Hit(empty,out _).action!=Action.Map) empty.x+=16;
            Check(hud.SupplyOpen && hud.Hit(empty,out _).action==Action.Map,"no empty Supply ground");
            var ground=hud.ToMap(empty);
            InputSystem.QueueStateEvent(mouse,new MouseState{position=empty}.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right));
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState{position=empty});
            yield return null;
            Input(Key.C);
            yield return null;
            Input();
            yield return null;
            Check(hud.SupplyOpen && !field.Aiming && unit.Issued==order && field.SelectedPerson==0,
                "Supply right-click or regroup ordered the hidden selection");
            yield return PlayerCheck.Drag(mouse,empty,empty+Vector2.right*3);
            Check((hud.ToMap(empty)-ground).sqrMagnitude<.0001f && field.CanReturn && field.SelectedPerson==0,
                "a short Supply click changed the survey, alert or inspection");
            yield return PlayerCheck.Drag(mouse,empty,empty-Vector2.right*40);
            yield return FieldClick(Action.Chart);
            Check(field.CanReturn && field.SelectedPerson==0,"Supply pan cleared the alert or inspection");
            steady("Return from Supply to a radio report");
            desk.LogAt(tick,"Radio test",true);
            Input(Key.N);
            yield return null;
            Check(field.Marker==other.Center,"N did not skip unlocated traffic");
            Input();
            yield return null;
            Input(Key.N);
            yield return null;
            Check(field.Marker!=other.Center,"N did not cycle alerts");
            Input();
            yield return null;
            Input(Key.N,modifier:Key.LeftShift);
            yield return null;
            Input();
            for (int i=0;i<90 && rig.Gliding;i++) yield return null;
            Check(!rig.Gliding && !field.CanReturn && Vector2.Distance(rig.Focus,origin)<1 && Mathf.Abs(rig.Span-78)<.1f,
                "return lost the original view");
            Check(game.Ticks==tick && field.Paused && field.First==unit && unit.Issued==order,
                "checking an alert changed time, selection or orders");
            Input(Key.Space);
            yield return null;
            Input();
            yield return null;
        }

        void CheckTownView(Town town)
        {
            var lens=field.Rig.Lens;
            for (int i=0;i<Town.BlockCount;i++)
            {
                var at=town.BlockCenter(i);
                Check(hud.FieldViewport.Contains(lens.WorldToViewportPoint(at.World(field.Game.Map.Elevation(at)))),
                    town.BlockName(i)+" was outside the town view");
            }
        }

        // The opening orders have scored for both sides. Keep this same public
        // picture for all three sizes, before the contest fixture changes it.
        IEnumerator TownTerritory(RenderTexture desktop,RenderTexture compact,RenderTexture small)
        {
            phase="town territory";
            var game=field.Game;
            var rig=field.Rig;
            var lens=rig.Lens;
            var unit=field.First;
            var focus=rig.Focus;
            float span=rig.Span,bearing=rig.Bearing;
            bool details=hud.UnitDetails;
            int tab=hud.Tab;

            IEnumerator Tap(Key key=Key.None,Action click=Action.Ground,int id=0)
            {
                Input(key,click,id);
                yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                InputSystem.QueueStateEvent(mouse,new MouseState{position=new Vector2(8,8)});
                yield return null;
            }

            Check(field.Paused && field.Selection.Count==1 && hud.OpenPanel==Action.ToggleScore,"missing paused flag order");
            var state=game.StateHash();
            yield return Tap(Key.Escape);
            if (details) yield return Tap(Key.Escape);
            yield return Tap(Key.Escape);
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
            IEnumerator FieldView(RenderTexture target,string name,Action panel)
            {
                for (int i=0;i<4;i++) yield return null;
                Check(hud.OpenPanel==panel && hud.Pinned==MapLayer.Field && hud.TerritoryOpacity>0 &&
                    hud.GroundOpacity==hud.TerritoryOpacity && !field.View.RevealEnemies,
                    "wide terrain and map control disagree in "+name);
                bool friendly=false,hidden=false;
                for (int i=0;i<game.Towns.Count;i++)
                {
                    var flag=game.Towns[i];
                    var hit=hud.Hit(hud.ControlCenter(Action.TownLabel,i),out bool label);
                    Check(label && hit==(Action.TownLabel,i),"covered field flag "+flag.Name+" in "+name);
                    for (int b=0;b<Town.BlockCount;b++)
                    {
                        var block=flag.Block(b);
                        var shown=field.View.Observe(flag).Block(b);
                        var zone=hud.ZoneAt(flag.BlockCenter(b));
                        friendly|=shown?.Scoring==game.Viewer && zone==1;
                        if (block.Scoring!=-game.Viewer || shown!=null) continue;
                        Check(zone==0,"unseen street painted in "+name+" / "+flag.BlockName(b));
                        hidden=true;
                    }
                }
                Check(friendly && hidden,"missing observed or hidden street in "+name);
                PlayerCheck.Save(lens,target,name);
            }

            foreach (var (target,suffix) in new[]{(compact,"Compact"),(small,"Small"),(desktop,"")})
            {
                PlayerCheck.CaptureTarget(lens,target);
                // Frame the five flags once, with room for Recruit on the right.
                float width=Mathf.Max(3.6f*across,2.9f*depth*target.width/target.height);
                rig.Frame(center+rig.Right*(width*.15f),width*target.height/target.width);
                yield return FieldView(target,"TownTerritory"+suffix,Action.Ground);
                var steady=PlayerCheck.SteadyField(field);
                yield return Tap(click:Action.Recruit);
                yield return FieldView(target,"TownRecruit"+suffix,Action.Recruit);
                steady("Recruit "+suffix);
                var recruit=hud.ControlCenter(Action.Buy,(int)Role.Line);
                Check(hud.Hit(recruit,out _)==(Action.Buy,(int)Role.Line),"covered recruit order "+suffix);
                if (target==desktop && hud.Tab!=tab) yield return Tap(click:Action.Tab,id:tab);
                yield return Tap(click:Action.MapLayer,id:(int)MapLayer.Control);
                Check(hud.ExpandedMap && hud.TerritoryOpacity==0 && hud.HasPanelControl(Action.PinLayer,(int)MapLayer.Control),
                    "Control map unavailable "+suffix);
                PlayerCheck.Save(lens,target,"TownControlMap"+suffix);
                if (target!=desktop) yield return Tap(Key.Escape);
                else
                {
                    // Same paused tick. Reveal the rival's block, then lose it before the next survey.
                    field.View.RevealEnemies=true;
                    yield return null;
                    yield return null;
                    Town rival=null;
                    int slot=-1;
                    foreach (var flag in game.Towns)
                        for (int b=0;b<Town.BlockCount;b++)
                            if (field.View.Observe(flag).Block(b)?.Scoring==-game.Viewer) { rival=flag; slot=b; }
                    Check(rival!=null && hud.ZoneAt(rival.BlockCenter(slot))==2,"missing street with fog disabled");
                    PlayerCheck.Save(lens,target,"TownRevealed");
                    field.View.RevealEnemies=false;
                    yield return null;
                    yield return null;
                    Check(field.View.Observe(rival).Block(slot)==null && hud.ZoneAt(rival.BlockCenter(slot))==0,
                        "rival street persisted after losing observation");
                    PlayerCheck.Save(lens,target,"TownFogRestored");
                    var market=hud.ControlCenter(Action.Map);
                    yield return PlayerCheck.ZoomStreet(field,mouse,market);
                    Check(hud.ZoomedDistrict && Vector2.Distance(hud.ToMap(market),center)<1,"Control drifted off Salt Market");
                    PlayerCheck.Save(lens,target,"TownStreet");
                    yield return Tap(click:Action.Overview);
                    Check(hud.ExpandedMap && !hud.ZoomedDistrict,"Control lost the full district");
                }
            }

            yield return Tap(click:Action.PinLayer,id:(int)MapLayer.Control);
            // Resolve the field labels after the press folds the chart.
            Canvas.ForceUpdateCanvases();
            var town=game.Towns[0];
            string ViewState() => $"{town.Name} at {town.Center}, focus {rig.Focus}, span {rig.Span:F2}, "+
                $"gliding {rig.Gliding}, HUD inset {hud.Inset:F3}, panel {hud.OpenPanel}, "+
                $"pin {hud.Pinned}, opacity {hud.TerritoryOpacity:F2}";
            Check(!hud.ExpandedMap && hud.Pinned==MapLayer.Control && hud.TerritoryOpacity>0 &&
                hud.Inset==0,"wide pin did not restore the full field: "+ViewState());
            yield return Tap(click:Action.TownLabel);
            Check(rig.Gliding,"flag click did not start navigation: "+ViewState());
            for (int i=0;i<90 && rig.Gliding;i++) yield return null;
            Check(!rig.Gliding && Vector2.Distance(rig.Focus,town.Center)<1 &&
                hud.Pinned==MapLayer.Control && hud.TerritoryOpacity>0,"flag click lost the pinned overlay: "+ViewState());
            CheckTownView(town);
            PlayerCheck.Save(lens,desktop,"TownBlocks");
            rig.Frame(town.Center,42);
            yield return null;
            Check(rig.Span<62 && hud.Pinned==MapLayer.Control && hud.TerritoryOpacity>0,
                "zooming to the street lost the pinned close overlay: "+ViewState());
            yield return Tap(click:Action.PinLayer);
            Check(hud.Pinned==MapLayer.Field && hud.TerritoryOpacity==0,"unpin left close territory visible: "+ViewState());
            Turn(1);
            rig.Frame(focus,62);
            yield return null;
            Check(hud.GroundOpacity==0 && hud.TerritoryOpacity==0,"control obscured the unit view");
            rig.Frame(focus,300);
            yield return null;
            Check(hud.GroundOpacity>0 && hud.GroundOpacity==hud.TerritoryOpacity,
                "terrain control did not return with the map at strategic zoom");
            rig.Frame(focus,span);
            yield return Tap(click:Action.ToggleRoster);
            yield return Tap(click:Action.Group,id:unit.Id);
            if (details) yield return Tap(click:Action.ToggleUnit);
            yield return Tap(click:Action.ToggleScore);
            Check(field.Paused && game.StateHash()==state && field.First==unit && hud.UnitDetails==details &&
                hud.OpenPanel==Action.ToggleScore && hud.Tab==tab && rig.Focus==focus && rig.Span==span &&
                Mathf.Abs(Mathf.DeltaAngle(bearing,rig.Bearing))<.01f,
                "territory inspection changed the battle or selection");
        }

        IEnumerator TownBattle()
        {
            phase="new battle";
            Input(click:Action.Setup);
            yield return null;
            Frame(Panel.Setup);
            Check(field.Setup.Towns && field.Setup.TownTarget==Town.Standard,"wrong Town Control defaults");
            Input();
            yield return null;
            Frame(Panel.Setup);
            Input(click:Action.TownGoal,id:Town.Short);
            yield return null;
            Frame(Panel.Setup);
            Check(field.Setup.TownTarget==Town.Short,"point goal ignored");
            Input(Key.Enter);
            yield return null;
            while (field.Menu==Panel.Loading) { Frame(Panel.Loading); yield return null; }
            Frame(Panel.Field);
            var game=field.Game;
            Check(game.Rules.Towns && game.Rules.TownTarget==Town.Short && game.Towns.Count==5 && !field.Paused,"wrong setup");
            var lens=field.Rig.Lens;
            PlayerCheck.Save(lens,lens.targetTexture,"TownOpening");

            phase="navigation";
            Input(click:Action.Pause);
            yield return null;
            Frame(Panel.Field);
            Check(field.Paused,"pause button ignored");
            Input();
            yield return null;
            int paused=game.Ticks;
            int shortcut=field.Prefs.Fast.Value;
            Check(field.MatchSpeed==1,"match did not start at 1x");
            Input(click:Action.Speed,id:FieldGame.HalfSpeed);
            yield return null;
            Input();
            yield return null;
            Check(field.Paused && field.MatchSpeed==.5f && game.Ticks==paused,"half speed changed paused time");
            PlayerCheck.Save(lens,lens.targetTexture,"HalfSpeedPaused");
            Input(click:Action.Pause);
            yield return null;
            Input();
            int slowStart=game.Ticks;
            for (int i=0;i<60;i++) yield return null;
            Check(!field.Paused && field.MatchSpeed==.5f && game.Ticks-slowStart==10,"half-speed simulation clock");
            Input(Key.Period);
            yield return null;
            Check(field.MatchSpeed==1,"half speed did not return to normal");
            Input(Key.Space);
            yield return null;
            paused=game.Ticks;
            foreach (float expected in new[]{.5f,.5f,1,2,3,4,4})
            {
                Input();
                yield return null;
                Input(expected<1 ? Key.LeftBracket : Key.RightBracket);
                yield return null;
                Check(field.Paused && game.Ticks==paused && field.MatchSpeed==expected,
                    "stepping the paused clock to "+expected);
            }
            Input();
            yield return null;
            foreach (int rate in new[]{2,4,1,3})
            {
                Input(click:Action.Speed,id:rate);
                yield return null;
                Frame(Panel.Field);
                Input();
                yield return null;
                Check(field.Paused && game.Ticks==paused && field.MatchSpeed==rate &&
                    field.Prefs.Fast.Value==shortcut,"paused speed selection "+rate);
            }
            PlayerCheck.Save(lens,lens.targetTexture,"SpeedPaused");
            var beforeVisit=game.StateHash();
            yield return FieldClick(Action.MapLayer,(int)MapLayer.Supply);
            Check(hud.SupplyOpen && field.Paused,"supplies did not open the supply map");
            Input(Key.M);
            yield return null;
            Input();
            yield return null;
            Frame(Panel.Field);
            Check(!hud.ExpandedMap,"supply map stayed open");
            yield return FieldClick(Action.Town,3);
            for (int i=0;i<24;i++) yield return null;
            Check(hud.OpenPanel!=Action.ToggleScore && Vector2.Distance(field.Rig.Focus,game.Towns[3].Center)<1 &&
                game.StateHash()==beforeVisit,"flag inspection failed to frame the town or changed the battle");
            Input(Key.M);
            yield return null;
            Frame(Panel.Field);
            Check(hud.ExpandedMap,"chart closed");
            PlayerCheck.Save(lens,lens.targetTexture,"TownChart");
            Input(click:Action.TownLabel,id:2);
            yield return null;
            Input();
            for (int i=0;i<24;i++) yield return null;
            Frame(Panel.Field);
            Check(!hud.ExpandedMap && Vector2.Distance(field.Rig.Focus,game.Towns[2].Center)<1,"chart label did not frame town");
            Input(click:Action.ToggleScore);
            yield return null;
            Input();
            yield return null;
            Input(click:Action.Town);
            yield return null;
            Input();
            for (int i=0;i<24;i++) yield return null;
            Frame(Panel.Field);
            var town=game.Towns[0];
            Check(Vector2.Distance(field.Rig.Focus,town.Center)<1 && field.Paused && game.Ticks==paused,"scoreboard focus or pause");
            CheckTownView(town);
            int infantryId=-1;
            foreach (var g in game.Groups) if (g.Role==Role.Line) infantryId=g.Id;
            Check(infantryId>=0,"no infantry");
            Input(click:Action.ToggleRoster);
            yield return null;
            Input();
            yield return null;
            Input(click:Action.Group,id:infantryId);
            yield return null;
            Frame(Panel.Field);
            phase="unit orders";
            var squad=game.Groups[infantryId];
            Input();
            yield return null;
            Input(Key.LeftShift,Action.Group,2);
            yield return null;
            Frame(Panel.Field);
            Check(field.Selection.Count==2 && !game.Groups[2].Stats.Human,"mixed selection missing");
            Input();
            yield return null;
            Check(!hud.UnitDetails && hud.HasPanelControl(Action.Posture,(int)Stance.Prone) &&
                hud.HasPanelControl(Action.Suppress,0) && hud.HasPanelControl(Action.DigIn,0),
                "common actions hidden behind details");
            int previous=squad.Issued;
            Input(Key.LeftShift,Action.Group,2);
            yield return null;
            Check(field.First==squad && field.Selection.Count==1 && squad.Issued==previous,"removing a unit issued an order");
            Input();
            yield return null;
            Input(Key.LeftShift,Action.Group,2);
            yield return null;
            Input();
            yield return null;
            Check(field.Selection.Count==2 && squad.Issued==previous,"restoring the mixed selection failed");
            Input(click:Action.Posture,id:(int)Stance.Prone);
            yield return null;
            Frame(Panel.Field);
            Check(game.Posture(squad)==Stance.Prone && game.Posture(game.Groups[2])==null,"mixed stance");
            for (int i=0;i<2;i++)
            {
                Input();
                yield return null;
                Input(click:Action.Suppress);
                yield return null;
                Frame(Panel.Field);
                Check(game.SuppressionOrdered(field.Selection)==(i==0) && game.Posture(squad)==Stance.Prone,
                    "suppressive fire toggle or stance changed");
            }
            Input();
            yield return null;
            Input(click:Action.DigIn);
            yield return null;
            Frame(Panel.Field);
            Check(field.DiggingIn,"dig card ignored");
            Input(Key.N);
            yield return null;
            Check(field.DiggingIn && !field.CanReturn,"alert interrupted the trench tool");
            Input(Key.Escape);
            yield return null;
            Frame(Panel.Field);
            Check(!field.DiggingIn && field.Selection.Count==2 && game.Posture(squad)==Stance.Prone,"Esc lost orders");
            Input();
            yield return null;
            Input(click:Action.ToggleRoster);
            yield return null;
            Input();
            yield return null;
            Input(click:Action.Group,id:infantryId);
            yield return null;
            Frame(Panel.Field);
            Input();
            yield return null;
            Input(click:Action.Posture,id:-1);
            yield return null;
            Frame(Panel.Field);
            Check(game.Posture(squad)==null,"Auto ignored");

            // Pick an uncovered roof near the objective through the native mouse path.
            float supplies=game.Supplies;
            Structure roof=null;
            foreach (var b in game.Structures)
            {
                var p=lens.WorldToScreenPoint(b.Center.World(game.Map.Natural(b.Center)+.3f));
                if (b.Collapsed || p.z<=0 || !lens.pixelRect.Contains(p) || hud.Hit(p,out _).action!=Action.Ground) continue;
                if (b.Service!=null || field.StructureUnder(p)!=b) continue;
                // Release the Auto button before starting a new click on the roof.
                InputSystem.QueueStateEvent(mouse,new MouseState{position=p});
                yield return null;
                if (field.Hovered!=null && field.Hovered.Garrison!=b.Id) continue;
                Check(!mouse.leftButton.isPressed && field.HoveredStructure==b,"roof missed on hover");
                roof=b;
                InputSystem.QueueStateEvent(mouse,new MouseState{position=p}.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState{position=p});
                break;
            }
            yield return null;
            Frame(Panel.Field);
            Check(roof!=null,$"no uncovered roof near {field.Rig.Focus}");
            Check(field.House==roof && hud.HasPanelControl(Action.Reinforce,0) && !squad.Pending,
                "left-click missed house options or issued an order");
            Check(hud.HasPanelControl(Action.Fortify,0)==(game.FortifyError(roof)==null),
                "Fortify ignored local control");
            Input();
            yield return null;
            var house=field.House;
            Input(click:Action.Speed,id:4);
            yield return null;
            Frame(Panel.Field);
            Check(field.House==house && field.Paused && game.Ticks==paused && field.MatchSpeed==4,
                "changing speed interrupted house orders");
            Input(Key.LeftBracket);
            yield return null;
            Check(field.MatchSpeed==3 && field.House==house,"slowing down interrupted house orders");
            Input();
            yield return null;
            Input(click:Action.Reinforce,right:true);
            yield return null;
            Frame(Panel.Field);
            Check(field.House==null && game.Supplies==supplies && !squad.Pending,"right-click confirmed house order");
            Input();
            yield return null;
            var partner=game.Groups[0];
            Input(Key.LeftShift,Action.Group,partner.Id);
            yield return null;
            Input();
            yield return null;
            Input(Key.LeftAlt,Action.Town,right:true);
            yield return null;
            Frame(Panel.Field);
            bool Outer(Group g)
            {
                int block=town.BlockAt(g.Destination);
                return block>=0 && town.OuterPost(block)==g.Destination;
            }
            Check(Outer(squad) && Outer(partner) && squad.Destination!=partner.Destination,"outer street order missed its blocks");
            PlayerCheck.Save(lens,lens.targetTexture,"TownOuterStreets");
            Input();
            yield return null;
            Input(click:Action.Town,right:true);
            yield return null;
            Frame(Panel.Field);
            Check(hud.OpenPanel!=Action.ToggleScore && squad.Pending && partner.Pending &&
                town.Contains(squad.Destination) && town.Contains(partner.Destination) &&
                town.BlockAt(squad.Destination)!=town.BlockAt(partner.Destination),"town order did not split the two squads");
            Input();
            yield return null;
            Input(Key.LeftShift,Action.Group,partner.Id);
            yield return null;
            Input();
            yield return null;
            Check(field.First==squad && field.Selection.Count==1,"lost the original squad after ordering both");
            Input(Key.Space);
            yield return null;
            Frame(Panel.Field);
            Check(!field.Paused && field.MatchSpeed==3,"resume at selected speed");
            Input();
            int resumedAt=game.Ticks;
            for (int i=0;i<12;i++) yield return null;
            Check(game.Ticks-resumedAt==12,"3x simulation clock");
            Input(Key.Period);
            yield return null;
            Check(field.MatchSpeed==1,"speed shortcut did not return to normal");
            Input();
            yield return null;
            Input(Key.Period);
            yield return null;
            Check(field.MatchSpeed==shortcut,"saved speed shortcut ignored");

            phase="control";
            // Fast-forward only the sim between frames. The first flag must be
            // reached on foot via the order above, not awarded by the fixture.
            // Capture after the first second, when elapsed time no longer equals the side ID.
            while (town.Claim<2 && game.Ticks<2400) game.Tick();
            Check(town.Claimant==game.Viewer && town.Claim>=2 && town.Income==0,"missing friendly capture phase");
            Input();
            yield return null;
            Frame(Panel.Field);
            PlayerCheck.Save(lens,lens.targetTexture,"TownClaimBar");
            yield return FieldClick(Action.ToggleScore);
            PlayerCheck.Save(lens,lens.targetTexture,"TownClaim");
            while (game.CompanyScore==0 && game.Ticks<2400) game.Tick();
            Check(town.Owner==1 && game.CompanyScore>0,"infantry never scored");
            Input();
            yield return null;
            Frame(Panel.Field);
            var wide=lens.targetTexture;
            PlayerCheck.Save(lens,wide,"TownPace");
            var narrow=PlayerCheck.CaptureBuffer(844,390);
            var small=PlayerCheck.CaptureBuffer(585,338);
            try
            {
                PlayerCheck.CaptureTarget(lens,narrow);
                for (int i=0;i<4;i++) yield return null;
                Frame(Panel.Field);
                for (int i=0;i<game.Towns.Count;i++)
                    Check(hud.Hit(hud.ControlCenter(Action.Town,i),out _)==(Action.Town,i),"compact flag covered "+i);
                PlayerCheck.Save(lens,narrow,"TownPaceCompact");
                // The two opening marches can finish a few seconds apart on Red Salt.
                while (game.RivalScore==0 && game.Ticks<2400) game.Tick();
                Check(game.RivalScore>0,"rival infantry never scored before the territory survey");
                Input(Key.Space);
                yield return null;
                yield return TownTerritory(wide,narrow,small);
                Input(Key.Space);
            }
            finally
            {
                PlayerCheck.CaptureTarget(lens,wide);
                narrow.Release();
                Destroy(narrow);
                small.Release();
                Destroy(small);
            }
            yield return null;
            Input();
            Check(!field.Paused && field.MatchSpeed==shortcut,"territory inspection changed the clock");
            phase="control";
            var contested=game.StageTownContest();
            Check(town.Contested && town.Scoring==0,"contest did not interrupt income");
            yield return null;
            Frame(Panel.Field);
            PlayerCheck.Save(lens,lens.targetTexture,"TownContest");
            IEnumerator OpenControl()
            {
                Input(Key.M);
                yield return null;
                Input();
                yield return null;
                yield return FieldClick(Action.MapLayer,(int)MapLayer.Control);
            }
            yield return OpenControl();
            Check(hud.ExpandedMap && hud.ContestedAt(contested),"control map missed contested town");
            PlayerCheck.Save(lens,lens.targetTexture,"TownControl");
            Input(click:Action.PinLayer,id:(int)MapLayer.Control);
            yield return null;
            Input();
            yield return null;
            Check(!hud.ExpandedMap && hud.FieldLayer==MapLayer.Control && hud.ContestedAt(contested),"field overlay missed contest");
            PlayerCheck.Save(lens,lens.targetTexture,"ControlField");
            Input();
            yield return null;
            Input(click:Action.PinLayer);
            yield return null;
            Check(hud.FieldLayer==MapLayer.Field,"control overlay stayed pinned");
            yield return VisitAlerts(town);
            phase="town victory";
            game.FinishTownCheck();
            yield return null;
            Frame(Panel.Report);
            Check(!hud.HasPanelControl(Action.NextAlert,0),"live controls on the results log");
            Check(game.Result==Ending.TownsWon && game.CompanyScore>=game.Rules.TownTarget,"missing point victory");
            phase="town rematch";
            Input(Key.Enter);
            yield return null;
            while (field.Menu==Panel.Loading) { Frame(Panel.Loading); yield return null; }
            Frame(Panel.Field);
            Check(field.Game!=game && field.Game.Rules.Towns && field.Game.Rules.TownTarget==Town.Short && field.Game.Winner==0 &&
                field.Game.CompanyScore==0 && field.Game.RivalScore==0,"stale score or mode");
            Check(field.MatchSpeed==1,"rematch retained fast forward");
            foreach (var flag in field.Game.Towns)
                Check(flag.Owner==0 && !flag.Contested && flag.Claim==0,"stale "+flag.Name);

            phase="ground facing";
            game=field.Game;
            Input();
            yield return null;
            if (!field.Paused) { Input(Key.Space); yield return null; }
            Input(Key.N);
            yield return null;
            Check(!field.CanReturn && field.Message.Contains("No alerts"),"rematch retained radio locations");
            Input();
            yield return null;
            Input(click:Action.ToggleRoster);
            yield return null;
            Input();
            yield return null;
            Input(click:Action.Group,id:infantryId);
            yield return null;
            Input();
            yield return null;
            Input(Key.LeftShift,Action.Group,2);
            yield return null;
            Input();
            for (int i=0;i<36;i++) yield return null;
            Check(field.Selection.Count==2 && field.Paused,"missing paused pair");
            void Point(Vector2 p,bool down=false)
            {
                var state=new MouseState{position=p};
                InputSystem.QueueStateEvent(mouse,down ? state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right) : state);
            }
            Vector2 press=default,drag=default;
            bool found=false;
            for (int i=0;i<80 && !found;i++)
            {
                press=new Vector2(350+i%10*65,240+i/10*54);
                drag=press+new Vector2(94,47);
                Point(press);
                yield return null;
                if (field.OverHud || field.Hovered!=null || field.HoveredWork!=null || field.HoveredStructure!=null) continue;
                var side=Vector2.Perpendicular((field.Rig.Intersect(drag)-field.WorldMouse).normalized)*3.75f;
                found=true;
                foreach (var member in field.Selection)
                    foreach (int sign in new[]{-1,0,1})
                        found &= game.Map.PassableGoal(field.WorldMouse+side*sign,member.Stats.Travel);
            }
            Check(found,"no ground for facing test");
            var first=field.Selection[0];
            var second=field.Selection[1];
            var anchor=field.WorldMouse;
            Point(press,true);
            yield return null;
            Point(drag,true);
            yield return null;
            Frame(Panel.Field);
            Check(field.Aiming && field.AimHeading.sqrMagnitude>.99f && !first.Pending && !second.Pending,"premature move");
            PlayerCheck.Save(lens,lens.targetTexture,"MoveFacing");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
            yield return null;
            Point(drag);
            yield return null;
            Check(!field.Aiming && field.Selection.Count==2 && !first.Pending && !second.Pending,"cancelled move committed");
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            Point(press,true);
            yield return null;
            Point(drag,true);
            yield return null;
            var wing=Vector2.Perpendicular(field.AimHeading)*3.75f;
            Point(drag);
            yield return null;
            Check(!field.Aiming && first.Pending && second.Pending && (first.Destination-anchor-wing).magnitude<.1f &&
                (second.Destination-anchor+wing).magnitude<.1f,"drag lost anchor or group orientation");
            Point(press,true);
            yield return null;
            Point(press);
            yield return null;
            Check((second.Destination-first.Destination-field.Rig.Right*6.5f).magnitude<.1f,"ordinary click retained facing");
            var carrier=game.StageCheck(1,Role.IFV,game.Company.Yard);
            game.Tick();
            var vehicle=game.Groups[carrier.Id];
            field.Selection.Clear();
            field.Selection.Add(vehicle);
            for (int n=1;n<=2;n++)
            {
                if (n==2) field.Selection.Insert(0,first);
                // Adding the vehicle changes world labels and the HUD. Pick
                // fresh open ground with clearance for both formation slots.
                found=false;
                for (int i=0;i<64 && !found;i++)
                {
                    press=new Vector2(500+i%8*44,330+i/8*37);
                    drag=press+new Vector2(94,47);
                    Point(press);
                    yield return null;
                    if (field.OverHud || field.Hovered!=null || field.HoveredWork!=null || field.HoveredStructure!=null) continue;
                    var direction=(field.Rig.Intersect(drag)-field.WorldMouse).normalized;
                    found=game.Map.PassableGoal(field.MoveSlot(n-1,field.WorldMouse,direction),vehicle.Stats.Travel);
                }
                Check(found,"no vehicle slot");
                Point(press,true);
                yield return null;
                Point(drag,true);
                yield return null;
                Frame(Panel.Field);
                Check(field.Aiming && field.View.ArrivalCount==1,$"missing vehicle preview n={n} selection={field.Selection.Count} aiming={field.Aiming} heading={field.AimHeading}");
                var body=field.View.ArrivalBody(0);
                var expected=field.Game.MoveGoal(field.MoveSlot(n-1,field.AimPoint,field.AimHeading));
                Check((body.position.Ground()-expected).magnitude<.01f &&
                    Vector2.Dot(-body.forward.Ground(),field.AimHeading)>.95f,"preview slot or orientation");
                PlayerCheck.Save(lens,lens.targetTexture,n==1?"ArrivalVehicle":"ArrivalMixed");
                if (n==1)
                {
                    Point(press,true);
                    yield return null;
                    Check(field.View.ArrivalCount==0,"preview remained below drag threshold");
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                }
                Point(drag);
                yield return null;
                Check(!field.Aiming && !body.gameObject.activeSelf && field.View.ArrivalCount==0,"preview survived release");
                if (n==2)
                    Check((vehicle.Destination-expected).magnitude<.1f,"order did not match preview");
            }

            phase="vehicle flag order";
            var truck=game.Groups[2];
            int issued=truck.Issued;
            Input(Key.Digit3);
            yield return null;
            Check(field.Selection.Count==1 && field.First==truck && truck.Role==Role.Hauler,
                "shortcut 3 did not select the starting truck");
            Input();
            yield return null;
            Input(click:Action.ToggleScore);
            yield return null;
            Input();
            yield return null;
            Input(click:Action.Town,right:true);
            yield return null;
            Frame(Panel.Field);
            Check(truck.Issued>issued && truck.Pending && truck.Destination==game.Towns[0].Center &&
                field.PriorityMessage && field.Message.Contains("infantry"),"vehicle flag order or guidance missing");
            PlayerCheck.Save(lens,lens.targetTexture,"TownVehicle");

            phase="AT vehicle priority";
            var axis=field.Rig.Right;
            var clear=game.OpenField(axis);
            var atTeam=game.StageCheck(1,Role.AntiArmor,clear-axis*10);
            var ifv=game.StageCheck(-1,Role.IFV,clear+axis*10).Leader;
            game.Tick();
            field.Selection.Clear();
            field.Selection.Add(game.Groups[atTeam.Id]);
            field.Rig.Frame(ifv.Position,32);
            Input();
            yield return null;
            Check(field.View.DisplayedAlpha(ifv.Key,out var hull)>0,"IFV is missing from the field");
            Vector2 aim=lens.WorldToScreenPoint(hull+Vector3.up);
            int before=field.First.Issued;
            Point(aim,true);
            yield return null;
            Point(aim);
            yield return null;
            Check(atTeam.ForcedTarget?.Key==ifv.Key && !field.Aiming && field.First.Issued==before,
                "right-clicking an IFV issued a move or missed the live hull");
            PlayerCheck.Save(lens,lens.targetTexture,"AtVehiclePriority");

            phase="fire controls";
            Input(click:Action.HoldFire);
            yield return null;
            Input();
            yield return null;
            Check(atTeam.HoldFire && !atTeam.ForcedTarget.HasValue,"hold fire did not cancel the mark");
            Input(Key.P);
            yield return null;
            Input();
            yield return null;
            Check(field.Mode==Tool.ForceTarget,"target picker shortcut missing");
            Input(Key.Escape);
            yield return null;
            Input();
            yield return null;
            Check(field.Mode==Tool.Select && atTeam.HoldFire && field.First.Issued==before,
                "cancel changed the fire order or route");
            Input(click:Action.ForceTarget);
            yield return null;
            Vector2 empty=lens.WorldToScreenPoint(hull-axis.World(0)*8);
            Point(empty);
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState{position=empty}.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
            yield return null;
            Check(field.Mode==Tool.ForceTarget && !field.PriorityMessage && atTeam.HoldFire &&
                !atTeam.ForcedTarget.HasValue && field.First.Issued==before,"empty pick masked the next hover or changed orders");
            Point(aim);
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState{position=aim}.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
            yield return null;
            Point(aim);
            yield return null;
            Check(field.Mode==Tool.Select && !atTeam.HoldFire && atTeam.ForcedTarget?.Key==ifv.Key,
                "left-click failed to release hold fire and target the displayed hull");
            Input(Key.P,modifier:Key.LeftShift);
            yield return null;
            Input();
            yield return null;
            Check(!atTeam.HoldFire && !atTeam.ForcedTarget.HasValue && field.First.Issued==before,
                "fire at will did not preserve the movement order");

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
            field.Rig.Frame(soldier.Position,24);
            Input();
            yield return null;
            Check(field.View.TargetBounds(soldier.Key,out var targetFrame,out var targetBox) &&
                targetBox.size.y<1 && targetBox.max.z>.8f,"missing prone infantry target");
            var aimCenter=targetFrame.TransformPoint(targetBox.center);
            Vector2 chest=lens.WorldToScreenPoint(aimCenter);
            Point(lens.WorldToScreenPoint(targetFrame.TransformPoint(new Vector3(0,.2f,.8f))));
            yield return null;
            Check(hud.EnemyUnderPointer(out var pickedAt)?.Key==soldier.Key && (pickedAt-aimCenter).sqrMagnitude<.0001f,
                "clicking a prone soldier's legs missed or moved the reticle off the body");
            int truckOrder=game.Groups[unarmed.Id].Issued;
            Point(chest,true);
            yield return null;
            Point(chest);
            yield return null;
            Check(rifles.ForcedTarget?.Key==soldier.Key && !unarmed.ForcedTarget.HasValue &&
                game.Groups[unarmed.Id].Issued==truckOrder,"mixed click missed a soldier or moved an unarmed truck");
            Input(Key.Slash);
            yield return null;
            Input();
            yield return null;
            Check(rifles.HoldFire && !unarmed.HoldFire,"hold fire shortcut reached the wrong units");
            Input(click:Action.FireAtWill);
            yield return null;
            Input();
            yield return null;
            Check(!rifles.HoldFire && !rifles.ForcedTarget.HasValue,"automatic fire button left an order active");

            phase="town perimeter";
            field.Selection.Clear();
            var market=game.Towns[2];
            field.Rig.Frame(market.Center,185);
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
            PlayerCheck.Save(lens,lens.targetTexture,"TownRear");
            int points=game.CompanyScore;
            game.Headquarters.Receive(new Sighting(game.Teams(-1)[0].Leader.Key,game.Ticks,"Scout",market.Center+Vector2.up*86,
                Vector2.left,Role.Line),game.Ticks);
            Advance(1);
            yield return null;
            Check(market.RequiredBlocks(1)==2 && market.Held(1)==1 && market.Income==0 &&
                game.CompanyScore==points,"one block scored beside an enemy approach");
            PlayerCheck.Save(lens,lens.targetTexture,"TownFront");
            game.StageCheck(1,Role.Guard,market.BlockCenter(2));
            Advance(Town.Seconds+1);
            yield return null;
            Check(market.RequiredBlocks(1)==2 && market.Held(1)==2 && market.Scoring==1 &&
                game.CompanyScore==points+1,"second block did not restore income at the front");
            PlayerCheck.Save(lens,lens.targetTexture,"TownReinforced");
        }
    }
}
#endif
