using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Siltline
{
    public enum Tool { Select, Build, Rally, Occupy, AimMission, AirStation, ForceTarget }
    public enum Panel { Field, Main, Setup, Options, Pause, Guide, Confirm, Leave, Report, Loading, Lan, Updates, WhatsNew }
    public enum Action
    {
        Ground, Block, Map, Group, Person, Base, CycleBase, Pause, Speed, Sound, Guide, Recruit, Buy,
        Trench, ForwardBase, Clinic, Rally, Halt, All, Frame, Back, Restart, Confirm, Build, Chart, Traffic,
        Overview, LocateBase, Structure, Tab, Blueprint, Enemy, Unit, Inspect, Fleet, CancelProduction,
        Regroup, LocateStray,
        Menu, Setup, Options, Leave, Main, Quit, Deploy, ChangeMode, Duration, Stock, Rival, District, TownGoal,
        SettingsPage, SetPreference, Defaults, Preset, CycleResolution, CycleRefresh, Route, Man, Town, TownLabel, RingBell, RingAndKeep,
        Reinforce, Fortify, HelpWork, DismissHouse, Adapt, PostTeam, PlanWatch, WatchPreset,
        CareTeam, SendToCare, CarePage, LocateTeam, SupplyPost, SupplyGroup, PinLayer, QuickSupply, EditSupply, SupplyZoom, SupplyOrder, SupplyView,
        MapLayer, SupplyUnit, SupplySite, SupplyStep, SupplyPage, CancelSupply, SendSupply, FindGround, Care, Posture,
        DigIn, RosterPage, Research, Study, Outpost, ResearchBranch, OccupyTrench, AimMission, FindDrone, CancelResearch,
        FindReport, VisitReport, NextAlert, ReturnView,
        AutoResearch, PrioritizeStudy, RemoveStudy, ClearStudies, StudyPage, ShowStudy, ResumeStudies, RadioPage, ToggleRoster, ToggleScore, ToggleUnit, Suppress,
        Lan, LanHost, LanChoose, LanJoin, LanStart, LanRetry, LanSide, LanReady, LanKick, LanSettings, Updates, GetUpdate, AutoDownload, ReleasePage, WhatsNew, NewsTopic,
        GuidePage, Training, ChooseFaction, AirView, Infrared, AirContact, AirStrike, RecallAir, AirZoom, AirCenter,
        TrenchShape, Support, Aid, AidSelect, BookAid, LocateAid, RefundOnly,
        Later, LanScan, LanCopy, LanPaste, LanClear, LanPage, LanAddress, ForceTarget, HoldFire, FireAtWill, Muster, Unload
    }

    public sealed partial class FieldGame : MonoBehaviour
    {
        internal readonly LanSession Lan=new();
        readonly MatchSharing sharing=new();
        internal MatchWatch Diagnostics { get; private set; }
        internal DesktopUpdate Updates { get; private set; }
        internal DesktopInstall Installer { get; private set; }
        District soloMap;
        MatchRules soloRules;
        bool sentRequest;
        ILanOrder targetRequest;
        internal bool TargetPending => targetRequest?.State==LanOrderState.Pending;

        public Skirmish Game { get; private set; }
        public FieldView View { get; private set; }
        public FieldCamera Rig { get; private set; }
        public readonly List<Group> Selection = new List<Group>();
        int selectionRevision;
        public readonly Dictionary<int,Sighting> Picture = new Dictionary<int,Sighting>();
        public Tool Mode { get; private set; }
        // Local menus can cover a running battle. Its result replaces the whole stack.
        readonly Stack<Panel> dialogs = new();
        internal Panel Root { get; private set; }
        public Panel Menu => dialogs.Count==0 ? Root : dialogs.Peek();
        internal bool AtTitle => Root==Panel.Main;
        internal int GuidePage { get; private set; }
        internal Training Training { get; private set; }
        public MatchRules Setup { get; private set; }
        internal Preferences Prefs { get; private set; }
        public bool MenuMotion => Prefs.Motion.Enabled;
        public float MenuTime { get; private set; }
        public bool Paused { get; private set; }
        // Action ids 1..4 retain their literal speeds; zero is the shortcut.
        internal const int HalfSpeed=-1, MaxSpeed=4;
        public float MatchSpeed { get; private set; } = 1;
        // Half speed is the first stop on the control, before 1x through 4x.
        internal int SpeedStep => (int)MatchSpeed;
        internal static int SpeedChoice(int step) => step==0 ? HalfSpeed : step;
        public bool Fast => MatchSpeed>1;
        public bool Minimal { get; private set; }
        public int SelectedPerson { get; private set; } = -1;
        int selectedPersonKey;
        internal bool ShowsMember(int slot,int key) =>
            First is { } g && (uint)slot<g.Reports.Length && g.Reports[slot].Key==key;
        bool InspectionCurrent => SelectedPerson<0 || ShowsMember(SelectedPerson,selectedPersonKey);
        // The camera rides along with the selected person (I); any steering ends it.
        public bool Following => following && SelectedPerson >= 0 && First != null;
        public bool Muted => tones.mute;
        public bool Modal => Menu != Panel.Field || Game.Winner != 0;
        public string Message { get; private set; }
        internal bool PriorityMessage { get; private set; }
        public string Invalid { get; private set; }
        public float Phase { get; private set; }
        public Vector2 WorldMouse { get; private set; }
        public Vector2 DragStart { get; private set; }
        public Vector2 Pointer { get; private set; }
        public Vector2 DigFrom { get; private set; }
        public Vector2 Marker { get; private set; }
        public float Pulse { get; private set; }
        (Vector2 focus,float span)? beforeReports;
        int lastAlert, newestAlert;
        internal bool CanReturn => beforeReports.HasValue;
        internal bool CanVisit => !Modal && Mode==Tool.Select && !Dragging && !draggingMap && !Aiming &&
            !Rig.Grabbing && House==null && !hud.DetailsOpen && !hud.ExpandedMap;
        public bool Dragging { get; private set; }
        internal bool Aiming { get; private set; }
        internal Vector2 AimPoint { get; private set; }
        internal Vector2 AimHeading { get; private set; }
        Vector2 aimPress;
        bool aimRun, aimTrench, rotatingSite;
        public bool OverHud { get; private set; }
        public bool Boxing => Dragging && Mode == Tool.Select && (Pointer-DragStart).sqrMagnitude > Prefs.Drag.Value*Prefs.Drag.Value;
        public Group Hovered { get; private set; }
        internal int HoveredMember { get; private set; } = -1;
        public Structure HoveredStructure { get; private set; }
        // Buildings whose roofs are lifted: the one under the cursor and those
        // the selected units hold or are heading for.
        public readonly HashSet<int> OpenRoofs = new HashSet<int>();
        public Works Construction { get; private set; }
        public Blueprint Plan => Blueprint.Of(Construction);
        // A manual turn locks the model's yaw, even when a landing snaps.
        public float BuildYaw => held ?? settledYaw;
        public Vector2 BuildPoint => settledAt;
        Vector2 settledAt;
        internal Vector2? NearbyPlot { get; private set; }
        internal bool UsingPlot { get; private set; }
        Vector2 searchCenter;
        float searchYaw;
        int searchIndex,searchTick;
        float settledYaw;
        float? held;
        internal Structure House { get; private set; }
        internal Vector2 HousePointer { get; private set; }
        internal bool DiggingIn { get; private set; }
        public Structure Conversion { get; private set; }
        // The crew that would take the work under the cursor.
        public Group Builder { get; private set; }
        // Gun pits and bunkers (and outposts, built as bunkers) face +z.
        public int Front => Plan.Model is "MGNest" or "Bunker" or "Outpost" ? 1 : -1;
        // The path being drawn for a line of work, and the job under the cursor.
        const float SampleStep = 2.4f;
        public readonly List<Vector2> Path = new(40);
        readonly List<Vector2> drawing = new(40);
        readonly List<Vector2> trenchPreview = new(24);
        internal readonly List<Vector2> AccessRoute = new(12);
        internal int AccessLength { get; private set; }
        internal bool FreePlacement => Mode==Tool.Build && !Plan.Line && !CommandHeld && Keyboard.current?.vKey.isPressed==true;
        Vector2? trenchStart;
        internal TrenchShape Shape { get; private set; }
        internal bool Linking => trenchStart.HasValue;
        internal TrenchEnd From, To;
        internal bool Fitted => Mode==Tool.Build && !Plan.Line && Conversion==null &&
            (BuildPoint-(Dragging ? DigFrom : WorldMouse)).sqrMagnitude>.01f;
        internal List<Vector2> PreviewRoute { get; private set; }
        internal int PreviewLength { get; private set; }
        public Assignment HoveredWork { get; private set; }
        internal readonly List<Vector2> TrenchPlaces=new();
        readonly List<Group> trenchSelection=new();
        (int tick,Vector2 point,(int,int,int) terrain) trenchPreviewAt;
        internal int TrenchNeeded { get; private set; }
        internal bool TrenchFits => TrenchNeeded>0 && TrenchPlaces.Count==TrenchNeeded;
        internal bool ShowTrench => TrenchNeeded>0 && (Mode==Tool.Occupy || aimTrench || Pulse<=0);
        internal Vector2 MissionPoint => hud.OverChart(Pointer) ? hud.ToMap(Pointer) : WorldMouse;
        public Group First => Selection.Count > 0 ? Selection[0] : null;
        internal bool VehiclesOnly => First!=null && !Selection.Exists(g=>g.Stats.Human);
        // Milliseconds spent in parts of the last frame, read by the player benchmark.
        internal double SimulationMs, FieldMs, MarksMs;
        internal int StepsThisFrame;

        internal PostRoster Watch { get; private set; } = PostRoster.Empty;
        internal FieldHud Display => hud;
        FieldHud hud;
        FieldMarks marks;
        Transform world;
        AudioSource tones;
        FieldAmbience ambience;
        FieldAudio sounds;
        internal FieldAudio Sounds => sounds;
        // The company net: squads and the command post talking, with captions.
        internal SquadVoices Voices { get; private set; }
        AudioClip select, confirm, fail;
        float remainder, toastTime;
        bool draggingMap, frameMap, following, focusTransition, steering;
        Preference draggedMixer;
        bool plainTab, hadFocus = true;
        // The field takes camera and order input this frame: the window has
        // focus and no menu or end-of-battle screen is up.
        public bool Live { get; private set; }
        // Another app has focus: the battle is paused and the window draws slowly.
        public bool Away { get; private set; }
        // Player checks stand in for the window's focus; null reads the window.
        internal static bool? FocusOverride;
        VideoSettings video;
        Camera lens;
        internal static readonly int DistrictCount=System.Enum.GetValues(typeof(District)).Length;
        readonly Vale[] layouts=new Vale[DistrictCount];
        District district;
        internal District SelectedDistrict => district;
        internal Vale SelectedLayout => layouts[(int)district] ??= Vale.Load(district);
        void SelectDistrict(int id) => district=(uint)id<DistrictCount ? (District)id : District.Alder;
        static bool ValidDifficulty(int id) => (uint)id<=(uint)Difficulty.Veteran;
        IEnumerator<string> loading;
        internal int LoadStage { get; private set; }
        const string Preparing="Preparing the district";
        internal string LoadingStep => loading?.Current ?? Preparing;
        internal string Performance { get; private set; }
        float sampleTime;
        double sampleSimulation;
        int sampleCount;
        // A unit's counter or label pressed at the start of a drag; it is
        // chosen on release unless the drag became a box.
        int pressedUnit = -1;
        bool boxStarted;
        Group lastClicked;
        float lastClickAt;

        // Pressing Play from the original URP template scene also starts the match.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        internal static void Boot()
        {
            if ((SceneManager.GetActiveScene().name == "SampleScene" || SceneManager.GetActiveScene().name == "LowWater") &&
                !FindAnyObjectByType<FieldGame>())
                new GameObject("Holdfast").AddComponent<FieldGame>();
        }

        // Frame pacing on macOS. Frames reach the screen evenly only when they are
        // synced to the display (the player runs on CAMetalDisplayLink: see
        // metalUseMetalDisplayLink in ProjectSettings). Start unsynced until the
        // window has had focus once, so a launch behind other windows can't strand
        // the main thread on a present; then stay synced. Switching back and forth
        // on every window switch cost a hitch each time (110 ms in one session).
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void MacFramePacing()
        {
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=Application.isBatchMode ? -1 : 15;
        }

#endif
        int appliedLimit=int.MinValue;
        void Pace()
        {
            int limit=Prefs.Frames.Value;
            if (Application.isBatchMode || !Application.isFocused || limit==appliedLimit) return;
            appliedLimit=limit;
            QualitySettings.vSyncCount=limit==0?1:0;
            Application.targetFrameRate=limit==0?-1:limit;
        }

        void Awake()
        {
#if !UNITY_STANDALONE_OSX || UNITY_EDITOR
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 1;
#endif
            Prefs = new Preferences();
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            Updates=Application.isBatchMode && SavedOptions.Flag("-check-updates")
                ? new DesktopUpdate(PlayerCheck.Value("-update-archive")) : new DesktopUpdate();
#else
            Updates=new DesktopUpdate();
#endif
            Installer=new DesktopInstall();
            // The incremental collector works in 3 ms slices whenever allocation
            // calls for one, landing inside whatever tick allocated: over the 2 ms
            // tick budget on its own. Short slices, as the editor checks assume.
            UnityEngine.Scripting.GarbageCollector.incrementalTimeSliceNanoseconds=200_000;
            // Plain lines in Player.log: the slow-frame notes below are read by people.
            Application.SetStackTraceLogType(LogType.Log,StackTraceLogType.None);
            Diagnostics=new MatchWatch(Lan,Prefs.Diagnostics.Enabled);
            Diagnostics.MatchClosed+=sharing.Close;
            Debug.Log($"Siltline started: vsync={QualitySettings.vSyncCount}, cap={Application.targetFrameRate}");
            var sun = FindAnyObjectByType<Light>();
            if (!sun) sun = new GameObject("Sun and moon").AddComponent<Light>();
            Landscape.Daylight(sun);
            tones = gameObject.AddComponent<AudioSource>();
            tones.playOnAwake = false;
            ambience = new FieldAmbience(gameObject);
            // Interface tones answer clicks even while the field is paused.
            tones.ignoreListenerPause = true;
            select = Tone(550, 760, .075f);
            confirm = Tone(598, 908, .14f);
            fail = Tone(278, 165, .18f);
            Lan.Feedback+=Notify;
            Lan.MovesResolved+=(message,all)=> { Notify(message,!all); OrderSound(all); };
            Training=new Training(this);
            ReadDistrict();
            // Direct-to-field fixtures predate the menu and exercise base conquest.
            bool fixture=SavedOptions.Check && !SavedOptions.Flag("-check-menus") &&
                !SavedOptions.Flag("-check-flow") && !SavedOptions.Flag("-check-towns") && !SavedOptions.Flag("-check-snow") &&
                !SavedOptions.Flag("-check-lan") && !SavedOptions.Flag("-check-updates");
            int mode=fixture ? (int)BattleMode.Conquest : SavedOptions.Read("BattleMode",(int)BattleMode.TownControl);
            int rival=SavedOptions.Read("RivalCommand",(int)Difficulty.Veteran);
            int faction=SavedOptions.Read("AlderFaction",0);
            Setup = new MatchRules((BattleMode)Mathf.Clamp(mode,0,(int)BattleMode.TownControl),
                Mathf.Clamp(SavedOptions.Read("BattleMinutes",15),5,30),
                Mathf.Clamp(SavedOptions.Read("BattleSupplies",100),100,300),
                ValidDifficulty(rival) ? (Difficulty)rival : Difficulty.Veteran,
                SavedOptions.Read("TownTarget",Town.Standard),
                alderFaction:(uint)faction<=(uint)Faction.FreeTowns ? (Faction)faction : Faction.Union);
            hud = FieldHud.Create(this);
            lens=Camera.main;
            if (!lens)
            {
                lens=new GameObject("Field camera",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();
                lens.tag="MainCamera";
            }
            video=new VideoSettings(Prefs,lens);
            if (fixture) Restart(Setup);
            else Load(Setup,Panel.Main);
        }

        static AudioClip Tone(float first, float second, float duration)
        {
            const int rate = 24000;
            var samples = new float[(int)(rate*duration)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float freq = t < .46f ? first : second;
                samples[i] = Mathf.Sin(2*Mathf.PI * i*freq/rate) * Mathf.Abs(Mathf.Sin(t*2*Mathf.PI)) * .09f;
            }
            var clip = AudioClip.Create("Radio", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void ReadDistrict()
        {
            var legacy=SavedOptions.Read("SnowMap",0)==1 ? District.Frostmill : District.Alder;
            SelectDistrict(SavedOptions.Read("District",(int)legacy));
        }

        void Load(MatchRules rules,Panel destination,bool train=false)
        {
            Diagnostics.EndMatch("left");
            SetRoot(Panel.Loading);
            LoadStage=0;
            AudioListener.pause=true;
            loading=BuildBattle(rules,destination,train).GetEnumerator();
            hud.SetVerticesDirty();
        }

        // Existing scripted fixtures need a synchronous reset. The player always
        // advances the same builder a slice at a time through Update.
        internal void Restart(MatchRules rules)
        {
            Diagnostics.EndMatch("left");
            foreach (var step in BuildBattle(rules,Panel.Field)) { }
            Diagnostics.BeginMatch(Game,Voices);
        }

        IEnumerable<string> BuildBattle(MatchRules rules,Panel destination,bool train=false)
        {
            LeaveAir();
            Training.End();
            yield return Preparing;
            if (world)
            {
                HaltInput();
                Game.Notice -= Notify;
                View.Dispose();
                marks.Dispose();
                Voices?.Dispose();
                Voices=null;
                View=null;
                marks=null;
                world.gameObject.SetActive(false);
                Destroy(world.gameObject);
                yield return "Clearing the field";
            }
            world = new GameObject("Match").transform;
            world.SetParent(transform, false);
            if (Game==null)
            {
                foreach (var step in FieldWarmup.Run()) yield return step;
            }
            LoadStage=1;
            yield return "Mapping the roads";
            var selected=SelectedLayout;
            // A new chance for the rival's choices each battle; checks play a fixed one.
            Game = new Skirmish(selected,rules,Lan.NeedsBuild ? Lan.Seed : Application.isBatchMode ? 0 : System.Environment.TickCount);
            ambience.Reset(Game.Map);
            // Each LAN player sees and commands from their own side.
            if (Lan.NeedsBuild) Game.Viewer=Lan.LocalSide;
            Game.Notice += Notify;
            Rig = new FieldCamera(lens, Game.Map, Game.Viewer);
            EndVisits();
            Rig.Halt();
            LoadStage=2;
            yield return "Preparing the landscape";
            View = new FieldView(Game, world) { Foley=ambience.Foley };
            LoadStage=3;
            yield return "Surveying the valley";
            foreach (var step in View.Build()) yield return step;
            sounds = new FieldAudio(Game, world) { Ear=ambience.Ear };
            Voices = new SquadVoices(Game, world);
            ApplyOptions();
            marks = new FieldMarks(this, world);
            Selection.Clear();
            Picture.Clear();
            hud.PinLayer(MapLayer.Field);
            hud.ResetPanels();
            hud.Tab = 0;
            SetRoot(destination);
            Mode = Tool.Select;
            targetRequest=null;
            MatchSpeed=1;
            Paused = following = false;
            Minimal = false;
            SelectedPerson = -1;
            MenuTime = remainder = Pulse = toastTime = 0;
            SetPhase(0);
            Hovered = null;
            HoveredStructure = Conversion = House = null;
            DiggingIn=false;
            HoveredWork = null;
            TrenchNeeded=0;
            TrenchPlaces.Clear();
            trenchSelection.Clear();
            Path.Clear();
            OpenRoofs.Clear();
            Message = Invalid = null;
            if (train) Training.Start();
        }

        internal void SetPhase(float seconds)
        {
            Phase=seconds;
            if (video.UpdateLighting(seconds)) Rig.RefreshHaze();
        }

        void ApplyOptions()
        {
            Diagnostics.SetEnabled(Prefs.Diagnostics.Enabled);
            sharing.SetEnabled(Diagnostics.CanShare && Prefs.ShareMatches);
            bool record=Prefs.Diagnostics.Enabled && !Diagnostics.DisabledByFlag;
            if (record!=recording)
            {
                recording=record;
                ResetFrameStats();
                Recorder.Clear();
                previousCpu=0;
                previousUpdate=0;
            }
            // Headless checks control their own timed windows and never upload.
            if (!SavedOptions.Check && !Application.isEditor)
            {
                if (Timings.On!=record) Timings.Reset();
                Timings.On=record;
            }
            AudioListener.volume = Prefs.Mute.Enabled ? 0 : Prefs.Volume.Factor;
            FieldAudio.CombatVolume = Prefs.Combat.Factor;
            FieldAudio.EffectsVolume = Prefs.Effects.Factor;
            SquadVoices.Volume = Prefs.Voices.Factor;
            SquadVoices.Chatter = (Chatter)Prefs.Chatter.Value;
            tones.mute = Prefs.Mute.Enabled;
            Rig.PanSpeed = Prefs.Pan.Factor;
            Rig.ZoomSpeed = Prefs.Zoom.Factor;
            Rig.TurnSpeed = Prefs.Turn.Factor;
            Rig.ShiftBoost = Prefs.Boost.Factor;
            Rig.ReverseWheel = Prefs.Invert.Enabled;
            // Versus never shows a player what the other side's troops see.
            View.RevealEnemies=!Prefs.FogOfWar.Enabled && !Game.Rules.Versus;
            View.SetDetail(Prefs.Scenery.Factor,Prefs.Foliage.Factor,Prefs.Particles.Value);
        }

        void CycleMode(Preference option,int direction)
        {
            int count=option.Labels.Length;
            ChangePreference(option,(option.Selected+direction+count)%count);
        }

        void ChangePreference(Preference option,int choice)
        {
            if (option==null)
            {
                // Resetting gameplay must never undo a privacy choice.
                foreach (var row in Prefs.Rows) if (row!=Prefs.Diagnostics) row.Choose(-1);
            }
            else option.Choose(choice);
            bool window=option==Prefs.Window || option==Prefs.Size || option==Prefs.Refresh || (option==null && Prefs.Page==0);
            if (option==Prefs.Size || (option==null && window)) Prefs.UpdateRates();
            SavedOptions.Save();
            ApplyOptions();
            if (option!=Prefs.Mute && Prefs.Page<3) video.Apply(window);
            if (option==Prefs.Errors) tones.PlayOneShot(fail,option.Factor);
            else if (option==Prefs.Orders || option==Prefs.Results) tones.PlayOneShot(confirm,option.Factor);
            else if (option==Prefs.Selection) SelectSound();
            else if (option==Prefs.Volume || option==Prefs.Mute) tones.PlayOneShot(select);
        }

        void SelectSound() => tones.PlayOneShot(select,Prefs.Selection.Factor);

        void OrderSound(bool success)
        {
            tones.PlayOneShot(success?confirm:fail,success?Prefs.Orders.Factor:Prefs.Errors.Factor);
        }

        void BeginBattle()
        {
            Diagnostics.BeginMatch(Game,Voices);
            Paused=Lan.Active ? Lan.Paused : Prefs.StartPaused.Enabled;
            if (Lan.Active) Notify(!Lan.Versus ? "LAN co-op / Every player commands this company" :
                Lan.LocalSide>0 ? "LAN versus / You command FOB Alder" : "LAN versus / You command FOB Thorn");
            tones.PlayOneShot(confirm,Prefs.Results.Factor);
        }

        void SetRoot(Panel panel)
        {
            if (panel==Panel.Field && Menu!=Panel.Field) Rig.Halt();
            dialogs.Clear();
            Root=panel;
            hud.MenuFocus=0;
            if (panel!=Panel.Field) { LeaveAir(); SetLive(false); }
        }

        void Push(Panel panel)
        {
            Diagnostics.Push(panel);
            dialogs.Push(panel);
            hud.MenuFocus=0;
            SetLive(false);
        }

        void Back()
        {
            Diagnostics.Back(Menu);
            if (Menu==Panel.Updates) Installer.Abort();
            if (Menu==Panel.WhatsNew) hud.SelectNews(0);
            if (Menu==Panel.Lan)
            {
                EndLan();
                return;
            }
            if (Menu==Panel.Setup && Lan.Hosting)
            {
                // An open lobby keeps its guests and the settings they saw.
                if (Lan.Stage==LanStage.Idle) Lan.Browse();
                else
                {
                    district=Lan.Map;
                    Setup=Lan.Rules;
                }
                hud.MenuFocus=0;
            }
            if (Menu == Panel.Field) Cancel();
            else if (dialogs.Count>0)
            {
                dialogs.Pop();
                // A direction first pressed in a menu still belongs to that menu.
                if (!Modal) Rig.Halt();
            }
        }

        void EndLan()
        {
            district=soloMap;
            Setup=soloRules;
            Lan.Dispose();
            if (AtTitle) SetRoot(Panel.Main);
            else Load(Setup,Panel.Main);
        }

        void UpdateLan()
        {
            var stage=Lan.Stage;
            Lan.Poll();
            Lan.Advance(Time.unscaledDeltaTime);
            if (Lan.NeedsBuild)
            {
                district=Lan.Map;
                Setup=Lan.Rules;
                Load(Setup,Panel.Lan);
                return;
            }
            if (Lan.Stage==LanStage.Failed && Menu!=Panel.Lan) SetRoot(Panel.Lan);
            if (Lan.Active)
            {
                if (Menu==Panel.Lan)
                {
                    SetRoot(Panel.Field);
                    BeginBattle();
                }
                Paused=Lan.Paused;
                MatchSpeed=Lan.Speed;
            }
            else if (stage!=Lan.Stage) hud.MenuFocus=0;
        }

        void OnDestroy()
        {
            // Do not start an HTTP request while Unity is tearing down.
            sharing.Dispose();
            Diagnostics?.EndMatch("left");
            Diagnostics?.Dispose();
            Installer?.Abort();
            Updates?.Dispose();
            Lan.Dispose();
            Voices?.Dispose();
            ambience?.Dispose();
            loading?.Dispose();
            video?.Restore();
            View?.Dispose();
            marks?.Dispose();
            Destroy(select);
            Destroy(confirm);
            Destroy(fail);
        }

        void ReleasePointer()
        {
            if (Aiming) View?.ClearArrivals();
            Aiming=aimTrench=rotatingSite=false;
            AimHeading=default;
            Dragging = draggingMap = false;
            hud?.CancelTruckDrag();
            trenchStart=null;
            pressedUnit = -1;
            lastClicked = null;
        }

        void SetLive(bool live)
        {
            if (!live && (Live || focusTransition)) HaltInput();
            Live=live;
        }

        void HaltInput()
        {
            ReleasePointer();
            if (InAir) StopAirMotion();
            plainTab=false;
            Rig?.Halt();
        }

        void BeginNavigation(int person = -1, bool keepMap=false)
        {
            EndVisits();
            if (hud.ResearchOpen) hud.Fold();
            if (!keepMap) hud.LeaveMap();
            ReleasePointer();
            Rig.CancelNavigation();
            following = false;
            SelectedPerson = person;
        }

        void EndVisits()
        {
            beforeReports=null;
            newestAlert=lastAlert=0;
        }

        // The log can gain a line between drawing a row and clicking it.
        // Resolve by serial, never by list position or a unit's live transform.
        void VisitReport(int serial)
        {
            Dispatch newest=default, chosen=default;
            foreach (var item in Game.OwnDesk.Log)
            {
                if (!item.Position.HasValue) continue;
                if (item.Serial==serial) { chosen=item; break; }
                if (!item.Urgent) continue;
                if (newest.Serial==0) newest=item;
                if (serial==0 && (newestAlert!=newest.Serial || item.Serial<lastAlert))
                {
                    chosen=item;
                    break;
                }
            }
            if (serial==0 && chosen.Serial==0) chosen=newest;
            if (chosen.Position is not Vector2 point)
            {
                Notify(serial==0 ? "No alerts with a location yet" : "That report has left the log");
                return;
            }
            var origin=beforeReports ?? (Rig.Focus,Rig.Span);
            BeginNavigation(SelectedPerson);
            beforeReports=origin;
            if (serial==0) { newestAlert=newest.Serial; lastAlert=chosen.Serial; }
            if (hud.Dispatches) hud.Fold();
            Rig.Frame(point);
            Mark(point);
            Training.VisitedReport();
            Notify($"{chosen.Text}  /  {hud.ReportAge(chosen)}  /  Shift+N to return",true);
        }

        // Focus and pause messages only mark a transition. Whether the window has
        // focus is read fresh every frame in Update, so a message that never
        // arrives can't leave the controls switched off while the game is in front.
        void OnApplicationFocus(bool focused)
        {
            BeginFocusTransition();
            // Back to full-rate drawing as early in the frame as Unity tells us.
            if (focused) UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
        }
        void OnApplicationPause(bool paused) => BeginFocusTransition();

        void BeginFocusTransition()
        {
            focusTransition = true;
#if UNITY_WEBGL && !UNITY_EDITOR
            // The browser can suspend drawing on blur, so invalidate immediately.
            ReportWebPanel(null);
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        // Report changes only after Unity has drawn the interactive panel and HUD.
        Panel? webInputPanel, reportedWebPanel;
        void ReportWebPanel(Panel? panel)
        {
            if (panel==reportedWebPanel) return;
            reportedWebPanel=panel;
            Debug.Log(panel.HasValue ? $"Siltline Web: {panel.Value}" : "Siltline Web: Inactive");
        }

        System.Collections.IEnumerator Start()
        {
            var drawn=new WaitForEndOfFrame();
            while (true)
            {
                yield return drawn;
                ReportWebPanel(!focusTransition && loading==null && Menu==webInputPanel ? webInputPanel : null);
            }
        }
#endif

        // The window changed hands. A release that happened in another app
        // never reaches this one, so a key, modifier or button would read as
        // held until pressed again: a stuck Command turns every click into an
        // order, a stuck Option every click into a camera drag.
        void ResetSessionInput(bool focused)
        {
            following=false;
            if (Keyboard.current != null) InputSystem.ResetDevice(Keyboard.current);
            var mouse=Mouse.current;
            if (mouse==null) return;
            if (focused)
            {
                Pointer=mouse.position.ReadValue();
                // Away means we already reset on blur. A down report since then can
                // precede focus by a frame. Resetting it turns held motion into a click.
                if ((Away || mouse.wasUpdatedThisFrame) &&
                    (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed)) return;
            }
            InputSystem.ResetDevice(mouse);
        }

        static bool CommandHeld => Keyboard.current is Keyboard k &&
            (k.ctrlKey.isPressed || k.leftMetaKey.isPressed || k.rightMetaKey.isPressed);

        bool AirShortcut(Keyboard k) => k.yKey.wasPressedThisFrame &&
            (InAir || !k.altKey.isPressed && Game.Own.Offers(Tech.Reaper));

        // Measure the previous Update interval, independent of captureFramerate
        // and the gameplay time caps. Background time never enters percentiles.
        int collections, gapCount, steeringFrames, slowSteering, slowRun, longestRun;
        double previousUpdate, lastNote, focusedMs, gapMs;
        long previousCpu;
        bool inGap, recording;
        internal bool Recording => recording;
        double gpuSum, gpuWorst;
        int gpuSamples;
        readonly List<float> frameTimes = new List<float>(4096);
        // The last five seconds of input and camera, dumped to the log on F8, on
        // unprompted camera motion and on stalls (see FlightRecorder).
        public readonly FlightRecorder Recorder = new FlightRecorder();

        void ResetFrameStats()
        {
            frameTimes.Clear();
            focusedMs = gapMs = 0;
            gapCount = steeringFrames = slowSteering = slowRun = longestRun = 0;
            gpuSum = gpuWorst = 0;
            gpuSamples = 0;
            inGap = false;
        }

        void NoteFrame(bool gap)
        {
            int gc = System.GC.CollectionCount(0);
            double now = Time.realtimeSinceStartupAsDouble;
            // A fresh scene has no previous Update, even in a warm player.
            float wall = previousUpdate>0 ? (float)((now-previousUpdate)*1000) : 0;
            previousUpdate = now;
            Diagnostics.Frame(now,wall,gap,SimulationMs,FieldMs+MarksMs,StepsThisFrame,gc,Voices);
            if (Prefs.Stats.Enabled)
            {
                sampleCount++;
                sampleTime+=wall;
                sampleSimulation+=SimulationMs;
                if (sampleTime>=500)
                {
                    Performance=$"{sampleCount*1000/sampleTime:F0} FPS";
                    if (Prefs.Stats.Value==2)
                        Performance+=$"   {sampleTime/sampleCount:F1} ms   SIM {sampleSimulation/sampleCount:F1} ms";
                    sampleTime=sampleCount=0;
                    sampleSimulation=0;
                }
            }
            if (!recording && !Timings.On) return;
            long cpuNow = Timings.Cpu;
            float cpu = previousCpu != 0 ? (cpuNow-previousCpu)*1e-6f : 0;
            previousCpu = cpuNow;
            if (Timings.On)
            {
                if (!gap) Timings.Add(Timings.Part.Frame,wall);
                Timings.Close(Timings.FirstView,Timings.Part.Counters);
            }
            if (Time.frameCount > 180 && Game != null && gap)
            {
                if (!inGap) ++gapCount;
                gapMs += wall;
                slowRun = 0;
            }
            else if (Time.frameCount > 180 && Game != null)
            {
                focusedMs += wall;
                frameTimes.Add(wall);
                if (steering) ++steeringFrames;
                if (steering && wall > 25)
                {
                    ++slowSteering;
                    longestRun = Mathf.Max(longestRun, ++slowRun);
                }
                else slowRun = 0;
                double gpu = -1;
                // The recorder captures frame timings once a frame.
                if ((Time.frameCount%15 == 0 || wall > 30) && Recorder.Gpu >= 0)
                {
                    gpu = Recorder.Gpu;
                    gpuSum += gpu;
                    ++gpuSamples;
                    gpuWorst = System.Math.Max(gpuWorst,gpu);
                }
                if (wall > 30 && now-lastNote >= 2)
                {
                    lastNote = now;
                    int people = 0;
                    foreach (var g in Game.OwnGroups) people += g.Reports.Length;
                    Debug.Log($"Slow frame {Time.frameCount}: {wall:F0} ms ({cpu:F0} ms main-thread CPU) at {Game.Seconds:F0} s" +
                        (steering ? " (steering)" : "") +
                        $"; last frame sim {SimulationMs:F1} ms ({StepsThisFrame} ticks), field {FieldMs:F1}, marks {MarksMs:F1}, " +
                        $"hud {hud.BuildMs:F1}, gpu {gpu:F1}, collections {gc-collections}; span {Rig.Span:F0} m" +
                        $"{(Following ? ", following" : "")}, {MatchSpeed}x, {Game.OwnGroups.Count} units, {people} people, focused {Application.isFocused}");
                }
                if (focusedMs >= 30000)
                {
                    frameTimes.Sort();
                    int n = frameTimes.Count, over = 0;
                    foreach (float t in frameTimes) if (t > 25) ++over;
                    Debug.Log($"Frames over 30 s: {n}, p50 {frameTimes[n/2]:F1} ms, p95 {frameTimes[n*95/100]:F1}, p99 {frameTimes[n*99/100]:F1}, " +
                        $"max {frameTimes[n-1]:F0}, {over} over 25 ms; gpu mean {(gpuSamples > 0 ? gpuSum/gpuSamples : 0):F1} ms, worst {gpuWorst:F1}; " +
                        $"steering {slowSteering}/{steeringFrames} over 25 ms, longest run {longestRun}; " +
                        $"excluded {gapCount} focus gaps ({gapMs:F0} ms); at {Game.Seconds:F0} s, {MatchSpeed}x");
                    if (Timings.On)
                    {
                        Debug.Log("Timings simulation per tick: "+Timings.Report(Timings.Part.Tick,Timings.Part.Routes));
                        Debug.Log("Timings view per frame: "+Timings.Report(Timings.FirstView,Timings.Part.Counters));
                        Timings.Reset();
                    }
                    ResetFrameStats();
                }
            }
            inGap = gap;
            collections = gc;
        }

        void Update()
        {
            // A Mac starting behind another window initially runs at 15 fps.
            // Restore the chosen rate as soon as focused, including during load.
            Pace();
            bool arriving=loading!=null;
            if (arriving)
            {
                hud.SetVerticesDirty();
                if (loading.MoveNext()) return;
                loading.Dispose();
                loading=null;
                if (Lan.NeedsBuild) Lan.Loaded(Game);
                else if (Menu==Panel.Field) BeginBattle();
            }
            sentRequest=false;
            var before=Menu;
            int beforeLan=Lan.MenuRevision;
            var beforeAir=(InAir,Mode==Tool.AirStation);
            bool picking=Mode==Tool.ForceTarget;
            int beforeNetwork=Game.Ticks;
            int beforeSelection=selectionRevision;
            if (Lan.Stage!=LanStage.Idle)
            {
                UpdateLan();
                if (loading!=null) return;
                if (Game.Ticks!=beforeNetwork) RefreshSelection();
                // A reply can replace the entire view before input. Discard
                // presses aimed at the old controls on this frame.
                if (InAir || airRequest!=null || Mode==Tool.AirStation) SyncAir();
            }
            if (targetRequest!=null && !TargetPending)
            {
                var state=targetRequest.State;
                targetRequest=null;
                if (state==LanOrderState.Applied) Cancel();
                else if (state!=LanOrderState.Cleared) PriorityMessage=true;
                if (state!=LanOrderState.Cleared) OrderSound(state==LanOrderState.Applied);
            }
            video.UpdateScale();
            if (recording && (Time.frameCount==120 || Time.frameCount==600))
                Debug.Log($"Siltline rendering: frame {Time.frameCount}, focused={Application.isFocused}");
            bool focused = FocusOverride ?? (Application.isFocused || Application.isBatchMode);
            if (focused != hadFocus)
            {
                hadFocus = focused;
                if (!focused && !Modal && !Lan.Active && Prefs.FocusPause.Enabled) Paused=true;
                BeginFocusTransition();
                if (recording) Debug.Log($"Siltline focus: {(focused ? "back" : "lost")} at {Time.realtimeSinceStartup:F1} s");
            }
            if (focusTransition) ResetSessionInput(focused);
            // Behind another app the window keeps drawing (runInBackground), so
            // it never looks hung. Only rendering is throttled: vsync
            // and the frame cap stay as MacFramePacing set them, since switching
            // those costs a hitch. The first focused frame draws at full rate.
            Away = !focused;
            int interval = focused ? 1 : BackgroundInterval();
            if (UnityEngine.Rendering.OnDemandRendering.renderFrameInterval != interval)
                UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = interval;
            // The pointer and keys still belong to the previous screen on a LAN transition.
            bool acceptInput = !arriving && Menu==before && focused && !focusTransition &&
                (Root!=Panel.Field || Game.Winner==0) &&
                (before!=Panel.Lan || beforeLan==Lan.MenuRevision) &&
                picking==(Mode==Tool.ForceTarget) && beforeAir==(InAir,Mode==Tool.AirStation) && beforeSelection==selectionRevision;
            // Acknowledge the last focused layout before Back can close it.
            if (acceptInput && Menu==Panel.WhatsNew && Updates.NewsPending && hud.HasPanelControl(Action.NewsTopic,0))
                Updates.MarkNewsSeen();
            if (acceptInput && Menu==Panel.Updates && Updates.OfferPending && hud.HasPanelControl(Action.GetUpdate,(int)Updates.State))
                Updates.MarkOfferSeen();
            var keyboard=Keyboard.current;
            // Command, Control or Option with Tab hands the window to a switcher:
            // stop every gesture on the press. Only the press counts: a Tab whose
            // release went to another app must not switch the controls off later
            // whenever a modifier (Option for a camera drag) is held.
            if (acceptInput && keyboard!=null && keyboard.tabKey.wasPressedThisFrame &&
                (CommandHeld || keyboard.altKey.isPressed))
            {
                // A direction pressed in this same input event must not be
                // treated as a fresh press by the camera after HaltInput.
                acceptInput=false;
                following=false;
            }
            if (!acceptInput || keyboard==null || CommandHeld) plainTab=false;
            bool wasModal = Modal;
            SetLive(acceptInput && !wasModal);
            NoteFrame(!acceptInput);
            if (keyboard!=null && keyboard.f8Key.wasPressedThisFrame) Diagnostics.Mark();
            steering = false;
            // Discard the window switch interval; bound catch-up even at 4x.
            float dt = arriving || focusTransition ? 0 : Mathf.Min(Time.deltaTime, .05f);
            bool resumed = focusTransition;
            focusTransition = false;
            if (toastTime > 0 && (toastTime -= dt) <= 0) Message = null;
            Pulse = Mathf.Max(0, Pulse - dt);
            var mouse = Mouse.current;
            if (acceptInput && mouse != null) Pointer = mouse.position.ReadValue();
            if (Boxing) boxStarted=true;
            // A release and another press can arrive together, even when a shortcut consumes this frame.
            if (Aiming && (mouse==null || mouse.rightButton.wasPressedThisFrame ||
                !mouse.rightButton.isPressed && !mouse.rightButton.wasReleasedThisFrame))
                ReleasePointer();
            if ((Dragging || draggingMap) && (mouse == null ||
                (!mouse.leftButton.isPressed && !mouse.leftButton.wasReleasedThisFrame)))
                ReleasePointer();
            var hit = hud.Hit(Pointer,out bool fieldLabel);
            bool unitCard=hud.HitUnitCard;
            bool currentLayout=hud.BeginPointerFrame(Aiming || Dragging || draggingMap || Rig.Grabbing || airDragging || draggedMixer!=null);
            if (!currentLayout)
            {
                ReleasePointer();
                hit=(Action.Block,0);
                fieldLabel=false;
            }
            OverHud = hit.action != Action.Ground;
            bool overPanel=OverHud && !fieldLabel;
            // While placing a building, Q and E turn it instead of the camera.
            Rig.SpinLocked = Mode == Tool.Build && !Plan.Line;
            bool readKeys=acceptInput && keyboard!=null && (wasModal || !CommandHeld);
            var drawers=readKeys && !wasModal && !InAir ?
                new DrawerKeys(keyboard,Rig.SpinLocked,Game.Own.FreeTowns) : default;
            // While riding along with someone, the wheel zooms on them, not on the cursor.
            Rig.ZoomOnFocus = Following || Prefs.Anchor.Enabled;
            // Give the menu its opening frame, including a drag or wheel sample
            // delivered with the shortcut, before steering can consume it.
            bool interrupt=keyboard!=null && !CommandHeld &&
                (keyboard.f1Key.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame || Live && AirShortcut(keyboard));
            if (Live && !interrupt)
            {
                // Field steering already caps stalls at 50 ms. A second cap
                // at 33 ms slowed down the controls whenever frames ran long.
                float navigationTime=hud.SupplyOpen ? Mathf.Min(dt,1f/30) : dt;
                // Hits still describe the previous draw. Let the camera classify a
                // covered scroll as panel input without moving the field underneath.
                bool covered=drawers.Chart || drawers.Research ||
                    (drawers.Recruit || drawers.Build || drawers.Aid) && hud.OverDrawer(Pointer) ||
                    drawers.Traffic && hud.OverRadio(Pointer);
                if (covered && Rig.Grabbing) Rig.CancelNavigation();
                bool blockPointer=hud.SupplyOpen ?
                    draggingMap || hit.action is not (Action.Map or Action.SupplySite or Action.SupplyUnit) || !hud.OverChart(Pointer) :
                    overPanel;
                var navigation=Rig.Update(navigationTime,covered || blockPointer,draggingMap || Dragging || Aiming,hud.SupplyOpen || InAir);
                if (InAir) SteerAir(navigation,navigationTime,overPanel);
                if (hud.SupplyOpen && !draggingMap) hud.SteerSupply(navigation,navigationTime);
                if (Rig.Steered && draggingMap) ReleasePointer();
                steering = Rig.Steered || draggingMap;
                if (Rig.Steered) following = false;
            }
            else
            {
                if (Live && interrupt) Rig.ReadWheel(mouse,dt,overPanel:true);
                if (Root==Panel.Field && !InAir && !hud.SupplyOpen) Rig.RefitField();
            }
            WorldMouse = currentLayout ? Rig.Intersect(Pointer) : Rig.Focus;
            bool selecting = !wasModal && !InAir && Mode == Tool.Select;
            HoveredMember=-1;
            Hovered = !selecting ? null :
                fieldLabel && hit.action == Action.Unit ? Game.OwnGroups[hit.value] : OverHud ? null : Pick(Pointer);
            Conversion=Mode==Tool.Build && Plan.Adaptable && !OverHud && !wasModal ? StructureUnder(Dragging?DragStart:Pointer) : null;
            if (Conversion!=null && !Conversion.CanAdapt) Conversion=null;
            HoveredWork = selecting && !OverHud ? Game.WorkAt(WorldMouse) : null;
            bool inspectBuilding=!wasModal && !InAir && Mode is Tool.Select or Tool.ForceTarget;
            HoveredStructure = !inspectBuilding ? null :
                hit.action == Action.Structure ? Game.Structures[hit.value] :
                OverHud ? null : StructureUnder(Pointer) ?? HoveredWork?.Building;
            // A roof or label may project outside the job's ground footprint.
            if (selecting && HoveredStructure != null && HoveredWork?.Building != HoveredStructure)
            {
                HoveredWork = null;
                foreach (var job in Game.WorksInProgress)
                    if (job.Building == HoveredStructure) { HoveredWork = job; break; }
            }
            var display=(InAir,Minimal);
            var controls=(hud.OpenPanel,hud.Tab,hud.UnitDetails,Prefs.Page,GuidePage,Mode,Linking,House,First);
            int drawnSelection=selectionRevision;
            var inspection=(SelectedPerson,Following);
            bool pauseRequested=false;
            if (readKeys) KeyboardOrders(keyboard,drawers,ref pauseRequested);
            Settle();
            ValidateOrderTool();
            if (!InAir && !Modal && First!=null && Game.Map.Cuts.Count!=0 && !OverHud &&
                (Mode==Tool.Occupy || aimTrench || Mode==Tool.Select && !Dragging && !Aiming &&
                 HoveredStructure==null && HoveredWork==null && BoardTarget(hit)==null))
                PreviewOccupation(aimTrench ? AimPoint : WorldMouse);
            else if (TrenchNeeded!=0)
            {
                TrenchNeeded=0;
                TrenchPlaces.Clear();
                trenchSelection.Clear();
            }
            // Escape and Y can interrupt steering without changing the field clock or menu.
            bool fixedPress=!InAir && !Modal && hit.action is (Action.Pause or Action.Speed or Action.Menu) &&
                mouse!=null && mouse.leftButton.wasPressedThisFrame && !mouse.rightButton.wasPressedThisFrame;
            bool sameControls=!interrupt && (!overPanel || drawnSelection==selectionRevision) &&
                (!unitCard || inspection==(SelectedPerson,Following)) &&
                controls==(hud.OpenPanel,hud.Tab,hud.UnitDetails,Prefs.Page,GuidePage,Mode,Linking,House,First);
            if (acceptInput && currentLayout && mouse!=null && Menu==before && Modal==wasModal &&
                display==(InAir,Minimal) && (sameControls || fixedPress))
            {
                // AimMove would consume this press just to cancel the aim.
                if (Aiming && fixedPress) ReleasePointer();
                MouseOrders(mouse,hit,fieldLabel,ref pauseRequested);
            }
            else draggedMixer=null;
            // Let Back cancel before claiming a helper that became ready this frame.
            Installer.Tick(Updates,Menu==Panel.Main || Menu==Panel.Updates);
            if (focused && Menu==Panel.Main)
            {
                if (Installer.Error!=null) Act(Action.Updates);
                else if (Updates.NewsPending) Act(Action.WhatsNew);
            }
            // Space and a click on the same displayed button mean one toggle.
            if (pauseRequested) Act(Action.Pause);
            // Recorded before the loading screen returns early, so a long frame
            // while the field is being prepared is caught too.
            if (recording) Recorder.Record(Rig, focused, Live, Following, Modal, resumed, arriving);
            if (loading!=null) return;

            PreviewRoute=null;
            PreviewLength=0;
            AccessLength=0;
            if (Mode==Tool.Rally) Invalid=Game.Map.PassableGoal(WorldMouse,Travel.Foot)?null:"Choose land for the rally point";
            else if (Mode==Tool.AirStation) Invalid=OverHud ? null : Game.AirStationError(Game.Own,WorldMouse);
            else if (Mode!=Tool.Build) Invalid=null;
            else if (Conversion!=null) Invalid=Game.AdaptError(Conversion,Construction);
            else if (!Plan.Line)
            {
                if (OverHud) Invalid=null;
                else PreviewSite();
            }
            else if (Construction==Works.Trench ? !OverHud : Dragging) PreviewLine();
            else Invalid=OverHud ? null : Game.BuildError(Construction) ?? Game.GroundAt(Construction,WorldMouse);
            if (Mode==Tool.Build || searchIndex!=0) SuggestPlot();
            Builder = Mode==Tool.Build && !OverHud ?
                BestBuilder(Plan) ?? Game.Worker(Construction,PreviewRoute?[0] ?? BuildPoint) : null;

            // A local menu never freezes the other commander. The guest
            // consumes only clock frames committed by the host.
            bool stopped=Paused || (Lan.Active ? Lan.Behind || Game.Winner!=0 : !focused || Modal);
            bool receiving=Lan.Active && Lan.Guest;
            float elapsed=stopped ? 0 : dt*MatchSpeed;
            long started=Timings.Cpu;
            StepsThisFrame=0;
            if (receiving)
            {
                StepsThisFrame=Game.Ticks-beforeNetwork;
                remainder=Mathf.Clamp(remainder+elapsed-StepsThisFrame*Skirmish.Step,0,Skirmish.Step);
                SetPhase(Game.Seconds+remainder);
            }
            else
            {
                SetPhase(Phase+elapsed);
                remainder+=elapsed;
            }
            while (!receiving && remainder >= Skirmish.Step && Game.Winner == 0)
            {
                Game.Tick();
                remainder -= Skirmish.Step;
                ++StepsThisFrame;
            }
            Lan.Publish();
            if (InAir) SyncAir();
            else if (!Modal && Game.Own.Air.OnStation(Game.Ticks) && beforeNetwork<Game.Own.Air.Arrival)
                Notify("Reaper Drone on station   /   Y to view",true);
            Training.Update();
            if (Game.Winner!=0 && Root==Panel.Field)
            {
                bool won=Game.Winner==Game.Viewer;
                Training.End(victory:won);
                Diagnostics.EndMatch(won?"won":"lost");
                Cancel();
                SetRoot(Panel.Report);
                remainder = 0;
                tones.PlayOneShot(won ? confirm : fail,Prefs.Results.Factor);
            }
            SimulationMs = Elapsed(ref started);
            Timings.Add(Timings.Part.Simulation,SimulationMs);
            RefreshSelection();
            if (Hovered?.Riding!=null) Hovered=null;
            if (House!=null && (House.Collapsed || Modal || Minimal || Mode!=Tool.Select || First==null && !House.CanAdapt))
                House=null;
            // A replacement takes the slot, but the old member's local view lasts until the new roll call.
            if (!InspectionCurrent) SelectedPerson=-1;
            // A lost rider stops the camera without dismissing the player's current panel.
            if (following && (SelectedPerson<0 || !First.Reports[SelectedPerson].CanFollow))
            {
                following=false;
                Rig.CancelNavigation();
            }
            Picture.Clear();
            if (SelectedPerson < 0)
            {
                if (!View.RevealEnemies)
                    foreach (var pair in Game.OwnDesk.Contacts) Picture.Add(pair.Key,pair.Value);
            }
            else
            {
                var person = First.Reports[SelectedPerson];
                if (!View.RevealEnemies)
                {
                    Remember(person.Shared);
                    Remember(person.Direct);
                }
                if (!InAir && following && Live && First.Id < View.VisibleGroups) Rig.Follow(View.Member(First,SelectedPerson).Ground());
            }
            Rig.Watch(Time.unscaledDeltaTime, Live && !InAir, overPanel);
            Rig.Settle(Time.deltaTime);
            OpenRoofs.Clear();
            if (House!=null) OpenRoofs.Add(House.Id);
            if (HoveredStructure != null) OpenRoofs.Add(HoveredStructure.Id);
            foreach (var g in Selection)
            {
                if (g.Garrison >= 0) OpenRoofs.Add(g.Garrison);
                if (g.Target >= 0 && g.ActiveOrder) OpenRoofs.Add(g.Target);
            }
            if (InAir)
            {
                OpenRoofs.Clear();
                AirShot();
            }
            else if (!hud.SupplyOpen) Rig.EndSurveyShot();
            if (AtTitle)
            {
                if (MenuMotion) MenuTime+=Mathf.Min(.05f,Time.unscaledDeltaTime);
                Rig.TitleShot(MenuTime);
            }
            // The last tick can open the results panel. Prime the field ear
            // before any of the view's contact offers, including the late pass.
            stopped|=Modal;
            AudioListener.pause=stopped;
            ambience.Update(Game,Rig,Phase,stopped,Muted || AudioListener.volume<=0,Fast,View.Effects);
            if (!InAir && hud.SupplyOpen && !Modal) hud.PrepareSupplyShot(remainder/Skirmish.Step);
            View.Display(Rig.Lens,elapsed,Phase,remainder/Skirmish.Step,Picture,OpenRoofs,owner:this);
            long speechStart=Timings.Now;
            Voices.Update(stopped);
            Timings.Lap(Timings.Part.Speech,speechStart);
            View.Ghost(Mode == Tool.Build && Conversion==null && !OverHud && !Modal ? Plan : null,BuildPoint,PreviewRoute,BuildYaw,Invalid == null);
            if (Aiming)
            {
                if (aimTrench || AimHeading==Vector2.zero) View.ClearArrivals();
                else View.ShowArrivals(this);
            }
            earlyFieldMs=Elapsed(ref started);
            marks.Render();
            MarksMs=Elapsed(ref started);
            Timings.Add(Timings.Part.Marks,MarksMs);
            hud.RequestDraw();
#if UNITY_WEBGL && !UNITY_EDITOR
            // Input on a frame that changed screens belonged to the old panel.
            webInputPanel=acceptInput ? before : null;
#endif
        }

        double earlyFieldMs;
        // Resolve both visual and audible departures from the final pose.
        internal void RenderDepartures()
        {
            float fraction=remainder/Skirmish.Step;
            View.RenderEffects(Rig.Lens,Phase,fraction,OpenRoofs);
            if (!InAir) Rig.Shake(View.Jolt);
            long audioStart=Timings.Now;
            sounds.Listen(Rig,MatchSpeed,fraction,View.Burning);
            Timings.Lap(Timings.Part.FieldAudio,audioStart);
        }

        // Charge the complete late pass once, excluding the gap after Update.
        internal void FinishFrame(long lateStart)
        {
            FieldMs=earlyFieldMs+Elapsed(ref lateStart);
            Timings.Add(Timings.Part.Display,FieldMs);
            Timings.Add(Timings.Part.View,FieldMs+MarksMs);
        }

        // Aim for 12 fps while away. Unity retires temporary render jobs
        // on a drawn frame and their allocations may live for four updates.
        static int BackgroundInterval()
        {
            double rate = QualitySettings.vSyncCount > 0 ? Screen.currentResolution.refreshRateRatio.value/QualitySettings.vSyncCount :
                Application.targetFrameRate > 0 ? Application.targetFrameRate : 120;
            return Mathf.Clamp(Mathf.RoundToInt((float)(rate/12)),1,4);
        }

        internal static double Elapsed(ref long since)
        {
            // Main-thread CPU time: waits for the GPU or another process don't count.
            long now = Timings.Cpu;
            double ms = (now-since)*1e-6;
            since = now;
            return ms;
        }

        void Remember(Sighting? message)
        {
            if (!message.HasValue || Game.Ticks-message.Value.At >= CommandPost.Expiry) return;
            var report = message.Value;
            if (Game.OwnDesk.Surrendered(report.Key)) return;
            if (!Picture.TryGetValue(report.Key,out var old) || old.At <= report.At)
                Picture[report.Key] = report;
        }

        void Notify(string text) => Notify(text,false);

        void Notify(string text,bool priority)
        {
            Message=sentRequest && !priority ? "Order sent to host" : text;
            PriorityMessage=priority;
            toastTime = Prefs.Notices.Value;
        }

        void Result(string error, string success, bool priority=false)
        {
            Diagnostics.Result(error);
            Notify(error ?? success,priority && !sentRequest);
            OrderSound(error == null);
        }

        internal Receipt Order(BattleOrder order)
        {
            bool staffing=order.Kind is Request.Watch or Request.Medic;
            if (staffing && hud.StationPending) return new Receipt { Error=FieldHud.WaitingForHost };
            trenchSelection.Clear();
            var result=Lan.Active ? Lan.Submit(order) : order.Apply(Game);
            Diagnostics.Order(order.Kind,result.Error);
            if (result.Pending)
            {
                sentRequest=true;
                if (staffing || hud.Station!=null && order.Kind is (Request.Base or Request.Recruit or Request.Fleet or
                    Request.Refund or Request.PostTeam or Request.Priority or Request.Deliver))
                    hud.StationRequest=Lan.LastSubmission;
            }
            else if (result.Ok && Training.Active) Training.Accepted(in order);
            return result;
        }

        static bool BoardingCandidate(Group g) => g.Stats.Human && g.Ready && g.Riding==null;

        internal Group BoardTarget((Action action,int value) hit,bool hint=false)
        {
            if (Mode!=Tool.Select || Dragging || draggingMap || Aiming || House!=null || hud.SupplyOpen || Rig.Grabbing ||
                Keyboard.current is Keyboard k && (k.shiftKey.isPressed || k.altKey.isPressed)) return null;
            var vehicle=hit.action is (Action.Group or Action.Unit) && (uint)hit.value<Game.OwnGroups.Count
                ? Game.OwnGroups[hit.value] : hit.action==Action.Ground ? Hovered : null;
            return vehicle!=null && !vehicle.Stats.Human && (hint || vehicle.Stats.Seats>0) &&
                Selection.Exists(g=>BoardingCandidate(g)) ? vehicle : null;
        }

        internal (int sent,int total,string error) BoardSquads(Group vehicle,bool issue)
        {
            // Reserve in selection order even when guest orders haven't reached the host.
            int free=vehicle.Stats.Seats-Game.SeatsUsed(vehicle)-Game.SeatsReserved(vehicle);
            int sent=0,total=0;
            string failure=null;
            foreach (var squad in Selection)
            {
                if (!BoardingCandidate(squad)) continue;
                ++total;
                string error=Game.BoardError(squad,vehicle);
                if (error==null && squad.Present>free) error="Not enough seats for the whole squad";
                if (error==null && issue) error=Order(new(Request.Board,squad){Target=vehicle}).Error;
                if (error!=null) { failure??=error; continue; }
                free-=squad.Present;
                ++sent;
            }
            return (sent,total,failure);
        }

        void Unload()
        {
            int sent=0;
            string failure=null;
            Group carrier=null;
            foreach (var vehicle in Selection)
            {
                if (vehicle.Stats.Seats<=0 || Game.SeatsUsed(vehicle)==0) continue;
                var result=Order(new(Request.Unload,vehicle));
                if (!result.Ok) { failure??=result.Error; continue; }
                carrier=vehicle;
                ++sent;
            }
            if (sent==0) { Result(failure ?? "Select a vehicle carrying troops",null,priority:true); return; }
            string status=sent>1 ? $"{sent} vehicles ordered to unload" :
                Game.SeatsUsed(carrier)==0 ? $"{carrier.Call}  /  Passengers unloaded" :
                carrier.EnRoute ? $"{carrier.Call}  /  Stopping to unload" : $"{carrier.Call}  /  Unloading passengers";
            Result(null,failure==null ? status : $"{status}  /  {failure}",priority:true);
        }

        void OrderSupply(Site site,Group group,Group selected=null)
        {
            bool manage=selected==null && Game.Serving(site,group)!=null;
            if (!manage)
            {
                var receipt=Order(new(Request.Deliver,selected){Site=site,Target=group});
                if (receipt.Pending) { Notify("Order sent to host"); return; }
                var route=receipt.Line;
                string error=receipt.Error;
                if (error==null)
                {
                    Result(null,$"{route.Truck.Call} / {route.Status} / {route.Source.Name} to {site?.Name??group.Call}");
                    return;
                }
                Result(error,null);
                if (selected!=null) return;
            }
            Act(Action.MapLayer,(int)MapLayer.Supply);
            hud.SuggestDelivery(site,group);
        }

        // Read once before steering, dispatch in the usual order around number keys.
        readonly struct DrawerKeys
        {
            public readonly bool Rotate,Recruit,Chart,Research,Unload,Aid,Build,Traffic;

            public DrawerKeys(Keyboard k,bool placing,bool freeTowns)
            {
                bool r=k.rKey.wasPressedThisFrame;
                Rotate=r && placing;
                Recruit=r && !placing;
                Chart=k.mKey.wasPressedThisFrame;
                Unload=k.uKey.wasPressedThisFrame && k.shiftKey.isPressed;
                Research=k.uKey.wasPressedThisFrame && !Unload;
                Aid=freeTowns && k.kKey.wasPressedThisFrame;
                Build=k.zKey.wasPressedThisFrame;
                Traffic=k.lKey.wasPressedThisFrame;
            }
        }

        void KeyboardOrders(Keyboard k,DrawerKeys drawers,ref bool pauseRequested)
        {
            if (Modal)
            {
                bool enter=k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame;
                if (k.escapeKey.wasPressedThisFrame || (Menu == Panel.Guide && k.f1Key.wasPressedThisFrame)) Back();
                else if (Menu==Panel.Guide)
                {
                    if (k.leftArrowKey.wasPressedThisFrame) Act(Action.GuidePage,(GuidePage+2)%3);
                    else if (k.rightArrowKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame)
                        Act(Action.GuidePage,(GuidePage+1)%3);
                }
                else if (Menu==Panel.Lan)
                {
                    if (Lan.Edit(k)) hud.FocusLanAddress();
                    if (k.f5Key.wasPressedThisFrame && Lan.Stage==LanStage.Browse) Act(Action.LanScan);
                    else if (k.upArrowKey.wasPressedThisFrame) hud.NavigateMenu(-1);
                    else if (k.downArrowKey.wasPressedThisFrame) hud.NavigateMenu(1);
                    else if (enter) hud.NavigateMenu(0);
                }
                else if (Menu==Panel.WhatsNew)
                {
                    if (enter) Back();
                    else if (k.upArrowKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) hud.MoveNews(-1);
                    else if (k.downArrowKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) hud.MoveNews(1);
                }
                else if (Menu==Panel.Updates)
                {
                    if (k.nKey.wasPressedThisFrame) Act(Action.WhatsNew);
                    else if (enter && Updates.State!=DesktopUpdate.Phase.Downloading &&
                        hud.HasPanelControl(Action.GetUpdate,(int)Updates.State))
                        Act(Action.GetUpdate,(int)Updates.State);
                }
                else if (Menu is Panel.Main or Panel.Pause)
                {
                    if (Menu==Panel.Main && (k.rightArrowKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame))
                        hud.NavigatePlayMode();
                    else if (k.f1Key.wasPressedThisFrame) Act(Action.Guide);
                    else if (k.upArrowKey.wasPressedThisFrame) hud.NavigateMenu(-1);
                    else if (k.downArrowKey.wasPressedThisFrame) hud.NavigateMenu(1);
                    else if (enter) hud.NavigateMenu(0);
                }
                else if (Menu==Panel.Options)
                {
                    int step=(k.downArrowKey.wasPressedThisFrame?1:0)-(k.upArrowKey.wasPressedThisFrame?1:0);
                    if (step!=0) Act(Action.SettingsPage,(Prefs.Page+step+Prefs.Pages.Length)%Prefs.Pages.Length);
                }
                else if (enter)
                {
                    if (Menu == Panel.Setup) Act(Action.Deploy);
                    else if (Menu == Panel.Report) Act(Lan.Active ? Action.Main : Action.Confirm);
                }
                return;
            }
            if (InAir)
            {
                ClockKeys(k,ref pauseRequested);
                AirKeys(k);
                return;
            }
            if (AirShortcut(k))
            {
                if (Rig.Grabbing) Rig.CancelNavigation();
                ToggleAir();
                return;
            }
            if (k.escapeKey.wasPressedThisFrame)
            {
                if (Aiming || draggingMap && hud.SupplyOpen) { ReleasePointer(); return; }
                if (House!=null) { House=null; return; }
                // Back out of the active interaction before clearing its selection.
                if (Mode!=Tool.Select || Dragging || draggingMap) { Cancel(); return; }
                if (hud.BackFromSupply() || hud.BackFromResearch()) return;
                if (hud.OpenPanel!=Action.Ground) { hud.Fold(); return; }
                if (SelectedPerson>=0) { BeginNavigation(); return; }
                if (hud.UnitDetails) { hud.ToggleUnit(); return; }
                if (First != null)
                {
                    HaltInput();
                    following=false; SelectedPerson=-1;
                    Cancel();
                    Selection.Clear();
                    Minimal = false;
                    return;
                }
                if (Rig.Grabbing) { HaltInput(); return; }
                if (Minimal) { Minimal = false; return; }
                Act(Action.Menu);
                return;
            }
            if (Linking && k.backspaceKey.wasPressedThisFrame)
            {
                // Drop the anchor and any held bend without leaving the tool.
                ReleasePointer();
                return;
            }
            if (k.f1Key.wasPressedThisFrame) { Act(Action.Guide); return; }
            if (k.f2Key.wasPressedThisFrame)
            {
                ReleasePointer();
                Minimal=!Minimal;
                if (Minimal) hud.Fold();
                return;
            }
            if (drawers.Rotate) held=BuildYaw+90;
            else if (drawers.Recruit) Act(Action.Recruit);
            // Number keys belong to the visible order cards, then to the roster.
            for (int i = 0; i < 9; ++i)
            {
                if (!k[Key.Digit1 + i].wasPressedThisFrame) continue;
                if (hud.Keys) hud.Press(i);
                else SelectNumber(i);
            }
            if (hud.Keys && k[Key.Digit0].wasPressedThisFrame) hud.Press(9);
            ClockKeys(k,ref pauseRequested);
            if (k.nKey.wasPressedThisFrame && !k.altKey.isPressed && CanVisit)
            {
                Act(k.shiftKey.isPressed ? Action.ReturnView : Action.NextAlert);
                return;
            }
            // Commit only on a matching unmodified release. A focus switch,
            // modifier or menu between press and release cancels the gesture.
            if (k.altKey.isPressed || k.shiftKey.isPressed) plainTab=false;
            else if (k.tabKey.wasPressedThisFrame) plainTab=true;
            if (k.tabKey.wasReleasedThisFrame)
            {
                if (plainTab) Act(Action.All);
                plainTab=false;
            }
            if (k.pKey.wasPressedThisFrame)
            {
                Act(k.shiftKey.isPressed ? Action.FireAtWill : Action.ForceTarget);
                return;
            }
            if (k.slashKey.wasPressedThisFrame) { Act(Action.HoldFire); return; }
            if (k.fKey.wasPressedThisFrame) Act(Action.Frame);
            if (Mode==Tool.Select)
            {
                if (drawers.Unload && !hud.SupplyOpen && !hud.ResearchOpen) Act(Action.Unload);
                if (k.cKey.wasPressedThisFrame) Act(Action.Regroup);
                if (k.jKey.wasPressedThisFrame) Act(Action.LocateStray);
                if (k.vKey.wasPressedThisFrame && !hud.ExpandedMap && !Dragging)
                {
                    var house=HoveredStructure;
                    if (house==null && First!=null && First.Garrison>=0)
                        house=Game.Structures[First.Garrison];
                    if (house!=null && house.TwoStorey && !house.Collapsed)
                        View.SwitchFloor(house);
                }
            }
            if (k.xKey.wasPressedThisFrame) Act(Action.Halt);
            if (k.tKey.wasPressedThisFrame) Act(Action.Blueprint,(int)Works.Trench);
            if (k.bKey.wasPressedThisFrame) Act(Action.Blueprint,(int)Works.ForwardBase);
            if (k.hKey.wasPressedThisFrame) Act(Action.Blueprint,(int)Works.Clinic);
            if (k.gKey.wasPressedThisFrame) Act(Action.Rally);
            if (k.oKey.wasPressedThisFrame) Act(Action.Enemy);
            if (Mode == Tool.Build && !Plan.Line)
            {
                int turn=(k.eKey.isPressed?1:0)-(k.qKey.isPressed?1:0);
                if (turn!=0) held=BuildYaw+turn*75*Mathf.Min(Time.unscaledDeltaTime,.05f);
            }
            if ((k.deleteKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame) && HoveredWork != null)
                Order(new(Request.CancelWork){Ticket=HoveredWork.Ticket});
            if (k.homeKey.wasPressedThisFrame) Act(Action.LocateBase);
            if (k.backquoteKey.wasPressedThisFrame) Act(Action.Overview);
            if (drawers.Chart) Act(Action.Chart);
            if (drawers.Research) Act(Action.Research);
            if (drawers.Aid) Act(Action.Aid);
            if (drawers.Build) Act(Action.Build);
            if (drawers.Traffic) Act(Action.Traffic);
            if (k.iKey.wasPressedThisFrame && First != null && InspectionCurrent)
            {
                bool inspected=!Following && SelectedPerson>=0 && First.Reports[SelectedPerson].CanFollow;
                Act(Action.Inspect,inspected ? SelectedPerson : First.FollowSlot(Following ? SelectedPerson : -1));
            }
        }

        void ClockKeys(Keyboard k,ref bool pauseRequested)
        {
            if (k.spaceKey.wasPressedThisFrame) pauseRequested=true;
            if (k.periodKey.wasPressedThisFrame) Act(Action.Speed);
            else if (!k.altKey.isPressed && !k.shiftKey.isPressed)
            {
                int delta=(k.rightBracketKey.wasPressedThisFrame?1:0)-(k.leftBracketKey.wasPressedThisFrame?1:0);
                if (delta!=0) Act(Action.Speed,SpeedChoice(Mathf.Clamp(SpeedStep+delta,0,MaxSpeed)));
            }
        }

        void AimMove(Mouse mouse)
        {
            if (Rig.Grabbing || mouse.leftButton.wasPressedThisFrame || Mode!=Tool.Select ||
                First==null || Game.Winner!=0 || Modal) { ReleasePointer(); return; }
            if (OverHud)
            {
                AimHeading=default;
                if (!mouse.rightButton.isPressed) ReleasePointer();
                return;
            }
            float threshold=Mathf.Max(7,Prefs.Drag.Value);
            AimHeading=(Pointer-aimPress).sqrMagnitude>threshold*threshold ?
                (WorldMouse-AimPoint).normalized : default;
            if (mouse.rightButton.isPressed) return;
            if (mouse.rightButton.wasReleasedThisFrame)
            {
                if (aimTrench) TakeTrench(aimRun,AimHeading);
                else Issue(AimPoint,aimRun,AimHeading);
            }
            ReleasePointer();
        }

        void MouseOrders(Mouse mouse, (Action action, int value) hit, bool fieldLabel, ref bool pauseRequested)
        {
            if (Aiming) { AimMove(mouse); return; }
            if (Modal)
            {
                if (mouse.rightButton.wasPressedThisFrame) { draggedMixer=null; Back(); }
                else if (mouse.leftButton.wasPressedThisFrame)
                {
                    var row=Menu==Panel.Options && hit.action==Action.SetPreference ? Prefs.Rows[hit.value/10] : null;
                    draggedMixer=mouse.leftButton.isPressed && Prefs.MixerSlider(row) ? row : null;
                    Act(hit.action,hit.value);
                }
                else if (!mouse.leftButton.isPressed) draggedMixer=null;
                else if (draggedMixer!=null && hit.action==Action.SetPreference &&
                    Prefs.Rows[hit.value/10]==draggedMixer && draggedMixer.Selected!=hit.value%10)
                    Act(hit.action,hit.value);
                return;
            }
            if (InAir) { AirClick(mouse,hit,ref pauseRequested); return; }
            if (Rig.Grabbing) return;
            if (hud.SupplyOpen && hud.UpdateTruckDrag(hit.action,hit.value,mouse.leftButton.isPressed,
                mouse.leftButton.wasReleasedThisFrame,mouse.rightButton.wasPressedThisFrame)) return;
            var k = Keyboard.current;
            bool modifier = Prefs.Modifier.Enabled && CommandHeld;
            bool click = mouse.leftButton.wasPressedThisFrame;
            bool order = mouse.rightButton.wasPressedThisFrame || (click && modifier);
            // A sidebar destination replaces the popup on the first click.
            if (House!=null && click && !order && hit.action is Action.Menu or Action.Back or Action.ToggleRoster or Action.ToggleScore or Action.ToggleUnit or Action.Chart or Action.MapLayer or
                Action.Research or Action.Traffic or Action.Build or Action.Recruit or Action.Support or Action.Tab or Action.Aid)
                House=null;
            if (House!=null && (order || click && hit.action is not (Action.Pause or Action.Speed)))
            {
                if (order) { House=null; return; }
                if (hit.action==Action.Block && hud.OnHouse(Pointer)) return;
                if (hit.action is Action.Reinforce or Action.Fortify or Action.HelpWork or Action.Adapt or Action.DismissHouse)
                    Act(hit.action,hit.value);
                else House=null;
                return;
            }
            if (order)
            {
                if (Game.Winner != 0) return;
                if (Modal || Mode != Tool.Select || Dragging || draggingMap) { Cancel(); return; }
                if (hit.action is Action.Buy or Action.Fleet or Action.RefundOnly)
                {
                    int ticket=hit.action==Action.RefundOnly ? hit.value : hud.RefundFor(hit.value,hit.action==Action.Fleet);
                    if (ticket!=0) Act(Action.CancelProduction,ticket);
                    return;
                }
                if (hit.action is Action.Tab or Action.Blueprint) return;
                bool shift = k != null && k.shiftKey.isPressed;
                bool fortify = k != null && k.altKey.isPressed;
                if (fortify && HoveredStructure==null && (hit.action == Action.Map || !OverHud) &&
                    FireMission(hit.action == Action.Map ? hud.ToMap(Pointer) : WorldMouse)) return;
                if (!shift && !fortify && Selection.Count==1 && Game.CanHaul(First) && !hud.SupplyOpen)
                {
                    var group=hit.action is Action.Group or Action.Unit ? Game.OwnGroups[hit.value] : Hovered;
                    var site=hit.action is Action.Base or Action.Outpost or Action.Route ?
                        Game.Sites[hit.value] : HoveredStructure?.Service;
                    if (Game.CanSupplyGroup(group)) { OrderSupply(null,group,First); return; }
                    if (Game.CanSupplyTo(site) && site!=Game.Sites[0]) { OrderSupply(site,null,First); return; }
                }
                if (BoardTarget(hit) is Group vehicle)
                {
                    var (sent,total,error)=BoardSquads(vehicle,issue:true);
                    if (sent>0) Mark(vehicle.Position);
                    string status=sent==total ? $"Boarding {vehicle.Call}" : $"{sent} of {total} squads boarding {vehicle.Call}  /  {error}";
                    Result(sent==0 ? error : null,status,priority:true);
                    return;
                }
                if (!shift && !fortify && !OverHud && !hud.SupplyOpen && CanAim() &&
                    hud.EnemyUnderPointer(out _) is VisibleEnemy target)
                {
                    ForceTarget(target);
                    return;
                }
                if (hit.action == Action.Map) Issue(hud.ToMap(Pointer),shift);
                else if (hit.action is Action.Town or Action.TownLabel) Issue(Game.Towns[hit.value].Center,shift,flag:true);
                else if (hit.action == Action.Enemy) Issue(Game.Foe.Sites[hit.value].Position,shift);
                else if (hit.action is Action.Group or Action.Unit)
                {
                    var targetGroup=Game.OwnGroups[hit.value];
                    Issue((targetGroup.Riding ?? targetGroup).Position,shift);
                }
                else if (hit.action == Action.Base) Issue(Game.BasePosition(hit.value),shift);
                else if (hit.action == Action.Outpost) Occupy(Game.Sites[hit.value].Host,fortify);
                else if (HoveredStructure != null && (fortify || !shift || HoveredWork == null || First == null))
                    Occupy(HoveredStructure,fortify,infantryOnly:SelectedBuilder!=null);
                else if (HoveredWork != null && First != null)
                {
                    // Builders join a planned job; with Shift after what they are doing.
                    bool sent = Order(new(Request.Help,flag:shift){Ticket=HoveredWork.Ticket,Teams=Selection}).Ok;
                    Result(sent ? null : "Nobody selected can build that",$"Helping build the {HoveredWork.Plan.Name.ToLowerInvariant()}");
                    if (sent) Mark(HoveredWork.Focus);
                }
                else if (!OverHud && mouse.rightButton.wasPressedThisFrame && First!=null && (Hovered==null || TrenchNeeded>0))
                {
                    Aiming=true;
                    aimTrench=TrenchNeeded>0;
                    AimPoint=WorldMouse;
                    aimPress=Pointer;
                    aimRun=shift;
                    AimMove(mouse);
                }
                else if (TrenchNeeded>0) TakeTrench(shift);
                else if (!OverHud) Issue(WorldMouse,shift);
                return;
            }
            bool released=mouse.leftButton.wasReleasedThisFrame && !mouse.leftButton.isPressed;
            bool unit=click && fieldLabel && hit.action==Action.Unit;
            if (click)
            {
                if (Mode==Tool.ForceTarget && !OverHud)
                {
                    if (TargetPending) return;
                    if (hud.EnemyUnderPointer(out _) is VisibleEnemy enemy) ForceTarget(enemy);
                    else OrderSound(false);
                    return;
                }
                if (Mode==Tool.AirStation && !OverHud)
                {
                    if (Game.AirStationError(Game.Own,WorldMouse)!=null) { OrderSound(false); return; }
                    SendAir(Request.CallAir,WorldMouse);
                    return;
                }
                if (Mode==Tool.AimMission && !Modal && (!OverHud || hud.OverChart(Pointer)))
                {
                    FireMission(MissionPoint);
                    return;
                }
                // An already completed tap goes straight to the normal SupplyUnit action.
                if (!released && hud.SupplyOpen && hit.action==Action.SupplyUnit && Game.OwnGroups[hit.value].Role==Role.Hauler)
                {
                    hud.StartTruckDrag(Game.OwnGroups[hit.value]);
                    return;
                }
                if (hit.action == Action.Map)
                {
                    if (hud.SupplyOpen) hud.StartMapDrag(Pointer);
                    else
                    {
                        BeginNavigation(keepMap:true);
                        frameMap = Rig.Span > 180;
                    }
                    draggingMap = true;
                }
                // The active destination closes on click. Repeated Z and R
                // presses remain shortcuts for cycling through order categories.
                else if (hit.action is Action.Build or Action.Recruit)
                {
                    if (hud.OpenPanel==hit.action) Back();
                    else Act(Action.Tab,hit.action==Action.Build ? 0 : 2);
                }
                else if (hit.action==Action.Pause) pauseRequested=true;
                else if (OverHud && !unit) Act(hit.action, hit.value);
                else if (!Modal)
                {
                    pressedUnit = unit ? hit.value : -1;
                    boxStarted=false;
                    Dragging = true;
                    DragStart = Pointer;
                    DigFrom = WorldMouse;
                    rotatingSite=false;
                    Path.Clear();
                    Path.Add(trenchStart ?? WorldMouse);
                }
            }
            // A line of work follows the cursor: a point every couple of metres.
            if (Dragging && Mode==Tool.Build && !OverHud && Plan.Line) TraceLine();
            if (Dragging && Mode==Tool.Build && !OverHud && !Plan.Line && (Pointer-DragStart).sqrMagnitude>144)
            {
                if (!rotatingSite) { DigFrom=BuildPoint; rotatingSite=true; }
                Vector2 dir=(WorldMouse-DigFrom)*Front;
                held=Mathf.Atan2(dir.x,dir.y)*Mathf.Rad2Deg;
                Settle();
            }
            if (draggingMap)
            {
                // Keep the gesture captured across base badges and unit labels.
                if (!hud.OverChart(Pointer))
                {
                    ReleasePointer();
                    if (!hud.SupplyOpen) Rig.CancelNavigation();
                    return;
                }
                steering = true;
                if (hud.SupplyOpen) hud.DragSupply(Pointer);
                else Rig.Center(hud.ToMap(Pointer),frameMap);
            }
            if (!released) return;
            draggingMap = false;
            if (!Dragging) return;
            bool box = Boxing;
            // Returning a box to its origin cancels the drag. A same-update tap still hits its counter.
            if (Modal || (OverHud && !unit) || (boxStarted && !box)) { ReleasePointer(); return; }
            Dragging = false;
            if (Mode == Tool.Select)
            {
                bool shift = k != null && k.shiftKey.isPressed;
                if (hud.Station!=null) hud.Fold();
                // A box or ground gesture breaks the pair even if it leaves the same squad selected.
                if (box || (pressedUnit<0 && Hovered==null)) lastClicked=null;
                if (box) SelectBox(shift);
                else if (pressedUnit >= 0) Click(Game.OwnGroups[pressedUnit], shift);
                else if (!shift && HoveredWork?.Type==Works.Outpost)
                    Act(Action.PlanWatch,HoveredWork.Ticket);
                else if (!shift && HoveredStructure?.Service is { Type: Works.Clinic, Lost: false } clinic && clinic.Side==Game.Viewer &&
                    (Hovered==null || Hovered.Garrison==HoveredStructure.Id))
                    Act(Action.Care,Game.Sites.IndexOf(clinic));
                else if (!shift && HoveredStructure?.Service is { Type: Works.Outpost, Lost: false } post && post.Side==Game.Viewer &&
                    (Hovered==null || Hovered.Garrison==HoveredStructure.Id))
                    Act(Action.Outpost,Game.Sites.IndexOf(post));
                else if (!shift && !Minimal && HoveredStructure!=null && (SelectedBuilder!=null || HoveredStructure.CanAdapt && HoveredStructure.Service==null) &&
                    (Hovered==null || Hovered.Garrison==HoveredStructure.Id)) OpenHouse(HoveredStructure);
                else if (Hovered != null) Click(Hovered, shift);
                else if (HoveredStructure != null && SelectGarrison(HoveredStructure,shift)) { }
                else if (!shift && !Minimal && HoveredStructure==null && BaseUnder(WorldMouse) is int siteId)
                    Act(Action.Base,siteId);
                else if (!shift) Selection.Clear();
            }
            else if (Mode==Tool.Occupy) TakeTrench(k!=null && k.shiftKey.isPressed);
            else if (Mode == Tool.Rally)
            {
                var rally=Order(new(Request.Rally){Point=WorldMouse});
                if (!rally.Ok)
                {
                    Result("Choose land for the rally point",null);
                    return;
                }
                var rallyPoint=rally.Pending ? WorldMouse : Game.Rally;
                Mark(rallyPoint);
                Cancel();
                Result(null, "New units will rally at "+Game.Location(rallyPoint)+"  /  G to clear");
            }
            else
            {
                // The selected builders take the job (after their current one with
                // Shift); with none selected the nearest idle crew picks it up.
                bool shift = k != null && k.shiftKey.isPressed;
                if (Construction==Works.Trench && !DiggingIn && !Linking && LineClick)
                {
                    trenchStart=DigFrom;
                    return;
                }
                var path = Plan.Line ? Drawn(releasing:true) : null;
                var at = Plan.Line ? path[0] : BuildPoint;
                int crews = 0;
                string builder=null;
                foreach (var g in Selection)
                    if (Game.CanOrder(g) && Plan.CanBuild(g.Role))
                    {
                        builder=g.Call;
                        ++crews;
                    }
                if (DiggingIn && crews==0)
                {
                    Cancel();
                    Result("Select infantry or an excavator to dig",null);
                    return;
                }
                if (Conversion!=null)
                {
                    string problem=Order(new(Request.Convert,value:(int)Construction,flag:shift){House=Conversion,Teams=Selection}).Error;
                    Result(problem,$"{Conversion.Name} / {Plan.Service} planned");
                    if (problem==null && !shift) Cancel();
                    return;
                }
                bool ring=Construction==Works.Outpost;
                if (!Plan.Line) PreviewSite();
                bool connect=AccessLength>0 && !Plan.Line;
                var receipt=Order(new(Request.Commission,value:(int)Construction,flag:shift)
                {
                    Teams=Selection,Point=at,Yaw=BuildYaw,Connect=connect,
                    Path=connect ? AccessRoute : path,Watch=Watch,Shape=Shape
                });
                string error=receipt.Error;
                bool linked=receipt.Linked;
                if (receipt.Pending && Linking && shift && Plan.Line) trenchStart=path[path.Count-1];
                if (error==null && Plan.Line && !receipt.Pending)
                {
                    var jobs=Game.WorksInProgress;
                    var placed=jobs[jobs.Count-1];
                    at=placed.Start;
                    if (Linking && shift) trenchStart=placed.End;
                }
                Result(hud.PlacementReason(error),(crews > 0 ? (crews == 1 ? builder : crews+" units")+(shift ? " will build" : " to build") :
                    "Planned: the next free crew builds")+$" the {Plan.Name.ToLowerInvariant()} at {Game.Map.Size.Grid(at)}"+
                    (linked ? $"  /  {AccessLength} m access trench queued" : "")+
                    (ring ? "  /  "+Skirmish.WatchSummary(Watch,Game.Own.Faction) : ""));
                if (error == null)
                {
                    Mark(at);
                    // Shift keeps the tool for another of the same.
                    if (!shift) Cancel();
                }
            }
        }

        void PreviewSite()
        {
            AccessLength=0;
            Invalid=Game.CheckWork(Construction,BuildPoint,BuildPoint,First,BuildYaw);
            if (Invalid==null && !OverHud && !FreePlacement && !From.Attached &&
                Construction is Works.Outpost or Works.ForwardBase)
                AccessLength=Game.PreviewAccess(Construction,BuildPoint,BuildYaw,AccessRoute,out From,out To);
        }

        // Where the building under the cursor would go and which way it faces.
        void Settle()
        {
            From=To=default;
            var raw = Mode==Tool.Build && Dragging && !Plan.Line ? DigFrom : WorldMouse;
            bool placing = Mode==Tool.Build && !Plan.Line && Conversion==null;
            // A local -Z entrance faces the viewer at the camera's own bearing.
            float camera = Rig.Bearing + (placing && Plan.Placeable && Front<0 ? 0 : 180);
            UsingPlot=false;
            settledAt=raw;
            settledYaw=camera;
            if (placing && !OverHud)
            {
                settledAt=Game.Settle(Construction,raw,camera,held,FreePlacement || Dragging && rotatingSite,out settledYaw,out From);
                if (!FreePlacement && !(Dragging && rotatingSite) && !CommandHeld && Keyboard.current?.cKey.isPressed==true && NearbyPlot is Vector2 plot &&
                    (raw-searchCenter).sqrMagnitude<=4 && Mathf.Abs(Mathf.DeltaAngle(searchYaw,BuildYaw))<.1f &&
                    Game.CheckWork(Construction,plot,plot,First,BuildYaw)==null)
                {
                    settledAt=plot;
                    UsingPlot=true;
                    From=default;
                }
            }
        }

        // Search a few outward spiral samples per frame while the cursor is
        // blocked. A green suggestion passes the same test as a mouse release.
        void SuggestPlot()
        {
            if (UsingPlot) return;
            if (Mode!=Tool.Build || Plan.Line || OverHud || Conversion!=null || FreePlacement || Dragging ||
                Invalid==null || Game.BuildError(Construction)!=null ||
                Invalid==Skirmish.OutsideArea && Game.NearestArea(Plan,BuildPoint).gap>24)
            {
                NearbyPlot=null;
                searchIndex=0;
                return;
            }
            if (searchIndex==0 || (searchCenter-WorldMouse).sqrMagnitude>4 ||
                Mathf.Abs(Mathf.DeltaAngle(searchYaw,BuildYaw))>=.1f || searchIndex>=96 && Game.Ticks-searchTick>=20)
            {
                NearbyPlot=null;
                searchCenter=WorldMouse;
                searchYaw=BuildYaw;
                searchIndex=0;
                searchTick=Game.Ticks;
            }
            if (NearbyPlot is Vector2 last && Game.Placement(Game.Own,Construction,last,BuildYaw)!=null) NearbyPlot=null;
            for (int i=0;i<6 && searchIndex<96 && NearbyPlot==null;i++)
            {
                float angle=searchIndex*2.39996f;
                float distance=1+searchIndex++*.25f;
                var point=searchCenter+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*distance;
                if (Game.Placement(Game.Own,Construction,point,BuildYaw)==null) NearbyPlot=point;
            }
        }

        bool LineClick => Path.Count==1 && (Pointer-DragStart).sqrMagnitude<=Prefs.Drag.Value*Prefs.Drag.Value;

        void TraceLine()
        {
            if (Linking && Path.Count==1)
            {
                // A second click ends the link. Dragging from that click instead
                // makes it a bend, preserving the anchor from the last order.
                if (LineClick || (WorldMouse-DigFrom).sqrMagnitude<=SampleStep*SampleStep) return;
                if ((DigFrom-Path[0]).sqrMagnitude>SampleStep*SampleStep) Path.Add(DigFrom);
            }
            if ((WorldMouse-Path[Path.Count-1]).sqrMagnitude>SampleStep*SampleStep) Path.Add(WorldMouse);
        }

        void PreviewLine()
        {
            var problem=Game.PlanLine(Game.Own,Construction,Drawn(),out var route,out From,out To,trenchPreview,shape:Shape);
            if (Construction==Works.Trench && !Linking && !DiggingIn && (!Dragging || LineClick))
            {
                // Before the first click, resolve just the landing with the same
                // snap rules. A roof can be blocked while its port is clear.
                settledAt=From.Point;
                To=default;
                Invalid=Game.BuildError(Construction) ?? Game.GroundAt(Construction,settledAt);
                return;
            }
            PreviewRoute=route;
            PreviewLength=Mathf.CeilToInt(Assignment.PathLength(route));
            Invalid=Linking && PreviewLength==0 ? null : Game.BuildError(Construction) ?? problem;
        }

        // Only the active stroke contributes samples. A rejected or Shift-queued
        // stroke leaves the next preview at its anchor.
        public List<Vector2> Drawn(bool releasing=false)
        {
            bool trace=Dragging || releasing;
            if (DiggingIn && (!trace || Path.Count<=1 && (WorldMouse-DigFrom).sqrMagnitude<SampleStep*SampleStep))
                return DigPath(WorldMouse,Rig.Right,drawing);
            drawing.Clear();
            if (trace) drawing.AddRange(Path);
            else drawing.Add(trenchStart ?? WorldMouse);
            if (drawing.Count<2 || (WorldMouse-drawing[drawing.Count-1]).sqrMagnitude>.0001f) drawing.Add(WorldMouse);
            // Smooth pen jitter without moving either landing or cutting sharp corners.
            if (Construction==Works.Trench && Shape!=TrenchShape.Drawn && drawing.Count>2)
                for (int i=1;i<drawing.Count-1;i++)
                    drawing[i]+=Vector2.ClampMagnitude((drawing[i-1]+drawing[i+1]-2*drawing[i])*.2f,.35f);
            return drawing;
        }

        internal static List<Vector2> DigPath(Vector2 point,Vector2 right,List<Vector2> result=null)
        {
            result ??= new List<Vector2>(2);
            result.Clear();
            result.Add(point-right*4);
            result.Add(point+right*4);
            return result;
        }

        void ValidateOrderTool()
        {
            if (Mode==Tool.Occupy && First==null || Mode==Tool.ForceTarget && !CanAim() ||
                Mode==Tool.AimMission && (Selection.Count!=1 || First.Role!=Role.Mortar || !Game.CanOrder(First) || SelectedPerson>=0))
                Cancel();
        }

        void Cancel()
        {
            targetRequest=null;
            House=null;
            DiggingIn=false;
            Shape=TrenchShape.Zigzag;
            AccessLength=0;
            NearbyPlot=null;
            searchIndex=0;
            Conversion=null;
            ReleasePointer();
            Mode = Tool.Select;
            hud.Fold();
        }

        void BeginTool(Tool tool)
        {
            bool close=Mode==tool;
            Cancel();
            if (!close) Mode=tool;
        }

        // Pick a blueprint from the sidebar or a hotkey: check it can start at all,
        // then follow the cursor with its footprint until the player places it.
        void BeginBuild(Works type)
        {
            if (Mode == Tool.Build && Construction == type) { Cancel(); return; }
            string error = Game.BuildError(type,First);
            if (error != null && !Blueprint.Of(type).Adaptable) { Result(error,null); return; }
            Cancel();
            hud.ShowBlueprint(type);
            Construction = type;
            Watch=PostRoster.Empty;
            Mode = Tool.Build;
            held = null;
            Notify(type==Works.Trench ? "Click two points or drag   /   Aim at a building or trench to join   /   Shift chains clicks" :
                type is Works.Outpost or Works.ForwardBase ? "Click to build with nearby trench access   /   Hold V to place alone" :
                Blueprint.Of(type).Line ? "Drag to draw the "+Blueprint.Of(type).Name.ToLowerInvariant()+"  /  Shift queues it" :
                "Click to place the "+Blueprint.Of(type).Name.ToLowerInvariant()+"  /  Q and E turn it  /  Shift queues it");
        }

        void Train(int id)
        {
            if (!Training.Available) { Notify(Training.SoloOnly); return; }
            if (id==2) { Training.Skip(); return; }
            if (id==3) { Training.End(); return; }
            if (id==Training.ViewObjective)
            {
                if (Menu!=Panel.Field || !Training.Active || Training.Lesson is not (Training.Step.Move or Training.Step.Capture)) return;
                if (!Game.Rules.Towns) Act(Action.Enemy);
                else
                {
                    int index=Training.Flag().index;
                    if (index>=0) Act(Action.Town,index);
                }
                return;
            }
            if (id==Training.FindSquad)
            {
                if (Menu!=Panel.Field || !Training.Active || Training.SuggestedSquad() is not Group squad) return;
                Cancel();
                BeginNavigation();
                Rig.Frame(squad.Position);
                return;
            }
            if (id is not (0 or 1 or Training.RetrySkipped) || Menu is not (Panel.Main or Panel.Guide or Panel.Field)) return;
            if (id==Training.RetrySkipped && !Training.HasSkipped) return;
            if (id!=0) Training.Clear(skippedOnly:id==Training.RetrySkipped);
            if (Training.Current==Training.Count) return;
            if (AtTitle)
            {
                ReadDistrict();
                Load(Setup.With(mode:BattleMode.TownControl,rival:Difficulty.Easy,versus:false),Panel.Field,train:true);
                return;
            }
            SetRoot(Panel.Field);
            if (!Training.Active) Cancel();
            Minimal=false;
            Training.Start();
        }

        void ShowRequirement(ResearchNode study)
        {
            // Keep the originating cards underneath research. Other tools must exit first.
            if (hud.OpenPanel is Action.Recruit or Action.Support) hud.ShowPanel(Action.Research);
            else if (!hud.ResearchOpen) Act(Action.Research);
            hud.SelectResearch(study,true);
        }

        internal void Act(Action action, int id = 0)
        {
            if (action==Action.Training) { Train(id); return; }
            if (action is (Action.Buy or Action.Fleet or Action.CancelProduction or
                Action.PostTeam or Action.Route or Action.SupplyPost) && hud.Station!=null)
            {
                if (hud.StationPending) { Notify(FieldHud.WaitingForHost); return; }
                if (!hud.StationAvailable || action==Action.Buy && Game.Own.Depot!=hud.Station ||
                    action==Action.Fleet && hud.Station!=Game.Sites[0])
                { Notify(BattleOrder.Stale); return; }
            }
            if (action is Action.VisitReport or Action.NextAlert or Action.ReturnView && !CanVisit) return;
            if (Aiming && action!=Action.Speed && action!=Action.Pause) ReleasePointer();
            switch (action)
            {
                case Action.AirView: ToggleAir(); break;
                case Action.Infrared:
                    if (InAir) { Infrared=!Infrared; LensSound(); }
                    break;
                case Action.AirZoom: if (InAir) ZoomAir(id/100f,default); break;
                case Action.AirCenter:
                    if (InAir) { ReturnToStation(); LensSound(); }
                    break;
                case Action.AirContact:
                    if (InAir && Game.Own.Air.Strike==AirStrike.Ready && !AirPending)
                    {
                        AirSelection=Game.HasAirContact(id) ? id : -1;
                        if (AirSelection>=0) SelectSound();
                        Message=null;
                    }
                    break;
                case Action.AirStrike:
                    // Enter and the button share the last displayed frame's
                    // eligibility, including clipping and panel occlusion.
                    if (InAir && AirSelection>=0 && hud.HasPanelControl(Action.AirStrike,AirSelection))
                        SendAir(Request.Strike);
                    break;
                case Action.RecallAir:
                    if (InAir || Game.Own.Air.Active && id==Game.Own.Air.Ticket)
                        SendAir(Request.RecallAir);
                    break;
                case Action.ToggleUnit: hud.ToggleUnit(); break;
                case Action.ToggleRoster:
                case Action.Aid when Game.Own.FreeTowns:
                case Action.ToggleScore:
                case Action.Traffic:
                case Action.Chart:
                case Action.Research:
                case Action.Support:
                {
                    if (action==Action.Research && hud.BackFromResearch()) break;
                    bool close=hud.OpenPanel==action;
                    if (action==Action.Chart && Mode==Tool.AimMission) hud.Fold();
                    else Cancel();
                    Minimal=false;
                    if (close) break;
                    if (action==Action.Support) hud.ShowOrders(FieldHud.SupportTab);
                    else hud.ShowPanel(action);
                    break;
                }
                case Action.Build:
                case Action.Recruit:
                {
                    // A repeated key steps through this family, then returns to the field.
                    int first=action==Action.Build ? 0 : 2;
                    int last=action==Action.Build ? 1 : FieldHud.SupportTab;
                    int next=hud.Keys && hud.Tab>=first && hud.Tab<=last ? hud.Tab+1 : first;
                    Cancel();
                    Minimal=false;
                    if (next<=last) hud.ShowOrders(next);
                    break;
                }
                case Action.AidSelect:
                    if (hud.OpenPanel==Action.Aid) hud.BrowseAid(id);
                    break;
                case Action.LocateAid:
                    if (View.AidPosition is Vector3 arrival)
                    {
                        BeginNavigation();
                        Rig.Frame(arrival.Ground(),24);
                    }
                    break;
                case Action.BookAid:
                {
                    var (delivery,aid,booked)=hud.DisplayedAid;
                    if (hud.OpenPanel!=Action.Aid || aid==null) break;
                    Result(Order(new(Request.BookAid,value:id<0 ? -1 : aid.Id){Ticket=delivery,ExpectedAid=booked}).Error,
                        id<0 ? "Standard delivery restored" : aid.Name+" requested");
                    break;
                }
                case Action.ResearchBranch:
                    if (Game.Own.Offers((Tech)id)) hud.SelectResearch(ResearchNode.For((Tech)id));
                    break;
                case Action.Study:
                {
                    var force=Game.Own;
                    if (!force.Offers((Tech)id)) break;
                    var study=ResearchNode.For((Tech)id);
                    if (force.StudyIndex(study)>=0)
                    {
                        hud.ShowStudy(study);
                        break;
                    }
                    string error=Order(new(Request.Study,value:(int)study.Id)).Error;
                    if (error==null) hud.ShowStudy(study);
                    Result(error,(force.ActiveStudy==study ? "Started " : "Queued ")+study.Name);
                    break;
                }
                case Action.ShowStudy:
                    if (Game.Own.Offers((Tech)id)) hud.ShowStudy(ResearchNode.For((Tech)id));
                    break;
                case Action.StudyPage:
                    hud.PageStudies(id);
                    break;
                case Action.PrioritizeStudy:
                {
                    var receipt=Order(new(Request.PrioritizeStudy,value:id));
                    if (receipt.Ok) hud.ShowStudy(ResearchNode.For((Tech)id),first:true);
                    Result(receipt.Error,Game.Own.StudyQueuePaused ? "Priority changed / queue paused" : "Research priority changed");
                    break;
                }
                case Action.RemoveStudy:
                {
                    string error=Order(new(Request.RemoveStudy,value:id)).Error;
                    Result(error,Game.Own.StudyQueuePaused ? "Removed / queue paused" : "Removed from queue");
                    break;
                }
                case Action.ClearStudies:
                    Result(Order(new(Request.ClearStudies)).Error,"Queue cleared / auto off");
                    break;
                case Action.AutoResearch:
                {
                    bool autoStudy=!Game.Own.AutoResearch;
                    Result(Order(new(Request.Auto,flag:autoStudy)).Error,autoStudy ? "Auto on / your queue goes first" : "Auto off");
                    break;
                }
                case Action.ResumeStudies:
                    Result(Order(new(Request.Resume)).Error,"Research queue resumed");
                    break;
                case Action.CancelResearch:
                    Result(Order(new(Request.CancelStudy,value:(int)hud.DisplayedStudy.Id){Ticket=id}).Error,
                        "Points refunded / auto off");
                    break;
                case Action.Outpost:
                case Action.Base:
                {
                    if ((uint)id>=Game.Sites.Count) break;
                    var site=Game.Sites[id];
                    bool forward=action==Action.Base;
                    if (site.Type!=(forward?Works.ForwardBase:Works.Outpost) || !Game.CanSupplyTo(site)) break;
                    bool locate=forward && (hud.ExpandedMap || hud.OverChart(Pointer));
                    Cancel();
                    BeginNavigation();
                    if (locate) Rig.Frame(site.Position);
                    hud.Station=site;
                    break;
                }
                case Action.Muster:
                {
                    if (hud.StationPending) { Notify(FieldHud.WaitingForHost); break; }
                    if (!hud.StationAvailable || (uint)id>=Game.Sites.Count || Game.Sites[id]!=hud.Station ||
                        hud.Station.Type!=Works.ForwardBase || Game.Own.Depot==hud.Station) break;
                    var receipt=Order(new(Request.Base,value:id));
                    Notify(receipt.Error ?? "Muster at "+hud.Station.Name);
                    break;
                }
                case Action.Tab:
                    Cancel();
                    Minimal=false;
                    hud.ShowOrders(id);
                    break;
                case Action.Blueprint:
                    BeginBuild((Works)id);
                    break;
                case Action.RosterPage:
                    hud.PageRoster(id);
                    break;
                case Action.PlanWatch:
                    var job=Game.Own.WorkByTicket(id);
                    if (job?.Type!=Works.Outpost) { Notify(BattleOrder.Stale); break; }
                    Cancel();
                    hud.WatchJob=job;
                    break;
                case Action.Care:
                    var medbay=Game.Sites[id];
                    if (medbay.Lost || medbay.Type!=Works.Clinic) break;
                    Cancel();
                    hud.Clinic=medbay;
                    hud.CarePage=0;
                    BeginNavigation();
                    break;
                case Action.CareTeam:
                    if (hud.Clinic is Site bay)
                    {
                        bool order=!hud.DisplayedMedic;
                        Result(Order(new(Request.Medic,flag:order){Site=bay}).Error,order?"Medic cover requested":"Medic cover ended");
                    }
                    break;
                case Action.CarePage:
                    hud.CarePage=id;
                    break;
                case Action.SendToCare:
                    if (hud.Clinic is Site hospital)
                        Result(Order(new(Request.Care,Game.OwnGroups[id]){Site=hospital}).Error,Game.OwnGroups[id].Call+" ordered to "+hospital.Name);
                    break;
                case Action.LocateTeam:
                    var team=Game.OwnGroups[id];
                    if (team.ReportedAt<0 || team.LostAt>=0 || team.Safe) break;
                    BeginNavigation();
                    Rig.Frame(team.Position);
                    Mark(team.Position);
                    break;
                case Action.SupplyGroup:
                    OrderSupply(null,Game.OwnGroups[id]);
                    break;
                case Action.SupplyPost:
                    OrderSupply(Game.Sites[id],null);
                    break;
                case Action.PinLayer:
                    hud.PinLayer((MapLayer)id);
                    break;
                case Action.FindGround:
                    if (Mode!=Tool.Build) break;
                    var near=Game.NearestArea(Plan,Rig.Focus);
                    var ground=Game.FindSite(Game.Own,Construction,near.center,BuildYaw)
                        ?? Game.FindSite(Game.Own,Construction,Game.Own.Depot.Position,BuildYaw);
                    if (ground.HasValue)
                    {
                        Rig.Inspect(ground.Value,false);
                        Mark(ground.Value);
                        Notify("Open ground marked  /  Click to place");
                    }
                    else Result("No clear ground nearby. Move a unit or try another base.",null);
                    break;
                case Action.MapLayer:
                    var selectedSite=hud.Station;
                    if (Mode==Tool.AimMission && (MapLayer)id!=MapLayer.Field) Cancel();
                    if (!hud.ExpandedMap) Act(Action.Chart);
                    hud.ShowLayer((MapLayer)id);
                    if (hud.SupplyOpen && Game.CanSupplyTo(selectedSite))
                        hud.RouteAction(Action.SupplySite,Game.Sites.IndexOf(selectedSite));
                    break;
                case Action.Halt when hud.SupplyOpen:
                case Action.EditSupply:
                case Action.SendSupply:
                case Action.SupplyOrder:
                case Action.SupplyZoom:
                case Action.SupplyView:
                case Action.SupplyUnit:
                case Action.SupplySite:
                case Action.SupplyStep:
                case Action.SupplyPage:
                case Action.CancelSupply:
                case Action.QuickSupply:
                    hud.RouteAction(action,id);
                    break;
                case Action.RadioPage:
                    if (hud.Dispatches) hud.PageRadio(id);
                    break;
                case Action.VisitReport:
                case Action.NextAlert:
                    VisitReport(action==Action.NextAlert ? 0 : id);
                    break;
                case Action.ReturnView:
                    if (beforeReports is not { } origin) break;
                    BeginNavigation(SelectedPerson);
                    if (hud.Dispatches) hud.Fold();
                    Rig.Glide(origin.focus,origin.span);
                    Pulse=0;
                    Notify("Previous view");
                    break;
                case Action.Group:
                    var picked = Game.OwnGroups[id];
                    picked=picked.Riding ?? picked;
                    if (picked.ReportedAt >= 0 && !picked.Safe)
                    {
                        bool additive = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
                        if (!additive && First == picked && Selection.Count == 1)
                        {
                            bool frame = Rig.Wide || SelectedPerson>=0;
                            BeginNavigation();
                            if (frame) Rig.Frame(picked.Position);
                            else Rig.Center(picked.Position);
                        }
                        Choose(picked, additive);
                        DiggingIn=false;
                        Mode = Tool.Select;
                    }
                    break;
                case Action.Unit:
                    Click(Game.OwnGroups[id], Keyboard.current != null && Keyboard.current.shiftKey.isPressed);
                    break;
                case Action.Person:
                case Action.Inspect:
                    if (First==null || (uint)id>=First.Reports.Length) break;
                    var person=First.Reports[id];
                    if (action==Action.Inspect && !person.CanFollow) break;
                    BeginNavigation(id);
                    selectedPersonKey=person.Key;
                    var memberPoint=View.LocateMember(First,id);
                    if (action==Action.Person) Rig.Look(memberPoint);
                    else
                    {
                        following = true;
                        Rig.Inspect(memberPoint,First.Stats.Human);
                    }
                    break;
                case Action.LocateBase:
                    BeginNavigation();
                    Rig.Frame(Game.BasePosition(id));
                    break;
                case Action.RingBell: case Action.RingAndKeep:
                    Result(Order(new(Request.RingBell,value:id,flag:action==Action.RingAndKeep)).Error,
                        "Volunteers requested from "+Game.Towns[id].Name);
                    break;
                case Action.Town:
                case Action.TownLabel:
                    BeginNavigation();
                    Rig.Frame(Game.Towns[id].Center);
                    break;
                case Action.CycleBase: Order(new(Request.NextBase)); break;
                case Action.Man:
                    if (id>=0 && id<Game.Structures.Count)
                        Result(Order(new(Request.Man){House=Game.Structures[id]}).Error,"Crew ordered to "+Game.Structures[id].Name);
                    break;
                case Action.Route:
                    Order(new(Request.Priority,value:id));
                    if (id>0 && id<Game.Sites.Count)
                        Notify($"Supply road to {Game.Sites[id].Name}: {Game.Sites[id].Priority.ToString().ToLowerInvariant()}");
                    break;
                case Action.AimMission:
                    if (Selection.Count==1 && Game.CanOrder(First) && First.Role==Role.Mortar) BeginTool(Tool.AimMission);
                    break;
                case Action.FindReport:
                    if (First!=null && hud.SupportPoint(First) is Vector2 reportPoint)
                    {
                        BeginNavigation();
                        Rig.Frame(reportPoint);
                    }
                    break;
                case Action.FindDrone:
                    if (First!=null && First.Role==Role.Drone && Game.DronePose(First,1,out var drone))
                    {
                        BeginNavigation();
                        Rig.Glide(drone.Ground(),hud.SupportSpan(VehicleLibrary.DroneRadius));
                    }
                    break;
                case Action.OccupyTrench:
                    BeginTool(Tool.Occupy);
                    break;
                case Action.DigIn:
                    BeginBuild(Works.Trench);
                    DiggingIn=Mode==Tool.Build && Construction==Works.Trench;
                    if (DiggingIn) Notify("Click to dig in or drag a trench");
                    break;
                case Action.ForceTarget:
                    if (CanAim()) { BeginTool(Tool.ForceTarget); PriorityMessage=false; }
                    else Result("Select an armed unit",null);
                    break;
                case Action.HoldFire: case Action.FireAtWill:
                    FireDiscipline(action==Action.HoldFire);
                    break;
                case Action.Suppress:
                    if (Mode!=Tool.Select) Cancel();
                    if (Order(new(Request.Suppress){Teams=Selection}).Suppressing is bool suppressing)
                        Notify(suppressing ? "Suppressive fire ordered" : "Squads decide when to suppress");
                    break;
                case Action.Posture:
                    if (Mode!=Tool.Select) Cancel();
                    Stance? posture=id<0 ? null : (Stance)id;
                    int changed=0;
                    foreach (var g in Selection) if (Order(new(Request.Posture,g,id)).Ok) ++changed;
                    Result(changed==0 ? "Select infantry first" : null,
                        $"{changed} {(changed==1?"squad":"squads")}  /  {(posture?.ToString() ?? "Automatic stance")}");
                    break;
                case Action.DismissHouse:
                    House=null;
                    break;
                case Action.Adapt:
                    if (House==null) break;
                    string issue=Order(new(Request.Convert,value:id){House=House,Teams=Selection}).Error;
                    Result(issue,$"{House.Name} / {Blueprint.Of((Works)id).Service} planned");
                    if (issue==null) House=null;
                    break;
                case Action.Reinforce:
                case Action.Fortify:
                case Action.HelpWork:
                    var house=House;
                    House=null;
                    if (house==null || house.Collapsed) break;
                    if (action==Action.HelpWork)
                    {
                        var work=HouseWork(house);
                        bool joined=work!=null && Order(new(Request.Help){Ticket=work.Ticket,Teams=Selection}).Ok;
                        if (joined) Mark(work.Focus);
                        Result(joined?null:"No work available to join","Helping at "+house.Name);
                    }
                    else Occupy(house,action==Action.Fortify,infantryOnly:true);
                    break;
                case Action.Structure:
                    var held = Game.Structures[id];
                    if (!Minimal && (SelectedBuilder!=null || held.CanAdapt && held.Service==null) && Keyboard.current?.shiftKey.isPressed!=true)
                    {
                        OpenHouse(held);
                        break;
                    }
                    if (!SelectGarrison(held,Keyboard.current?.shiftKey.isPressed==true))
                    {
                        BeginNavigation();
                        Rig.Frame(held.Center);
                    }
                    break;
                case Action.Overview:
                    BeginNavigation();
                    Rig.Overview();
                    break;
                case Action.Enemy:
                    BeginNavigation();
                    Rig.Frame(Game.Foe.Sites[id].Position);
                    break;
                case Action.Pause:
                    if (Lan.Active) Lan.Clock(!Lan.Paused,Lan.Speed);
                    if (!Lan.Guest) Paused=!Paused;
                    break;
                case Action.Sound: ChangePreference(Prefs.Mute,Muted?0:1); break;
                case Action.SettingsPage:
                    if (Menu==Panel.Main) Push(Panel.Options);
                    Prefs.Page=id;
                    break;
                case Action.CycleResolution: CycleMode(Prefs.Size,id); break;
                case Action.CycleRefresh: CycleMode(Prefs.Refresh,id); break;
                case Action.Preset:
                    Prefs.SetPreset(id);
                    SavedOptions.Save();
                    ApplyOptions();
                    video.Apply(false);
                    break;
                case Action.SetPreference: ChangePreference(Prefs.Rows[id/10],id%10); break;
                case Action.Defaults: ChangePreference(null,-1); break;
                case Action.Speed:
                    // Zero is the saved fast-forward shortcut; explicit HUD
                    // choices are local to this match, including while paused.
                    float speed=id==HalfSpeed ? .5f : id==0 ? (MatchSpeed==1 ? Prefs.Fast.Value : 1) : Mathf.Clamp(id,1,MaxSpeed);
                    if (Lan.Active) Lan.Clock(Lan.Paused,speed);
                    if (!Lan.Guest) MatchSpeed=speed;
                    break;
                case Action.Guide: Push(Panel.Guide); break;
                case Action.GuidePage: if ((uint)id<3) GuidePage=id; break;
                case Action.Menu: Push(Panel.Pause); break;
                case Action.Options: Push(Panel.Options); break;
                case Action.Setup: Push(Panel.Setup); break;
                case Action.WhatsNew:
                    if (Menu==Panel.Main || (Menu==Panel.Updates && !Installer.Busy))
                    {
                        hud.SelectNews(0);
                        Push(Panel.WhatsNew);
                    }
                    break;
                case Action.NewsTopic:
                    if (Menu==Panel.WhatsNew) hud.SelectNews(id);
                    break;
                case Action.Updates:
                    if (Menu==Panel.Main) Push(Panel.Updates);
                    break;
                case Action.Later:
                    if (Menu==Panel.Main) Updates.MarkOfferSeen();
                    break;
                case Action.AutoDownload:
                    if (Menu==Panel.Updates && !Installer.Busy) Installer.Toggle();
                    break;
                case Action.GetUpdate:
                    // A displayed Cancel must never become Install when a download finishes.
                    if (Menu!=Panel.Updates || Installer.Busy || id!=(int)Updates.State) break;
                    Installer.Abort();
                    switch (Updates.State)
                    {
                        case DesktopUpdate.Phase.Ready: Installer.Begin(Updates); break;
                        case DesktopUpdate.Phase.Available: Updates.Download(); break;
                        case DesktopUpdate.Phase.Downloading: Installer.CancelDownload(Updates); break;
                        case DesktopUpdate.Phase.Current:
                        case DesktopUpdate.Phase.Failed: Updates.Check(); break;
                    }
                    break;
                case Action.ReleasePage:
                    if (Menu==Panel.Updates && !Application.isBatchMode)
                        Application.OpenURL("https://github.com/izadoesdev/Siltline/releases/latest");
                    break;
                case Action.Lan:
                    if (Menu!=Panel.Main || !LanLink.Supported) break;
                    soloMap=district;
                    soloRules=Setup;
                    Lan.Browse();
                    Push(Panel.Lan);
                    break;
                case Action.LanRetry:
                    if (Menu!=Panel.Lan || Lan.Stage!=LanStage.Failed) break;
                    if (Lan.CanRetry) Lan.Retry();
                    else Lan.Browse();
                    break;
                case Action.LanScan:
                    if (Menu!=Panel.Lan) break;
                    if (Lan.Stage==LanStage.Failed) Lan.Browse();
                    else if (Lan.Stage==LanStage.Browse) Lan.Rescan();
                    break;
                case Action.LanCopy:
                    if (Menu==Panel.Lan) hud.CopyLanAddress();
                    break;
                case Action.LanAddress:
                case Action.LanPaste:
                case Action.LanClear:
                    if (Menu!=Panel.Lan || Lan.Stage!=LanStage.Browse) break;
                    if (action==Action.LanPaste) Lan.PasteAddress();
                    if (action==Action.LanClear) Lan.ClearAddress();
                    hud.FocusLanAddress();
                    break;
                case Action.LanPage:
                    if (Menu==Panel.Lan && Lan.Stage==LanStage.Browse) hud.LanPage(id);
                    break;
                case Action.LanHost:
                    if (Menu!=Panel.Lan || Lan.Stage!=LanStage.Browse) break;
                    Lan.ConfigureHost();
                    Push(Panel.Setup);
                    break;
                case Action.LanJoin:
                    if (Menu==Panel.Lan && Lan.Stage==LanStage.Browse) Lan.Join(Lan.Address);
                    break;
                case Action.LanChoose:
                    if (Menu==Panel.Lan) Lan.JoinOffer(hud.DisplayedLanHost(id));
                    break;
                case Action.LanStart: Lan.Start(Prefs.StartPaused.Enabled); break;
                case Action.LanSide:
                    if ((uint)id>=Lan.Seats.Count || !Lan.Seats[id].Connected) break;
                    if (Lan.Hosting) Lan.SetSide(id,-Lan.Seats[id].Side);
                    else if (id==Lan.LocalSeat) Lan.RequestSide(-Lan.LocalSide);
                    break;
                case Action.LanReady:
                    // HUD actions carry the displayed revision. Direct commands use the current roster.
                    if (Menu==Panel.Lan && Lan.Guest && Lan.Stage==LanStage.Ready && (id==0 || id==hud.LanReadyId))
                        Lan.SetReady(!Lan.Seats[Lan.LocalSeat].Ready);
                    break;
                case Action.LanKick: if (Lan.Hosting && id>0) Lan.Kick(id); break;
                case Action.LanSettings:
                    if (!Lan.Hosting || !Lan.Lobby) break;
                    district=Lan.Map;
                    Setup=Lan.Rules;
                    Push(Panel.Setup);
                    break;
                case Action.Rival:
                    if (Menu==Panel.Setup && ValidDifficulty(id))
                        Setup=Setup.With(rival:(Difficulty)id);
                    break;
                case Action.ChooseFaction:
                    if (Menu==Panel.Setup && (uint)id<=(uint)Faction.FreeTowns)
                        Setup=Setup.With(alderFaction:(Faction)id);
                    break;
                case Action.ChangeMode: Setup=Setup.With(mode:(BattleMode)id); break;
                case Action.Duration: Setup=Setup.With(minutes:id); break;
                case Action.TownGoal: Setup=Setup.With(townTarget:id); break;
                case Action.Stock: Setup=Setup.With(supplies:id); break;
                case Action.District: SelectDistrict(id); break;
                case Action.Deploy:
                    if (Lan.Hosting)
                    {
                        dialogs.Pop();
                        hud.MenuFocus=0;
                        if (Lan.Stage==LanStage.Idle) Lan.Host(district,Setup);
                        else Lan.Configure(district,Setup);
                        break;
                    }
                    SavedOptions.Write("District",(int)district);
                    SavedOptions.Write("BattleMode",(int)Setup.Mode);
                    SavedOptions.Write("BattleMinutes",Setup.Minutes);
                    SavedOptions.Write("TownTarget",Setup.TownTarget);
                    SavedOptions.Write("BattleSupplies",Setup.Supplies);
                    SavedOptions.Write("RivalCommand",(int)Setup.Rival);
                    SavedOptions.Write("AlderFaction",(int)Setup.AlderFaction);
                    SavedOptions.Save();
                    if (Game.Ticks == 0 && Game.Rules.Equals(Setup) && Game.Map.Layout.Id==district)
                    {
                        Rig.EndTitleShot();
                        SetRoot(Panel.Field);
                        BeginBattle();
                    }
                    else Load(Setup,Panel.Field);
                    break;
                case Action.Leave: Push(Panel.Leave); break;
                case Action.Main:
                    if (Lan.Stage!=LanStage.Idle) EndLan();
                    else Load(Setup,Panel.Main);
                    break;
                case Action.Quit:
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                    break;
                case Action.CancelProduction:
                    Result(Order(new(Request.Refund){Ticket=id}).Error,"Order cancelled / resources refunded");
                    break;
                case Action.Fleet:
                    Result(Order(new(Request.Fleet)).Error,$"Convoy truck ordered / {Game.Own.ConvoySeconds}s at {Game.Sites[0].Name}");
                    break;
                case Action.WatchPreset:
                case Action.PostTeam:
                    var request=(Role)id;
                    var ring=hud.Outpost;
                    if (ring==null)
                    {
                        if (hud.WatchJob==null && (Mode!=Tool.Build || Construction!=Works.Outpost)) break;
                        var shown=hud.DisplayedWatch;
                        var teams=action==Action.WatchPreset ? shown : PostRoster.Empty.With(request,true);
                        bool add=action==Action.PostTeam && !shown.Has(request);
                        string watchError;
                        if (hud.WatchJob!=null)
                            watchError=Order(new(Request.Watch,flag:add){Ticket=hud.WatchJob.Ticket,Watch=teams}).Error;
                        else
                        {
                            var chosen=Watch.With(teams,add);
                            watchError=Game.WatchError(chosen);
                            if (watchError==null) Watch=chosen;
                        }
                        Result(watchError,Skirmish.WatchSummary(hud.WatchJob?.Watch ?? Watch,Game.Own.Faction));
                        break;
                    }
                    if (!Game.Own.Offers(request)) break;
                    if (!Game.Own.CanRecruit(request))
                    {
                        ShowRequirement(ResearchNode.RequiredFor(request));
                        break;
                    }
                    bool enable=!hud.DisplayedWatch.Has(request);
                    Result(Order(new(Request.PostTeam,value:(int)request,flag:enable){Site=ring}).Error,enable ?
                        $"{Profile.Roster[id].NameFor(Game.Own.Faction)} requested for {ring.Name}" : $"{Profile.Roster[id].NameFor(Game.Own.Faction)} request cancelled at {ring.Name}");
                    break;
                case Action.Buy:
                    var model=Profile.Orders[id];
                    var role=model.Family;
                    if (!Game.Own.Offers(model)) break;
                    if (!Game.Own.CanRecruit(role))
                    {
                        ShowRequirement(ResearchNode.RequiredFor(role));
                        break;
                    }
                    var buy=BattleOrder.Recruit(model,hud.Station);
                    var post=buy.Site;
                    string route=post!=null ? $"{post.Parent?.Name} to {post.Name}" : Game.DepotName;
                    Result(Order(buy).Error,$"{Game.Own.UnitName(model)} / {route} / {Game.Own.DispatchSeconds(role)}s");
                    break;
                case Action.TrenchShape:
                    if (Mode==Tool.Build && Construction==Works.Trench && !DiggingIn && !Dragging &&
                        (uint)id<=(uint)TrenchShape.Straight)
                    {
                        Shape=(TrenchShape)id;
                        Message=null;
                    }
                    break;
                case Action.Trench: BeginBuild(Works.Trench); break;
                case Action.ForwardBase: BeginBuild(Works.ForwardBase); break;
                case Action.Clinic: BeginBuild(Works.Clinic); break;
                case Action.Rally:
                    if (Game.HasRally)
                    {
                        Order(new(Request.ClearRally));
                        Cancel();
                        Result(null,"Rally cleared. New units will wait at "+Game.DepotName);
                    }
                    else BeginTool(Tool.Rally);
                    break;
                case Action.Regroup:
                    int sent=0;
                    foreach (var squad in Selection)
                    {
                        if (!Game.CanOrder(squad) || !squad.Stats.Human || squad.Busy ||
                            squad.Posted) continue;
                        if (SquadCenter(squad,out var at) && Order(new(Request.Move,squad){Point=at}).Ok) ++sent;
                    }
                    Result(sent==0 ? "Select infantry outside buildings and trenches" : null,
                        sent==1 ? "Squad regrouping" : $"{sent} squads regrouping");
                    break;
                case Action.LocateStray:
                    LocateStray();
                    break;
                case Action.Unload:
                    Unload();
                    break;
                case Action.Halt:
                    foreach (var g in Selection) Order(new(Request.Hold,g));
                    Cancel();
                    break;
                case Action.All:
                    Cancel();
                    ++selectionRevision;
                    Selection.Clear();
                    SelectedPerson = -1;
                    foreach (var g in Game.OwnGroups)
                        if (Game.CanOrder(g) && !g.Busy) Selection.Add(g);
                    break;
                case Action.Frame:
                    BeginNavigation();
                    Vector2 center = Vector2.zero;
                    foreach (var g in Selection) center += g.Position;
                    Rig.Frame(Selection.Count > 0 ? center/Selection.Count : Game.Own.Sites[0].Position);
                    break;
                case Action.Restart: if (!Lan.Active) Push(Panel.Confirm); break;
                case Action.Confirm:
                    if (Lan.Active) { EndLan(); break; }
                    district=Game.Map.Layout.Id;
                    Load(Game.Rules,Panel.Field,train:Training.Active);
                    break;
                case Action.Back: Back(); break;
            }
        }

        // Pick an occupied point, not a centroid that might lie in a wall or river.
        // One distant member (even the leader) shouldn't drag everyone back.
        bool SquadCenter(Group squad,out Vector2 center)
        {
            center=default;
            float best=float.PositiveInfinity;
            for (int i=0;i<squad.Reports.Length;i++)
            {
                var candidate=Game.FriendlyMotion(squad,i,1);
                if (candidate.Health is Condition.Dead or Condition.Unable) continue;
                float cost=0;
                for (int j=0;j<squad.Reports.Length;j++)
                {
                    var other=Game.FriendlyMotion(squad,j,1);
                    if (other.Health is not (Condition.Dead or Condition.Unable))
                        cost+=Vector2.Distance(candidate.Position,other.Position);
                }
                if (cost>=best || !Game.Map.PassableGoal(candidate.Position,Travel.Foot)) continue;
                best=cost;
                center=candidate.Position;
            }
            return best<float.PositiveInfinity;
        }

        void LocateStray()
        {
            Group found=null;
            int member=-1;
            float farthest=0;
            foreach (var squad in Selection.Count==0 ? Game.OwnGroups : Selection)
            {
                if (!Game.CanOrder(squad) || !squad.Stats.Human || !SquadCenter(squad,out var center)) continue;
                for (int i=0;i<squad.Reports.Length;i++)
                {
                    var p=Game.FriendlyMotion(squad,i,1);
                    float distance=(p.Position-center).sqrMagnitude;
                    if (p.Health==Condition.Dead || distance<=farthest) continue;
                    farthest=distance;
                    found=squad;
                    member=i;
                }
            }
            if (found==null) { Notify("No separated members found"); return; }
            Choose(found,false);
            Act(Action.Person,member);
            Notify($"{found.Call} / {found.Reports[member].Name} / {Mathf.Sqrt(farthest):0} m from squad");
        }

        void SelectNumber(int slot)
        {
            Cancel();
            string key=(slot+1).ToString();
            foreach (var g in Game.OwnGroups)
            {
                if (g.Party>=0 || g.Archived(Game.Ticks) || g.Number!=key) continue;
                Act(Action.Group,g.Id);
                return;
            }
        }

        void RefreshSelection()
        {
            int revision=selectionRevision;
            for (int i=Selection.Count-1;i>=0;i--)
            {
                var group=Selection[i];
                if (!group.Safe && !group.Archived(Game.Ticks) && group.Riding==null) continue;
                ++selectionRevision;
                if (Aiming) ReleasePointer();
                if (i==0) SelectedPerson=-1;
                Training.SelectionPruned(group);
                if (group.Riding is Group vehicle && Game.CanOrder(vehicle) && !Selection.Contains(vehicle))
                    Selection[i]=vehicle;
                else Selection.RemoveAt(i);
            }
            if (revision!=selectionRevision) ValidateOrderTool();
        }

        void Choose(Group g, bool additive)
        {
            ++selectionRevision;
            if (Aiming) ReleasePointer();
            House=null;
            if (following) BeginNavigation(keepMap:true);
            SelectedPerson = -1;
            if (!additive) Selection.Clear();
            if (g == null || g.ReportedAt < 0 || g.Safe || g.Archived(Game.Ticks)) return;
            if (!Selection.Remove(g)) Selection.Add(g);
            SelectSound();
        }

        // A click on a unit in the field picks it, Shift toggles it, and a
        // second click soon after picks every unit of that kind in view.
        void Click(Group g, bool shift)
        {
            g=g.Riding ?? g;
            float now = Time.unscaledTime;
            bool twice = !shift && g == lastClicked && now-lastClickAt < Prefs.DoubleClick.Value*.001f;
            if (twice) SelectKind(g);
            else Choose(g, shift);
            // Ending Follow releases the old gesture during Choose. Only a fresh plain tap starts a pair.
            lastClicked = !shift && !twice && First==g ? g : null;
            lastClickAt = now;
        }

        void SelectKind(Group picked)
        {
            SelectedPerson = -1;
            Selection.Clear();
            if (picked.ReportedAt >= 0 && !picked.Safe) Selection.Add(picked);
            for (int i = 0; i < View.VisibleGroups; ++i)
            {
                var g = Game.OwnGroups[i];
                if (g == picked || g.Role != picked.Role || !Game.CanOrder(g)) continue;
                var p = Rig.Lens.WorldToScreenPoint(View.Anchor(g));
                if (hud.Exposed(p)) Selection.Add(g);
            }
            SelectSound();
        }

        bool CanAim()
        {
            foreach (var g in Selection)
                if (Game.CanDirectFire(g)) return true;
            return false;
        }

        void ForceTarget(VisibleEnemy enemy)
        {
            var order=Order(new(Request.ForceTarget,value:enemy.Key){Teams=Selection});
            if (order.Pending)
            {
                if (Mode==Tool.ForceTarget) targetRequest=Lan.LastSubmission;
                Notify(FieldHud.WaitingForHost);
                return;
            }
            if (order.Ok)
            {
                if (Mode==Tool.ForceTarget) Cancel();
                Mark(enemy.Motion.Position);
            }
            string label="Target  /  "+enemy.Stats.NameFor(Game.Foe.Faction);
            Result(order.Error,label+order.Detail,priority:true);
        }

        void FireDiscipline(bool toggle)
        {
            if (!CanAim()) { Result("Select an armed unit",null); return; }
            if (Mode!=Tool.Select || Aiming || Dragging) Cancel();
            var order=Order(new(toggle ? Request.HoldFire : Request.FireAtWill,flag:toggle){Teams=Selection});
            if (order.Pending) { Notify(FieldHud.WaitingForHost); return; }
            Result(order.Error,(order.HoldingFire ? "Holding fire" : "Fire at will")+order.Detail);
        }

        Group Pick(Vector2 point)
        {
            float best = float.PositiveInfinity;
            float minimum = hud.Scale * 17;
            int height = Rig.Lens.pixelHeight;
            Group nearest = null;
            for (int i = 0; i < View.VisibleGroups; ++i)
            {
                var g = Game.OwnGroups[i];
                if (!hud.CanMark(g)) continue;
                float size = g.Stats.Human ? 1.46f : FieldView.Radius(g)*.92f;
                float reach = Mathf.Max(minimum, height * size / Rig.Span);
                for (int m = 0; m < g.Reports.Length; ++m)
                {
                    if (!g.Reports[m].OnField) continue;
                    Vector3 basePos = View.Member(g, m);
                    var pos = Rig.Lens.WorldToScreenPoint(basePos + Vector3.up*1.14f);
                    float dist = (point-(Vector2)pos).sqrMagnitude;
                    if (dist >= best || dist > reach*reach || !hud.Exposed(pos)) continue;
                    nearest = g;
                    HoveredMember=!Rig.Wide && g.Stats.Human ? m : -1;
                    best = dist;
                }
            }
            return nearest;
        }

        void SelectBox(bool additive)
        {
            SelectedPerson = -1;
            if (!additive) Selection.Clear();
            Rect rect = Rect.MinMaxRect(Mathf.Min(Pointer.x, DragStart.x), Mathf.Min(Pointer.y, DragStart.y),
                Mathf.Max(Pointer.x, DragStart.x), Mathf.Max(Pointer.y, DragStart.y));
            for (int i = 0; i < View.VisibleGroups; ++i)
            {
                var g = Game.OwnGroups[i];
                if (!Game.CanOrder(g) || Selection.Contains(g)) continue;
                if (hud.CounterOverlaps(g.Id,rect))
                {
                    Selection.Add(g);
                    continue;
                }
                for (int m = 0; m < g.Reports.Length; ++m)
                {
                    if (!g.Reports[m].OnField) continue;
                    var pos = Rig.Lens.WorldToScreenPoint(View.Member(g, m)+Vector3.up);
                    if (!rect.Contains(pos) || !hud.Exposed(pos)) continue;
                    Selection.Add(g);
                    break;
                }
            }
            if (First != null) SelectSound();
        }

        void Mark(Vector2 point)
        {
            Marker = point;
            Pulse = .84f;
        }

        // FOBs have foundations but no enterable Structure. Give units and
        // garrisons first pick, then accept the same footprint used for building.
        int? BaseUnder(Vector2 point)
        {
            for (int i=0;i<Game.Sites.Count;i++)
            {
                var site=Game.Sites[i];
                if (site.Type!=Works.ForwardBase || site.Lost) continue;
                if (new TrenchHub(site.Plan,site.Position,site.Yaw,site.Side).Contains(point,0)) return i;
            }
            return null;
        }

        // The building whose walls are under the cursor: the ray is tested at
        // several heights, so pointing at a roof picks the building, not the
        // ground behind it.
        internal Structure StructureUnder(Vector2 screen) => StructureUnder(Game.Map,Rig.Lens.ScreenPointToRay(screen));

        internal static Structure StructureUnder(Battlefield map,Ray ray)
        {
            const float margin=.15f;
            var origin=ray.origin.Ground();
            var normal=Vector2.Perpendicular(ray.direction.Ground()).normalized;
            float vertical=Mathf.Min(-1e-4f,ray.direction.y);
            foreach (var b in map.Structures)
            {
                if (b.Collapsed) continue;
                // Every roof sample lies on the same ground line. Both half
                // extents together bound the padded footprint at any yaw.
                if (Mathf.Abs(Vector2.Dot(b.Center-origin,normal))>b.Half.x+b.Half.y+2*margin) continue;
                float floor=map.Natural(b.Center), height=b.Height;
                for (float h=.3f; h<=height; h+=1.3f)
                {
                    float t=(floor+h-ray.origin.y)/vertical;
                    if (b.Contains(ray.GetPoint(t).Ground(),margin)) return b;
                }
            }
            return null;
        }

        bool SelectGarrison(Structure b, bool additive)
        {
            bool any = false;
            foreach (var g in Game.OwnGroups)
            {
                if (g.Garrison != b.Id || !Game.CanOrder(g)) continue;
                if (!any && !additive) Selection.Clear();
                if (!Selection.Contains(g)) Selection.Add(g);
                any = true;
            }
            if (any)
            {
                SelectedPerson = -1;
                SelectSound();
            }
            return any;
        }

        internal Group SelectedBuilder => BestBuilder(Blueprint.Of(Works.Fortify));

        Group BestBuilder(Blueprint plan)
        {
            Group best=null;
            foreach (var g in Selection)
                if (Game.CanOrder(g) && plan.CanBuild(g.Role) &&
                    (best==null || plan.Rate(g.Role)>plan.Rate(best.Role))) best=g;
            return best;
        }

        internal Assignment HouseWork(Structure house)
        {
            foreach (var job in Game.WorksInProgress) if (job.Building==house) return job;
            return null;
        }

        void OpenHouse(Structure house)
        {
            if (hud.Station!=null) hud.Fold();
            House=house;
            HousePointer=Pointer;
            ReleasePointer();
        }

        void PreviewOccupation(Vector2 point)
        {
            // Orders can reserve posts between ticks. Remote orders bypass Order here.
            if (!Lan.Active && trenchSelection.Count==Selection.Count &&
                trenchPreviewAt.Equals((Game.Ticks,point,Game.Map.RefugeTerrain)))
            {
                int i=0;
                while (i<Selection.Count && Selection[i]==trenchSelection[i]) ++i;
                if (i==Selection.Count) return;
            }
            TrenchNeeded=Game.PlanOccupation(Selection,point,TrenchPlaces);
            trenchSelection.Clear();
            if (TrenchNeeded==0 || Lan.Active) return;
            trenchPreviewAt=(Game.Ticks,point,Game.Map.RefugeTerrain);
            trenchSelection.AddRange(Selection);
        }

        void TakeTrench(bool run,Vector2 heading=default)
        {
            if (!TrenchFits)
            {
                Result(TrenchNeeded==0 ? "Choose a dug trench" : TrenchPlaces.Count==0 ? "No free positions within reach" :
                    $"Only {TrenchPlaces.Count} of {TrenchNeeded} places free / Extend the trench or select fewer troops",null);
                return;
            }
            var receipt=Order(new(Request.Occupy,flag:run){Teams=Selection,Path=TrenchPlaces,Heading=heading});
            if (!receipt.Ok) { Result(receipt.Error,null); return; }
            if (Mode==Tool.Occupy) Cancel();
            Mark(TrenchPlaces[0]);
            Result(null,$"Occupy trench  /  {TrenchNeeded} infantry"+(run ? "  /  Run" : ""));
        }

        // Only an explicit fortify order spends supplies or singles out a crew.
        public void Occupy(Structure b, bool fortify = false, bool infantryOnly = false)
        {
            if (fortify)
            {
                var crew = SelectedBuilder;
                if (crew == null) { Notify("Select available infantry to fortify "+b.Name); return; }
                string error = Order(new(Request.Fortify,crew){House=b,Teams=Selection}).Error;
                if (error == null) Mark(b.Door);
                Result(error,$"{crew.Call} fortifying {b.Name}  /  {Structure.Price} supplies");
                return;
            }
            if (First == null) { Notify(b.Name+" / Select infantry to hold it"); return; }
            int holding = 0, people = 0;
            string unit = null;
            foreach (var g in Selection)
            {
                if (!Game.CanOrder(g) || (infantryOnly && !g.Stats.Human)) continue;
                if (g.Stats.Human ? Order(new(Request.Garrison,g){House=b}).Ok : Order(new(Request.Move,g){Point=b.Door}).Ok)
                {
                    ++holding;
                    unit ??= g.Call;
                    if (g.Stats.Human) people += g.Reports.Length;
                }
            }
            if (holding > 0) Mark(b.Door);
            Result(holding == 0 ? "Cannot reach "+b.Name : null,
                (holding == 1 ? unit : holding+" units")+(people > 0 ? " to hold " : " to the door of ")+b.Name+
                (people > b.Capacity ? $"  /  {b.Capacity} posts, the rest in cover outside" : ""));
        }

        // Alt/Option + right-click: every selected mortar team fires on the
        // point. False when none is selected, so the click means what it did.
        bool FireMission(Vector2 at)
        {
            int mortars=0, sent=0;
            string error=null, unit=null;
            foreach (var g in Selection)
            {
                if (g.Role!=Role.Mortar) continue;
                ++mortars;
                string refused=Order(new(Request.Mission,g){Point=at}).Error;
                if (refused!=null) { error=refused; continue; }
                ++sent;
                unit??=g.Call;
            }
            if (mortars==0) return false;
            if (sent>0)
            {
                Mark(at);
                if (Mode==Tool.AimMission) Cancel();
            }
            Result(sent>0 ? null : error,(sent==1 ? unit : sent+" mortars")+" / Fire mission / "+Game.Location(at));
            return true;
        }

        // Keep infantry in the rank even when only vehicle slots are drawn.
        internal Vector2 MoveSlot(int i,Vector2 destination,Vector2 arrival)
        {
            int columns = Mathf.CeilToInt(Mathf.Sqrt(Selection.Count));
            int rows = Mathf.CeilToInt((float)Selection.Count/columns);
            var forward=arrival==Vector2.zero ? Rig.North : arrival.normalized;
            var right=arrival==Vector2.zero ? Rig.Right : -Vector2.Perpendicular(forward);
            // Leave room for two 3.5 m groups so Alongside doesn't displace
            // the second destination out of the chosen rank.
            float spacing=arrival==Vector2.zero ? 6.5f : 7.5f;
            int row = i / columns;
            int width = Mathf.Min(columns, Selection.Count-row*columns);
            Vector2 offset = right*(i%columns-(width-1)*.5f) + forward*(row-(rows-1)*.5f);
            return Game.Map.Size.Clamp(destination)+offset*spacing;
        }

        public void Issue(Vector2 destination,bool run=false,Vector2 arrival=default,bool flag=false)
        {
            if (First == null) { Notify("Select a group first"); return; }
            destination = Game.Map.Size.Clamp(destination);
            int sent = 0, runners = 0;
            LanSession.MoveBatch moves=null;
            string failure=null;
            for (int i = 0; i < Selection.Count; ++i)
            {
                var receipt=Order(new(Request.Move,Selection[i],flag:run){Point=MoveSlot(i,destination,arrival),Heading=arrival});
                if (!receipt.Ok) { failure??=receipt.Error; continue; }
                if (receipt.Pending) Lan.TrackMove(ref moves,Selection.Count);
                ++sent;
                if (run && Selection[i].Stats.Human) ++runners;
            }
            if (sent > 0) Mark(destination);
            bool needsFoot=flag && VehiclesOnly;
            if (moves!=null)
            {
                moves.Error=failure;
                Notify(needsFoot ? "Order sent to host  /  Only infantry can hold flags" : "Order sent to host",needsFoot);
                return;
            }
            if (sent < Selection.Count) Notify(sent==0 ?
                (Lan.Guest ? failure : "No valid ground here / choose a bank or bridge") :
                $"{sent} of {Selection.Count} moves confirmed  /  Check the route");
            else
            {
                string detail=needsFoot ? "  /  Only infantry can hold flags" :
                    runners==0 ? "" : runners==sent ? "  /  Run" : "  /  Infantry run";
                Notify((sent==1?First.Call:sent+" units")+" to "+Game.Location(destination)+detail,needsFoot);
            }
            OrderSound(sent==Selection.Count);
        }
    }
}
