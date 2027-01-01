#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using InputSystem=UnityEngine.InputSystem.InputSystem;
using Key=UnityEngine.InputSystem.Key;
using Keyboard=UnityEngine.InputSystem.Keyboard;
using Mouse=UnityEngine.InputSystem.Mouse;
using LowLevel=UnityEngine.InputSystem.LowLevel;

namespace Siltline
{
    // Build checks run only when launched with an explicit flag: -batchmode
    // -siltline-smoke for headless captures, -siltline-bench for a timed window.
    // A normal play session never starts either of them.
    [DefaultExecutionOrder(100)]
    public sealed partial class PlayerCheck : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            // The cloud box's software renderer turns surfaces painted from a single texel into invalid pixels when it filters at a
            // slant, and the title's lens spreads each of them into a black disc. That goes for its real windows too, whatever flags they
            // start with. There only the ground scans keep the filter, GroundFilter switches the others off. A graphics card never
            // comes here, so nothing changes on one. -slant game and -slant off are for comparison.
            if (SystemInfo.graphicsDeviceName.StartsWith("llvmpipe",StringComparison.Ordinal) && Value("-slant")!="game")
            {
                QualitySettings.anisotropicFiltering=Value("-slant")=="off" ? AnisotropicFiltering.Disable : AnisotropicFiltering.Enable;
                // Headless pictures ask for it themselves, right before each is drawn.
                if (!Application.isBatchMode) RenderPipelineManager.beginContextRendering+=(_,_)=>GroundFilter();
            }
            if (!SavedOptions.Check) return;
            AudioListener.volume=0;
            Debug.Log("Test audio output muted");
            if (!(Application.isBatchMode && Flag("-siltline-smoke")) && !Flag("-siltline-bench") && !Flag("-siltline-hitch")) return;
            var probe = new GameObject("Player check");
            DontDestroyOnLoad(probe);
            probe.AddComponent<PlayerCheck>();
            InputSystem.onAfterUpdate+=SeatMouse;
            BeginTrace();
            if (Value("-bench-fleet") is string unit) FleetLoad(unit);
        }

        // What the running check plays on. ReachField opens it; the scenarios that start before the field does open it themselves.
        // A battle, its camera and the devices are read anew each time: a restart brings others.
        static FieldGame field;
        static FieldHud hud;
        static Camera lens;
        static RenderTexture target;
        static Skirmish game => PlayerCheck.field.Game;
        static FieldCamera rig => PlayerCheck.field.Rig;
        static Mouse mouse => Mouse.current ?? InputSystem.AddDevice<Mouse>();
        static Keyboard keyboard => Keyboard.current ?? InputSystem.AddDevice<Keyboard>();

        // Without a window, Linux puts the mouse at infinity until a check moves it.
        static void SeatMouse()
        {
            var mouse=Mouse.current;
            if (mouse!=null && !float.IsFinite(mouse.position.ReadValue().x))
                LowLevel.InputState.Change(mouse.position,Vector2.zero);
        }

        void OnEnable() => Application.logMessageReceived += OnLog;

        void OnDisable() => Application.logMessageReceived -= OnLog;
        // Broken collects here what it breaks on purpose. In every other check such a line ends the run.
        static List<string> leftOut;

        // What Unity only warns of, though the mesh is wrong: parts that share corners, bounds that are no numbers, a part that isn't there.
        static readonly string[] broken={ "shares part of its index buffer", "abnormal mesh bounds", "submeshIndex out of range" };

        void OnLog(string text,string stack,LogType type)
        {
            if (leftOut!=null && text.StartsWith(Frame.LeftOut,StringComparison.Ordinal)) { leftOut.Add(text); return; }
            if (type==LogType.Error || type==LogType.Exception || type==LogType.Assert || Array.Exists(broken,text.Contains)) Application.Quit(1);
        }

        static string current;
        float? startingPhase;
        // Live replays run alongside FieldGame.Update, which restores last
        // frame's joints. Wait for animation and FieldPosePass.LateUpdate
        // before photographing them. These checks run in a standalone player.
        static readonly WaitForEndOfFrame posed=new();
        // Batch cameras need an explicit render after FieldPosePass but before one-frame draws expire.
        static DetailFilm pendingFilm;
        static System.Action pendingStill;
        static RenderTexture comparison;

        void LateUpdate()
        {
            var film=pendingFilm;
            pendingFilm=null;
            film?.Write();
            pendingStill?.Invoke();
            pendingStill=null;
            // Headless cameras never draw on their own. Advance temporal history even between sampled pictures.
            if (comparison) Capture(comparison);
            if (heard.name!=null) CaptureAudioFrame(heard.sound,2);
        }

        static bool Flag(string name)
        {
            if (current!=null && name.StartsWith("-check-",StringComparison.Ordinal)) return name==current;
            return Array.IndexOf(Environment.GetCommandLineArgs(),name)>=0;
        }

        IEnumerator Start()
        {
            var batch=Application.isBatchMode ? Value("-siltline-scenarios") : null;
            Vale.GroupedChecks=batch!=null;
            var errors=Flag("-keep-going") ? new List<Exception>() : null;
            bool failed=false;

            // Only this probe survives a reload. Keep the engine warm but give
            // each check its own camera, HUD and game.
            var scene=SceneManager.GetActiveScene().buildIndex;
            foreach (string name in batch?.Split(',') ?? new string[] { null })
            {
                if (name!=null) Debug.Log("Siltline scenario begin "+name);
                if (current!=null)
                {
                    var mouse=Mouse.current;
                    var keys=Keyboard.current;
                    if (mouse!=null) InputSystem.ResetDevice(mouse,true);
                    if (keys!=null) InputSystem.ResetDevice(keys,true);
                    yield return SceneManager.LoadSceneAsync(scene,LoadSceneMode.Single);
                    FieldGame.Boot();
                }
                current=name==null ? null : name=="smoke" ? "-siltline-smoke" : "-check-"+name;
                faults.Clear();
                var run=Run(name);
                yield return errors==null ? run : Guard(run,errors);
                if (errors?.Count>0)
                {
                    pendingFilm=null;
                    pendingStill=null;
                    if (leftOut!=null) Frame.Broken.Clear();
                    leftOut=null;
                    try
                    {
                        FinishPictures();
                        if (heard.name!=null) Listen(null);
                        if (target && lens) EndCapture(target);
                    }
                    catch (Exception error) { errors.Add(error); }
                    target=null;
                    foreach (var error in errors)
                    {
                        int line=new System.Diagnostics.StackTrace(error,true).GetFrame(0)?.GetFileLineNumber() ?? 0;
                        Require(error.ToString(),line);
                    }
                    errors.Clear();
                }
                if (faults.Count!=0)
                {
                    failed=true;
                    Debug.Log($"Siltline scenario failed {name ?? "standalone"}: {faults.Count} faults, listed above");
                }
                else if (name!=null) Debug.Log("Siltline scenario passed "+name);
            }
            Application.Quit(failed ? 1 : 0);
        }

        // Unity advances nested iterators itself. Guard each one and unwind its parents on a throw.
        static IEnumerator Guard(IEnumerator steps,List<Exception> errors)
        {
            while (errors.Count==0)
            {
                object wait;
                try
                {
                    if (!steps.MoveNext()) break;
                    wait=steps.Current;
                }
                catch (Exception error) { errors.Add(error); break; }
                yield return wait is IEnumerator child ? Guard(child,errors) : wait;
            }
            try { (steps as IDisposable)?.Dispose(); }
            catch (Exception error) { errors.Add(error); }
        }

        static IEnumerator Frames(float count,Func<bool> until=null)
        {
            for (int i=0;i<count && (until==null || !until());i++) yield return null;
        }

        // The next picture, once the soldiers stand as it shows them.
        static IEnumerator Drawn()
        {
            yield return null;
            yield return posed;
        }

        // The next picture, with everything on the page in its place.
        static IEnumerator Laid()
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
        }

        static void CheckOpening()
        {
            var heading=lens.transform.forward.Ground().normalized;
            var enemy=(game.Rival.Sites[0].Position-game.Company.Sites[0].Position).normalized;
            Require(Vector2.Dot(heading,enemy)>.99999f ? null :
                $"{game.Map.Layout.Name} opening camera faces {heading}, expected {enemy}");
            Vector3 Edge(float y)
            {
                var ray=rig.ViewRay(new Vector2(.5f,y));
                return ray.GetPoint((rig.Pivot-ray.origin.y)/ray.direction.y);
            }
            float depth=Vector3.Distance(Edge(0),Edge(1));
            Require(rig.OnField && !lens.orthographic ? null : "Opening lost its perspective");
            Require(Mathf.Abs(depth-ControlHistory.YardReach)<.01f ? null :
                $"{game.Rules.Mode} opened over {depth:F1} m of level ground");
            game.CheckOpeningRoster();
        }

        static bool InView(Vector2 at) => hud.FieldViewport.Contains(lens.WorldToViewportPoint(at.World(game.Map.Elevation(at))));

        static IEnumerator OpeningRoute(Town objective,string name)
        {
            var patrol=game.OwnGroups[0].Position;
            Require(field.First==null && InView(patrol) && !hud.ExpandedMap &&
                hud.HasPanelControl(Action.TownLabel,objective.Index-game.Rules.FirstTown)
                ? null : $"{name} lost the starting patrol or the minimap letter for {objective.Name}");
            bool paused=field.Paused;
            if (!paused) field.Act(Action.Pause);
            var focus=rig.Focus;
            float span=rig.Span;
            // The loading page fades over the first pictures of a battle.
            while (hud.Veiled) yield return null;
            yield return SettleSurvey();
            Require(field.Paused && field.MeasuringField(false) && !field.MeasuringField(true)
                ? null : "Auto must measure a paused field once loading ends");
            Save(name+"Opening");
            if (game.Rules.Towns && !InView(objective.Center))
            {
                int id=objective.Index-game.Rules.FirstTown;
                if (game.Rules.Mode==BattleMode.TownControl)
                    yield return ObjectiveEdges(id,name);
                var badge=hud.ControlCenter(Action.TownLabel,id);
                Require(hud.Hit(badge,out bool label)==(Action.TownLabel,id) && label
                    ? null : $"{name} off-screen objective has no clickable field badge");
                yield return Click(badge);
                yield return Frames(90,()=>!rig.Gliding);
                Require(!rig.Gliding && (rig.Focus-objective.Center).sqrMagnitude<1 && field.First==null
                    ? null : $"{name} objective badge missed {objective.Name}");
            }
            yield return Settle(focus,FieldCamera.Opening);
            Save(name+"OpeningClose");
            yield return Settle(focus,span);
            yield return LocateRoute(patrol,objective.Center,name);
            if (!paused) field.Act(Action.Pause);
        }

        static IEnumerator ObjectiveEdges(int id,string name)
        {
            var voices=field.Voices;
            var previous=voices.Film;
            var sizes=new[] { (1512,982), (1920,1080) };
            var quiet=new Vector2[sizes.Length];
            // The rim of the open field: the edge of the picture, or a panel that is drawn there.
            bool AtRim(Vector2 centre)
            {
                var box=FieldHud.Grow(new Rect(centre,Vector2.zero),FieldHud.ControlHeight);
                return Mathf.Min(box.xMin,hud.w-box.xMax,box.yMin-hud.objectiveBounds.yMax,hud.h-box.yMax)<=FieldHud.Gap ||
                    !hud.Clear(FieldHud.Grow(box,2*FieldHud.Gap),panelsOnly:true);
            }
            // Capture both quiet frames first. A subtitle outlasts the call.
            try
            {
                foreach (bool radio in new[]{false,true})
                {
                    string call=game.OwnGroups[0].Call;
                    if (radio) voices.Film=new SquadVoices.Turn { Speaker=call,Heading=call,Caption="Moving to the objective." };
                    for (int i=0;i<sizes.Length;i++)
                    {
                        var (width,height)=sizes[i];
                        var buffer=CaptureBuffer(width,height);
                        try
                        {
                            CaptureTarget(buffer);
                            yield return Frames(4);
                            var badge=hud.ControlCenter(Action.TownLabel,id);
                            var at=hud.ToHud(badge);
                            var box=FieldHud.Grow(new Rect(at,Vector2.zero),FieldHud.ControlHeight);
                            Require(box.yMin>=hud.objectiveBounds.yMax && hud.Clear(box,panelsOnly:true) &&
                                hud.Hit(badge,out bool label)==(Action.TownLabel,id) && label
                                ? null : $"{name} {width} objective missing or obscured");
                            var town=game.Towns[id].Center;
                            Vector2 point=lens.WorldToScreenPoint(town.World(game.Map.Elevation(town)));
                            var tip=badge+(point-badge).normalized*(FieldHud.ControlHeight-FieldHud.Gap)*hud.Scale;
                            Require(AtRim(at) && hud.Hit(tip,out label)==(Action.TownLabel,id) && label
                                ? null : $"{name} {width} objective at {at} is off the edge or points away from town");
                            if (!radio) quiet[i]=badge;
                            else Require(hud.ticker.width>0 && badge==quiet[i]
                                ? null : $"{name} {width} objective moved or radio call missing");
                            Save(name+(radio?"ObjectiveRadio":"Objective")+width,buffer);
                            if (!radio)
                            {
                                // Aim through the space a call would occupy on the left.
                                var focus=rig.Focus;
                                float span=rig.Span,close=FieldCamera.Opening/2;
                                var offset=lens.transform.right.Ground()*lens.aspect-lens.transform.forward.Ground().normalized;
                                yield return Settle(town+offset*(close*.65f),close);
                                var left=hud.ToHud(hud.ControlCenter(Action.TownLabel,id));
                                var centre=new Vector2(hud.w,hud.h)*.5f;
                                var projected=hud.ToHud(lens.WorldToScreenPoint(town.World(game.Map.Elevation(town))));
                                // Only a drawn panel may keep it from the edge. The place of a call is free while nobody speaks.
                                Require(AtRim(left) && Vector2.Angle(left-centre,projected-centre)<.1f
                                    ? null : $"{name} {width} empty radio corner displaced the objective to {left}");
                                yield return Settle(focus,span);
                            }
                        }
                        finally
                        {
                            CaptureTarget(target);
                            buffer.Release();
                            Destroy(buffer);
                        }
                    }
                }
            }
            finally { voices.Film=previous; }
            yield return Frames(4);
        }

        static IEnumerator LocateRoute(Vector2 start,Vector2 end,string name)
        {
            float span=rig.Span;
            yield return OrderShortcut(Action.Frame);
            yield return Frames(90,()=>!rig.Gliding);
            Require(field.First==null && !rig.Gliding && rig.Span>span && InView(start) && InView(end) &&
                (!game.Rules.Contest.Pickup || InView(game.OwnGroups.First(g=>g.Role==Role.Hauler).Position))
                ? null : $"{name} Locate missed the route from {start} to {end}");
            Save(name+"Route");
        }

        enum StartAt { Field, RedSalt, Title, Updates, Ready, Window, Playback, Launch }

        readonly struct Scenario
        {
            public readonly string Flag, Report;
            public readonly StartAt Start;
            public readonly Func<IEnumerator> Steps;

            public Scenario(string flag,Func<IEnumerator> steps,StartAt start=StartAt.Field,string report=null)
            {
                Flag=flag;
                Steps=steps;
                Start=start;
                Report=report;
            }
        }

        // The roster and its opening picture must use the same side.
        static bool fleet => Flag("-check-fleet");
        static bool rivalArt => Flag("-check-units") && Flag("-rival-units") || fleet && Flag("-rival-fleet");

        // Keep literal flags: Tools/siltline.py checks the player for each one.
        // The first match wins. Plain smoke ends after the opening checks.
        Scenario[] Scenarios() => new Scenario[]
        {
            new("-siltline-bench",WindowBench,StartAt.Window),
            new("-siltline-hitch",Hitches,StartAt.Window),
            new("-check-updates",CheckUpdates,StartAt.Updates),
            new("-check-flow",()=>new FlowScenario().Run(),StartAt.Launch),
            new("-check-towns",()=>new FlowScenario().TownBattle(),StartAt.Launch,
                "Headless check passed: TOWNS default, navigation, orders, contest, scoring, victory and rematch"),
            new("-check-free",FreeTownsChecks,StartAt.Ready,
                "Headless check passed: Free Towns support, convoy, town income and replacements"),
#if !UNITY_WEBGL
            new("-check-invite",InviteCheck.Run,StartAt.Title,"Headless check passed: invite TLS"),
#endif
            new("-check-lan",()=>new LanScenario().Run(),StartAt.Title,"Headless check passed: LAN"),
            new("-check-foundry",()=>DistrictCheck(true),StartAt.Title),
            new("-battle-play",()=>new BattlePlay(this).Run(),StartAt.Playback,"Headless check passed: Red Salt from title to report"),
            new("-check-redsalt",()=>DistrictCheck(false),StartAt.Title),
            new("-check-training",PlayTraining,StartAt.Title,"Headless check passed: guided battle by its card alone"),
            new("-check-menus",CheckMenus,StartAt.Title,"Headless check passed: menus"),
            new("-check-poses",()=>Poses()),
            new("-check-terrain",Terrain),
            new("-check-casualties",()=>Casualties()),
            new("-check-units",()=>ModelChecks(fleet,rivalArt)),
            new("-check-fleet",()=>ModelChecks(fleet,rivalArt)),
            new("-check-session",PlaySession),
            new("-check-fortification",CheckFortification),
            new("-check-contacts",CheckContacts),
            new("-check-adapt",CheckAdaptation),
            new("-check-dispatch",CheckDispatch),
            new("-check-service",CheckService),
            new("-check-buildings",Buildings),
            new("-check-houses",Houses),
            new("-check-inside",Inside),
            new("-check-base",Base),
            new("-check-placement",()=>new Placing().Run()),
            new("-check-wreck",WitnessedWreck),
            new("-check-relief",SendRelief),
            new("-check-fire",Firefight),
            new("-check-enemy",Enemy),
            new("-check-flank",Flank),
            new("-observe-match",()=>ObserveMatch(Value("-observe-match"))),
            new("-check-armour",Armour),
            new("-check-suppress",SuppressArea),
            new("-check-cross",Crossing),
            new("-check-street",Street),
            new("-check-quarter",Quarter),
            new("-check-entry",Entry),
            new("-check-storm",Storm),
            new("-check-shelling",Shelling),
            new("-check-cards",Cards),
            new("-check-plates",Plates),
            new("-check-battle-redsalt",()=>Battle(District.RedSalt)),
            new("-check-battle-fallujah",()=>Battle(District.Fallujah)),
            new("-check-battle",()=>Battle(District.Foundry)),
            new("-check-views",Views),
            new("-check-orders",Orders),
            new("-check-convoy",ConvoyRoute),
            new("-check-drone",CheckDrone),
            new("-check-landing",CheckLanding),
            new("-check-mixed",Mixed),
            new("-check-docks",DockReview),
            new("-check-masons",QuietMasons),
            new("-check-depot",Depot),
            new("-check-mortar",Mortar),
            new("-check-daylight",Sunlight),
            new("-check-radio",RadioExchange),
            new("-check-distant",Distant),
            new("-check-soak",Soak),
            new("-check-shaders",LateShaders),
            new("-check-destruction",Destruction),
            new("-check-broken",Broken),
            new("-check-load-redsalt",Load,StartAt.RedSalt),
            new("-check-load",Load),
            new("-check-frame-cost",FrameCost),
            new("-check-chip",ChipCost),
            new("-check-closeup",CloseUp),
            new("-check-trench",TrenchWatch),
            new("-check-raid",Raids),
            new("-check-squad",Squad),
            new("-check-zoom",()=>new Zoom().Run()),
            new("-check-camera",()=>new CameraBreak().Run()),
            new("-check-overview",CheckOverview),
            new("-siltline-smoke",null)
        };

        Scenario Select(string name)
        {
            var flags=current==null ? Environment.GetCommandLineArgs() : new[] { current };
            foreach (var scenario in Scenarios())
                if (Array.IndexOf(flags,scenario.Flag)>=0) return scenario;
            throw new InvalidOperationException("Unknown field scenario "+name);
        }

        public IEnumerator Run(string name)
        {
            var scenario=Select(name);
            var start=scenario.Start;
            double began=Time.realtimeSinceStartupAsDouble;
            Application.runInBackground=true;
            Time.captureFramerate=60;
            // A launch check measures the loading page itself.
            if (start!=StartAt.Launch)
                foreach (var frame in ReachField(start)) yield return frame;

            bool opening=start==StartAt.Field || start==StartAt.RedSalt;
            if (opening) Opening();
            // Forward the original frame sequence, including nested Unity instructions.
            if (scenario.Steps!=null)
            {
                var steps=scenario.Steps();
                using (steps as IDisposable)
                    while (steps.MoveNext()) yield return steps.Current;
            }
            if (opening)
            {
                EndCapture(target);
                target=null;
                Passed("Headless check passed");
            }
            else if (scenario.Report!=null) Passed(scenario.Report);
            Debug.Log($"Siltline elapsed {scenario.Flag} {Time.realtimeSinceStartupAsDouble-began:F3}s");
        }

        IEnumerable ReachField(StartAt start)
        {
            yield return null;
            field=FindAnyObjectByType<FieldGame>();
            if (start==StartAt.Updates) FieldGame.FocusOverride=false;
            while (field.Menu==Panel.Loading) yield return null;
            hud=field.Display;
            lens=rig.Lens;
            if (start!=StartAt.Playback)
            {
                Prepare(start);
                if (start!=StartAt.Window)
                    foreach (var frame in SetUpCamera()) yield return frame;
            }
        }

        static void Prepare(StartAt start)
        {
            if (start==StartAt.Title || start==StartAt.Updates)
            {
                Require(field.Menu==Panel.Main && game.Ticks==0 ? null : "Expected a frozen main menu");
                field.Act(Action.Setup);
                field.Act(Action.Back);
                Require(field.Menu==Panel.Main ? null : "Setup did not return to the main menu");
            }
            else Require(field.Menu==Panel.Field ? null : "Scenario blocked by menu");
            // Measure each part of the mix with the others turned down.
            var number=System.Globalization.CultureInfo.InvariantCulture;
            if (float.TryParse(Value("-combat-volume"),System.Globalization.NumberStyles.Float,number,out float combat)) FieldAudio.CombatVolume=combat;
            if (float.TryParse(Value("-effects-volume"),System.Globalization.NumberStyles.Float,number,out float effects)) FieldAudio.EffectsVolume=effects;
            if (float.TryParse(Value("-voice-volume"),System.Globalization.NumberStyles.Float,number,out float voice)) SquadVoices.Volume=voice;
            SquadVoices.Chatter=Value("-radio-chatter") switch
            {
                "full" => Chatter.Full,
                "reduced" => Chatter.Reduced,
                "urgent" => Chatter.Urgent,
                _ => SquadVoices.Chatter
            };
            if (start==StartAt.RedSalt)
            {
                field.Restart(field.Setup);
                Require(game.Map.Layout.Id==District.RedSalt ? null : "Load scenario did not deploy on Red Salt");
            }
        }

        IEnumerable SetUpCamera()
        {
            target=Flag("-cinematic") ? CaptureBuffer(1920,1080) : CaptureBuffer(1440,900);
            SetupCapture(target);
            // A reload can resume on either side of Update. Start at the same
            // simulation instant as a fresh process, including sub-tick motion.
            if (current!=null && startingPhase.HasValue)
            {
                while (field.Phase<startingPhase.Value) yield return null;
                Require(Mathf.Approximately(field.Phase,startingPhase.Value) ? null :
                    $"Scene started out of step: {field.Phase} vs {startingPhase.Value}");
            }
            else
            {
                yield return Frames(25);
                startingPhase=field.Phase;
            }
        }

        static void Opening()
        {
            CheckOpening();
            if (game.Rules.Mode==BattleMode.Conquest)
                foreach (var group in game.OwnGroups)
                    Require(hud.FieldViewport.Contains(lens.WorldToViewportPoint(group.Position.World(game.Map.Elevation(group.Position))))
                        ? null : $"{group.Call} outside the opening view at {group.Position}");
            if (game.Own.Count!=game.Groups.Count || game.Personnel!=game.Rules.OpeningRecruits || game.Groups.Any(g=>g.Issued!=(game.RidesOut(g) ? 1 : 0)))
                throw new Exception("Incorrect starting force, or an order that is not the opening ride");
            Save(Flag("-check-units") && rivalArt ? "LowWaterRival" : "LowWater");
        }

        internal static string Value(string name) => SavedOptions.Value(name);

        // One rendering setting changed at a time, to attribute GPU cost.
        static void Variant(string name)
        {
            var urp=(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var sun=RenderSettings.sun.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>() ??
                    RenderSettings.sun.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            switch (name)
            {
                case "ssao":
                    foreach (var data in urp.rendererDataList)
                        foreach (var feature in data.rendererFeatures) feature.SetActive(false);
                    break;
                case "cascades2": urp.shadowCascadeCount=2; break;
                case "cascades1": urp.shadowCascadeCount=1; break;
                case "softlow": sun.softShadowQuality=UnityEngine.Rendering.Universal.SoftShadowQuality.Low; break;
                case "noshadow": RenderSettings.sun.shadows=LightShadows.None; break;
                case "msaa": urp.msaaSampleCount=1; break;
                case "bloom":
                    foreach (var volume in FindObjectsByType<UnityEngine.Rendering.Volume>())
                        if (volume.profile.TryGet<UnityEngine.Rendering.Universal.Bloom>(out var bloom)) bloom.intensity.Override(0);
                    break;
                case "hdr": urp.supportsHDR=false; break;
                case "depth": urp.supportsCameraDepthTexture=false; break;
                case "base": break;
                default: throw new Exception("Unknown bench variant "+name);
            }
        }

        // -keep-going names every fault of a run by its line here instead of stopping at the first. The run still fails.
        static readonly Dictionary<int,int> faults=new();

        static void Require(string error,[System.Runtime.CompilerServices.CallerLineNumber] int line=0)
        {
            if (error==null) return;
            if (!Flag("-keep-going")) throw new Exception("Bench setup: "+error);
            faults.TryGetValue(line,out int seen);
            faults[line]=seen+1;
            if (seen<3) Debug.Log($"FAULT at {line}: {error}");
        }

        // -low-detail films on the Low preset. It holds through every restart of the match.
        static void LowDetail()
        {
            if (!Flag("-low-detail")) return;
            field.Act(Action.Preset,0);
            Require(field.Prefs.CurrentPreset==0 && lens.GetUniversalAdditionalCameraData().requiresDepthTexture
                ? null : "Low smoke lost scene depth");
        }

        static IEnumerator SettleSurvey()
        {
            // Wait past any gap between reports, on the same clock as the fade. A full scan has a fixed budget
            // per frame and the front on the map glides in real seconds during a pause, so bound the wait in both.
            float steady=0, patience=Time.realtimeSinceStartup+15;
            for (int i=0;(i<1800 || Time.realtimeSinceStartup<patience) && steady<.25f;i++)
            {
                yield return null;
                steady=field.View.SurveySettled() && hud.FrontSettled ? steady+Time.deltaTime : 0;
            }
            Require(steady>=.25f ? null : $"Ground survey did not settle at tick {game.Ticks}, paused={field.Paused}");
        }

        // Forward each wait directly. Changing phase must not cost a frame.
        static IEnumerable Phases(params IEnumerable[] phases)
        {
            foreach (var phase in phases)
                foreach (var step in phase) yield return step;
        }

        static IEnumerator CleanView()
        {
            if (field.Minimal) yield break;
            yield return HoldKeys(1,Key.F2);
            SendKeys();
            Require(field.Minimal ? null : "Failed to hide the HUD");
        }

        static void FinishPictures()
        {
            var last=writing;
            writing=System.Threading.Tasks.Task.CompletedTask;
            captureHud=null;
            rgb=null;
            last.GetAwaiter().GetResult();
        }

        internal static void Passed(string message)
        {
            FinishPictures();
            if (faults.Count==0) Debug.Log(message);
        }
    }
}
#endif
