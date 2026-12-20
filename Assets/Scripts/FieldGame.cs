using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Siltline
{
    public enum Tool { Select, Build, Rally, Occupy, AimMission, AirStation, ForceTarget, Patrol, DroneStrike, FieldPoint }
    public enum Panel { Field, Main, Setup, Options, Pause, Guide, Confirm, Leave, Report, Loading, Lan, Updates, WhatsNew }
    public enum Action
    {
        Ground, Block, Map, Group, Person, Base, CycleBase, Pause, Speed, Speaker, Guide, Recruit, Buy,
        Trench, ForwardBase, Clinic, Rally, Halt, All, Frame, Back, Restart, Confirm, Build, Chart, Traffic,
        Overview, LocateBase, Structure, Tab, Blueprint, Enemy, Unit, Inspect, Fleet, CancelProduction,
        Regroup, LocateStray,
        Menu, Setup, Options, Leave, Main, Quit, Deploy, ChangeMode, Duration, Stock, Rival, District, TownGoal,
        SettingsPage, SetPreference, Defaults, Preset, CycleResolution, CycleRefresh, Route, Man, Town, TownLabel,
        Reinforce, Fortify, UndoPoint, DismissHouse, Adapt, PostTeam, HireRunner, PlanWatch, WatchPreset,
        CareTeam, SendToCare, CarePage, LocateTeam, SupplyPost, SupplyGroup, PinLayer, QuickSupply, EditSupply, SupplyZoom, SupplyOrder, SupplyView,
        MapLayer, SupplyUnit, SupplySite, SupplyStep, SupplyPage, CancelSupply, SendSupply, FindGround, Care, Posture,
        DigIn, RosterPage, Outpost, Extend, SapPost, OccupyTrench, AimMission, FindDrone, Patrol,
        FindReport, VisitReport, NextAlert, ReturnView, ReportFilter, ToggleRoster, ToggleScore, ToggleUnit, Suppress,
        Lan, LanHost, LanChoose, LanJoin, LanStart, LanRetry, LanPreset, LanTeams, LanFaction, LanSide, LanReady, LanKick, LanSettings, Updates, GetUpdate, AutoDownload, ReleasePage, WhatsNew, NewsTopic,
        GuidePage, Training, ChooseFaction, AirView, Infrared, AirContact, AirStrike, RecallAir, AirZoom, AirCenter,
        AirCycle, AirTrack, AirScope,
        TrenchShape, Support, RefundOnly,
        Later, LanScan, LanCopy, LanPaste, LanClear, LanPage, LanAddress, ForceTarget, HoldFire, FireAtWill, Muster, Unload, VoteYes, VoteNo, RepeatBuild, FitNearby, WorkSite, SendWorkers, CancelWork, ReportScroll, Delivery, RadioRange,
        AddSupplyTruck, DroneStrike, MapInset, FieldOrders, FieldPick, Stealth, Withdraw, GuideTopic
    }

    public sealed partial class FieldGame : MonoBehaviour
    {
        internal readonly LanSession Lan=new();
        readonly MatchSharing sharing=new();
        internal MatchWatch Diagnostics { get; private set; }
        internal DesktopUpdate Updates { get; private set; }
        internal DesktopInstall Installer { get; private set; }
        MatchRules soloRules;
        bool sentRequest;
        ILanOrder targetRequest;
        internal bool TargetPending => targetRequest?.State==LanOrderState.Pending;

        public Skirmish Game { get; private set; }
        public FieldView View { get; private set; }
        public FieldCamera Rig { get; private set; }
        public readonly List<Group> Selection = new List<Group>();
        int selectionRevision;
        readonly List<Group>[] controlGroups=new List<Group>[9];
        readonly List<Group> recalled=new();
        int groupSide, lastGroup=-1;
        float lastGroupAt;
        public readonly Dictionary<int,Sighting> Picture = new Dictionary<int,Sighting>();
        public Tool Mode { get; private set; }
        // Local menus can cover a running battle. Its result replaces the whole stack.
        readonly Stack<Panel> dialogs = new();
        internal Panel Root { get; private set; }
        public Panel Menu => dialogs.Count==0 ? Root : dialogs.Peek();
        internal bool AtTitle => Root==Panel.Main;
        internal int GuidePage { get; private set; }
        internal bool ControlSettings => Menu==Panel.Options && Prefs.Rows==Prefs.Controls;
        internal Training Training { get; private set; }
        public MatchRules Setup { get; private set; }
        internal Preferences Prefs { get; private set; }
        public bool MenuMotion => Prefs.Motion.Enabled;
        public float MenuTime { get; private set; }
        bool soloPaused;
        float soloSpeed=1;
        public bool Paused => Lan.Active ? Lan.Paused : soloPaused;
        // Action ids 1..4 retain their literal speeds; zero is the shortcut.
        internal const int HalfSpeed=-1, MaxSpeed=4;
        public float MatchSpeed => Lan.Active ? Lan.Speed : soloSpeed;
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
        Site hoveredSite;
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
        bool OverHouse => House!=null && hud.OnHouse(Pointer);
        internal bool PreviewUpgrade { get; private set; }
        internal Vector2 HousePointer { get; private set; }
        internal bool DiggingIn { get; private set; }
        internal Group SelectedSappers => Selection.Count==1 && Game.CanSap(First) ? First : null;
        internal Group Sappers { get; private set; }
        public Structure Conversion { get; private set; }
        internal bool RepeatBuild { get; private set; }
        internal bool FitNearby { get; private set; }
        ILanOrder buildRequest;
        bool repeatAfterReply;
        Vector2? chainEnd;
        Vector2 submittedAt;
        bool defenceLocked, placementLocked;
        internal bool BuildPending => buildRequest?.State==LanOrderState.Pending;
        // Gun pits and bunkers (and outposts, built as bunkers) face +z.
        public int Front => Plan.Model is "MGNest" or "Bunker" or "Outpost" ? 1 : -1;
        // The path being drawn for a line of work, and the job under the cursor.
        const float SampleStep = 2.4f;
        public readonly List<Vector2> Path = new(40);
        readonly List<Vector2> drawing = new(40);
        readonly List<Vector2> trenchPreview = new(24);
        internal readonly List<Vector2> AccessRoute = new(12);
        internal int AccessLength { get; private set; }
        internal bool FreePlacement => Mode==Tool.Build && Construction!=Works.Trench && !CommandHeld && Keyboard.current?.vKey.isPressed==true;
        readonly List<Vector2> corners=new(8);
        internal TrenchShape Shape { get; private set; }
        internal bool Linking => corners.Count>0;
        internal TrenchEnd From, To;
        internal bool Fitted => Mode==Tool.Build && !Plan.Line && Conversion==null &&
            (BuildPoint-(Dragging ? DigFrom : WorldMouse)).sqrMagnitude>.01f;
        internal List<Vector2> PreviewRoute { get; private set; }
        internal float PreviewMetres { get; private set; }
        internal int PreviewLength => Mathf.CeilToInt(PreviewMetres);
        public Assignment HoveredWork { get; private set; }
        internal readonly List<Vector2> TrenchPlaces=new();
        readonly List<Group> trenchSelection=new();
        (int tick,Vector2 point,(int,int,int) terrain) trenchPreviewAt;
        internal int TrenchNeeded { get; private set; }
        internal bool TrenchFits => TrenchNeeded>0 && TrenchPlaces.Count==TrenchNeeded;
        internal bool ShowTrench => TrenchNeeded>0 && (Mode==Tool.Occupy || aimTrench || Pulse<=0);
        internal Vector2 MissionPoint => Game.Map.Size.Clamp(hud.OverChart(Pointer) ? hud.ToMap(Pointer) : WorldMouse);
        internal bool PickingPoint => Mode is Tool.AimMission or Tool.Patrol or Tool.DroneStrike or Tool.FieldPoint;
        internal bool ShiftHeld => Keyboard.current?.shiftKey.isPressed==true;
        bool CanPatrol => Selection.Count==1 && SelectedPerson<0 && First.Role==Role.Drone && First.Scouting && Game.CanOrder(First);
        internal bool MissionSmoke => ShiftHeld;
        const string NoSmoke="No smoke rounds  /  Release Shift to fire";
        internal string MissionError(Vector2 point) => MissionSmoke && !First.Stats.CanScreen ? NoSmoke : Game.MissionError(First,point);
        bool CanPickTarget => Selection.Count==1 && SelectedPerson<0 && Game.CanOrder(First) && Profile.Indirect(First.Role);
        public Group First => Selection.Count > 0 ? Selection[0] : null;
        internal bool CanHelp => AnyOrderable(static g=>g.Stats.Human || g.Role==Role.Mole);
        internal bool HasCombatInfantry => AnyOrderable(static g=>g.Stats.CanCapture);
        internal bool HasInfantry => AnyOrderable(static g=>g.Stats.Human);
        List<Group> SelectedExcavator => First?.Role==Role.Mole ? new List<Group>{First} : null;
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
        (MissingResource resource,int balance) shortage;
        (int slot,int count) groupNotice;
        bool draggingMap, panningMap, frameMap, following, focusTransition, steering;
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
        District district=District.RedSalt,soloDistrict;
        internal District SelectedDistrict => Lan.Lobby && Menu!=Panel.Setup ? Lan.Map : district;
        Vale layout;
        internal Vale SelectedLayout => layout?.Id==SelectedDistrict ? layout : (layout=Vale.Load(SelectedDistrict));
        internal int NextRival { get; private set; }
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
        // the main thread on a present. Solo keeps the same pacing on focus
        // changes to avoid a hitch when switching back and forth.
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void MacFramePacing()
        {
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=Application.isBatchMode ? -1 : 15;
        }

#endif
        int appliedLimit=int.MinValue;
        void Pace(bool focused)
        {
            if (Application.isBatchMode || !focused && !Lan.Active) return;
            // A minimized LAN window may stop receiving display callbacks.
            // Keep polling and ticking on a timer until the window returns.
            int limit=focused ? Prefs.Frames.Value : 30;
            if (limit==appliedLimit) return;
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
            // Direct-to-field fixtures predate the menu and exercise base conquest.
            bool fixture=SavedOptions.Check && !SavedOptions.Flag("-check-menus") &&
                !SavedOptions.Flag("-check-flow") && !SavedOptions.Flag("-check-towns") && !SavedOptions.Flag("-check-redsalt") && !SavedOptions.Flag("-check-foundry") &&
                !SavedOptions.Flag("-check-lan") && !SavedOptions.Flag("-check-updates");
            district=Vale.Normalize((District)SavedOptions.Read("BattleDistrict",(int)District.RedSalt));
            int mode=fixture ? (int)BattleMode.Conquest : SavedOptions.Read("BattleMode",(int)BattleMode.TownControl);
            int rival=SavedOptions.Read("RivalCommand",(int)Difficulty.Veteran);
            int faction=SavedOptions.Read("AlderFaction",0);
            Setup = new MatchRules((BattleMode)Mathf.Clamp(mode,0,(int)BattleMode.TownControl),
                Mathf.Clamp(SavedOptions.Read("BattleMinutes",15),5,MatchRules.MaxMinutes),
                Mathf.Clamp(SavedOptions.Read("BattleSupplies",100),100,MatchRules.MaxSupplies),
                ValidDifficulty(rival) ? (Difficulty)rival : Difficulty.Veteran,
                SavedOptions.Read("TownTarget",Town.Standard),
                alderFaction:(uint)faction<MatchRules.FactionCount ? (Faction)faction : Faction.Union);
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
            // Only the same district with the same starting yards can reuse ground geometry.
            using var survey=world && Game.Map.Layout.Id==district && Game.Map.Layout.Armies==rules.TeamCount
                ? View.DetachSurvey() : null;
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
                sounds=null;
                Rig.Detach();
                Rig=null;
                ambience.Ear.ClearField();
                Game=null;
                Selection.Clear();
                ClearControlGroups();
                Picture.Clear();
                hoveredSite=null;
                Hovered=null;
                HoveredStructure=House=null;
                HoveredWork=null;
                trenchSelection.Clear();
                ResetBuild();
                hud.ClearBattle();
                world.gameObject.SetActive(false);
                Destroy(world.gameObject);
                yield return "Clearing the field";
                // Let Destroy finish, then reclaim the old grids before allocating the new map.
                if (loading!=null) System.GC.Collect();
            }
            else
            {
                foreach (var step in FieldWarmup.Run()) yield return step;
            }
            world = new GameObject("Match").transform;
            world.SetParent(transform, false);
            LoadStage=1;
            yield return "Mapping the roads";
            var selected=SelectedLayout;
            // A new chance for the rival's choices each battle; checks play a fixed one.
            Game = new Skirmish(selected,rules,Lan.NeedsBuild ? Lan.Seed : Application.isBatchMode ? 0 : System.Environment.TickCount);
            ambience.Reset(Game.Map);
            // Each LAN player sees and commands from their own side.
            if (Lan.NeedsBuild) Game.Viewer=Lan.LocalSide;
            NextRival=0;
            Game.Notice += Notify;
            Rig = new FieldCamera(lens, Game.Map, Game.Viewer);
            if (Game.ForwardObjective(Game.Viewer) is Town districtGoal)
            {
                var patrol=Game.OwnGroups[0].Position;
                Rig.Frame(Vector2.Lerp(patrol,districtGoal.Center,.48f),Vector2.Distance(patrol,districtGoal.Center)+Town.SearchRadius*1.5f);
            }
            else if (rules.Deadline>0)
            {
                // Open on the first trip, including the unit that must make it.
                bool pickup=rules.Mode==BattleMode.Holdout;
                var start=pickup && Game.Viewer==1 ? Game.Own.Yard : Game.OwnGroups[0].Position;
                var goal=(pickup ? Game.Wells : Game.Viewer==1 ? Game.Towns[1] : Game.EastGate).Center;
                Rig.Frame(Vector2.Lerp(start,goal,.56f),Vector2.Distance(start,goal)+Town.SearchRadius*1.5f);
            }
            EndVisits();
            Rig.Halt();
            LoadStage=2;
            yield return "Preparing the landscape";
            View = new FieldView(Game, world) { Foley=ambience.Foley };
            LoadStage=3;
            yield return "Surveying the valley";
            foreach (var step in View.Build(survey)) yield return step;
            sounds = new FieldAudio(Game, world) { Ear=ambience.Ear };
            Voices = new SquadVoices(Game, world);
            ApplyOptions();
            marks = new FieldMarks(this, world);
            hud.PinLayer(MapLayer.Field);
            hud.ResetPanels();
            hud.Tab = 0;
            SetRoot(destination);
            Mode = Tool.Select;
            targetRequest=null;
            soloSpeed=1;
            soloPaused=following=false;
            Minimal = false;
            SelectedPerson = -1;
            MenuTime = remainder = Pulse = toastTime = 0;
            SetPhase(0);
            TrenchNeeded=0;
            TrenchPlaces.Clear();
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
            FieldAudio.MasterVolume = Prefs.Mute.Enabled ? 0 : Prefs.Volume.Factor;
            AudioListener.volume = SavedOptions.Check ? 0 : FieldAudio.MasterVolume;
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

        void NotifyBlueprintPick() => Sounds.BlueprintPick();
        void NotifyPlacementSnap(bool rotation) => Sounds.PlacementSnap(rotation);
        void NotifyPlacementUndo() => Sounds.PlacementUndo();
        void NotifyPlacementBlocked() => Sounds.PlacementBlocked();
        void NotifyPlacementCommit(Vector2 at)
        {
            Sounds.PlacementCommit(Construction);
            View.Effects.SiteCommit(FieldEffects.GroundPoint(Game.Map,at),Plan.Radius);
        }

        void BeginBattle()
        {
            Diagnostics.BeginMatch(Game,Voices);
            if (!Lan.Active) soloPaused=Prefs.StartPaused.Enabled;
            else Notify(!Lan.Versus ? "LAN co-op / Every player commands this company" :
                "LAN / You command FOB "+MatchRules.TeamName(Lan.LocalSide));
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
                if (Lan.Stage==LanStage.Idle) { district=soloDistrict; Lan.Browse(); }
                else { district=Lan.Map; Setup=Lan.Rules; }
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
            Setup=soloRules;
            district=soloDistrict;
            Lan.Dispose();
            if (AtTitle) SetRoot(Panel.Main);
            else Load(Setup,Panel.Main);
        }

        void UpdateLan(out int steps,out double advanceMs)
        {
            var stage=Lan.Stage;
            Lan.Poll();
            // Advance also accrues credit on idle frames. Time only queued work, after polling.
            long started=Lan.HasUpdates ? Timings.Cpu : 0;
            steps=Lan.Advance(Time.unscaledDeltaTime);
            advanceMs=started!=0 ? Elapsed(ref started) : 0;
            if (Lan.NeedsBuild)
            {
                district=Lan.Map;
                Setup=Lan.Rules;
                Load(Setup,Panel.Lan);
                return;
            }
            if (Lan.Stage==LanStage.Failed && Menu!=Panel.Lan) SetRoot(Panel.Lan);
            if (Lan.Active && Menu==Panel.Lan)
            {
                SetRoot(Panel.Field);
                BeginBattle();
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
            Rig?.Detach();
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
            Dragging = draggingMap = panningMap = false;
            hud?.CancelTruckDrag();
            pressedUnit = -1;
            lastClicked = null;
            lastGroup=-1;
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
            var chosen=hud.Alert(serial,lastAlert,newestAlert,out int head);
            if (chosen.Position is not Vector2 point)
            {
                Notify(serial==0 ? "No alerts with a location yet" : "That report has left the log");
                return;
            }
            Visit(point,hud.ReportText(chosen),hud.ReportAge(chosen));
            if (serial==0) { newestAlert=head; lastAlert=chosen.Serial; }
        }

        void Visit(Vector2 point,string label,string age)
        {
            var origin=beforeReports ?? (Rig.Focus,Rig.Span);
            BeginNavigation(SelectedPerson);
            beforeReports=origin;
            if (hud.Dispatches) hud.Fold();
            Rig.Frame(point);
            Mark(point);
            Training.VisitedReport();
            Notify($"{label}  ·  {age}  ·  Shift+N to return",true);
        }

        // Focus and pause messages only mark a transition. Whether the window has
        // focus is read fresh every frame in Update, so a message that never
        // arrives can't leave the controls switched off while the game is in front.
        void OnApplicationFocus(bool focused)
        {
            BeginFocusTransition();
            // Back to full-rate drawing as early in the frame as Unity tells us.
            if (focused) UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1;
            else if (Lan.Active) Pace(false);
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
        bool ModifierOrder => Prefs.Modifier.Enabled && CommandHeld && Mouse.current?.leftButton.wasPressedThisFrame==true;

        bool AirShortcut(Keyboard k) => k.yKey.wasPressedThisFrame && (InAir || !k.altKey.isPressed);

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
            Pace(Application.isFocused);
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
            var previousMode=Mode;
            bool waitingForBuild=BuildPending;
            bool wasPaused=Paused;
            int beforeNetwork=Game.Ticks;
            int beforeSelection=selectionRevision;
            int guestSteps=0;
            double guestMs=0;
            if (Lan.Stage!=LanStage.Idle)
            {
                UpdateLan(out guestSteps,out guestMs);
                if (loading!=null) return;
                if (guestSteps!=0) RefreshSelection();
                // A reply can replace the entire view before input. Discard
                // presses aimed at the old controls on this frame.
                if (InAir || airRequest!=null || Mode==Tool.AirStation) SyncAir();
            }
            if (buildRequest!=null && !BuildPending)
            {
                var state=buildRequest.State;
                buildRequest=null;
                if (state==LanOrderState.Applied) FinishPlacement(repeatAfterReply,chainEnd,submittedAt);
                else if (state!=LanOrderState.Cleared)
                {
                    PriorityMessage=true;
                    NotifyPlacementBlocked();
                }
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
                if (!focused && !Modal && !Lan.Active && Prefs.FocusPause.Enabled) soloPaused=true;
                BeginFocusTransition();
                if (recording) Debug.Log($"Siltline focus: {(focused ? "back" : "lost")} at {Time.realtimeSinceStartup:F1} s");
            }
            if (focusTransition) ResetSessionInput(focused);
            // Throttle drawing separately from updates while the window is away.
            Away = !focused;
            int interval = focused ? 1 : BackgroundInterval();
            if (UnityEngine.Rendering.OnDemandRendering.renderFrameInterval != interval)
                UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = interval;
            // The pointer and keys still belong to the previous screen on a LAN transition.
            bool acceptInput = !arriving && Menu==before && focused && !focusTransition &&
                (Root!=Panel.Field || Game.Winner==0) &&
                (before!=Panel.Lan || beforeLan==Lan.MenuRevision) &&
                previousMode==Mode && waitingForBuild==BuildPending && beforeAir==(InAir,Mode==Tool.AirStation) && beforeSelection==selectionRevision;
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
            if (groupSide!=Game.Viewer) ClearControlGroups();
            NoteFrame(!acceptInput);
            if (keyboard!=null && keyboard.f8Key.wasPressedThisFrame) Diagnostics.Mark();
            steering = false;
            // Local controls and solo play discard the window switch interval.
            float dt = arriving || focusTransition ? 0 : Mathf.Min(Time.deltaTime, .05f);
            bool resumed = focusTransition;
            focusTransition = false;
            if (toastTime > 0 && (toastTime -= dt) <= 0) Message = null;
            Pulse = Mathf.Max(0, Pulse - dt);
            var mouse = Mouse.current;
            var previousPointer=Pointer;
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
                new DrawerKeys(keyboard,Rig.SpinLocked) : default;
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
                bool covered=drawers.Chart ||
                    (drawers.Recruit || drawers.Build || drawers.Traffic) && hud.OverDrawer(Pointer);
                if (covered && Rig.Grabbing) Rig.CancelNavigation();
                bool blockPointer=hud.ExpandedMap ?
                    draggingMap || !currentLayout || !hud.OverChart(Pointer) ||
                    hud.SupplyOpen && hit.action is not (Action.Map or Action.SupplySite or Action.SupplyUnit) : overPanel;
                bool turnWheel=Rig.SpinLocked && readKeys && keyboard.shiftKey.isPressed && !OverHud && !covered &&
                    !Dragging && !Rig.Grabbing && !BuildPending && mouse!=null && mouse.scroll.ReadValue().y!=0;
                var navigation=Rig.Update(navigationTime,covered || blockPointer || turnWheel,
                    draggingMap || Dragging || Aiming || !InAir && ModifierOrder,hud.ExpandedMap || InAir);
                if (turnWheel && Rig.PanelWheel!=0)
                {
                    held=BuildYaw+15*Mathf.Clamp(Rig.PanelWheel,-1,1);
                    NotifyPlacementSnap(true);
                }
                if (hud.Dispatches && hud.OverDrawer(Pointer) && Rig.PanelWheel!=0)
                    hud.ScrollReports(Rig.PanelWheel);
                if (InAir) SteerAir(navigation,navigationTime,overPanel);
                if (hud.SupplyOpen && !draggingMap) hud.SteerSupply(navigation,navigationTime);
                if (hud.DistrictOpen && !draggingMap && !covered)
                {
                    bool heldPan=panningMap && mouse!=null && mouse.middleButton.isPressed && !blockPointer;
                    panningMap=heldPan || navigation.Grab && mouse.middleButton.wasPressedThisFrame;
                    bool press=mouse!=null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame);
                    hud.SteerDistrict(navigation,navigationTime,heldPan ? Pointer-previousPointer : Vector2.zero,press);
                }
                else panningMap=false;
                if (Rig.Steered && draggingMap) ReleasePointer();
                steering = Rig.Steered || draggingMap;
                if (Rig.Steered) following = false;
            }
            else
            {
                if (Live && interrupt) Rig.ReadWheel(mouse,dt,overPanel:true);
                if (Root==Panel.Field && !InAir && !hud.SupplyOpen) Rig.RefitField();
            }
            var ground=currentLayout ? Rig.Intersect(Pointer) : Rig.Focus;
            bool panning=Rig.Grabbing || Pointer==previousPointer && ground!=WorldMouse;
            WorldMouse=ground;
            bool selecting = !wasModal && !InAir && Mode == Tool.Select;
            bool inspectBuilding=!wasModal && !InAir && Mode is Tool.Select or Tool.ForceTarget;
            var pick=inspectBuilding && !OverHud ? View.Pick(this,Pointer) : default;
            hoveredSite=pick.site;
            HoveredMember=selecting && !Rig.Wide && pick.group?.Stats.Human==true ? pick.member : -1;
            Hovered = !selecting ? null :
                fieldLabel && hit.action == Action.Unit ? Game.OwnGroups[hit.value] : pick.group;
            Conversion=Mode==Tool.Build && Plan.CanRefit && !OverHud && !wasModal ? StructureUnder(Dragging?DragStart:Pointer) : null;
            if (Conversion!=null && (Construction==Works.Bunker ? Conversion.Model!="MGNest" || FreePlacement : !Conversion.CanAdapt))
                Conversion=null;
            PreviewUpgrade=House is { Model:"MGNest" } && hit.action==Action.Adapt && hit.value==(int)Works.Bunker;
            HoveredWork = selecting && !OverHud && pick.group==null && pick.enemy==null && hoveredSite==null ?
                Game.WorkAt(WorldMouse) : null;
            HoveredStructure = !inspectBuilding ? null :
                hit.action == Action.Structure ? Game.Structures[hit.value] :
                OverHud ? null : pick.house ?? HoveredWork?.Building;
            // A roof or label may project outside the job's ground footprint.
            if (selecting && HoveredStructure != null && HoveredWork?.Building != HoveredStructure)
                HoveredWork=HouseWork(HoveredStructure);
            var display=(InAir,Minimal);
            var controls=(hud.OpenPanel,hud.Tab,hud.UnitDetails,Prefs.Page,GuidePage,hud.GuideTopic,Mode,corners.Count,House,First);
            int drawnSelection=selectionRevision;
            var inspection=(SelectedPerson,Following);
            bool pauseRequested=false;
            if (readKeys) KeyboardOrders(keyboard,drawers,ref pauseRequested);
            else if (Live && keyboard!=null && !InAir && CommandHeld) NumberKeys(keyboard,bind:true);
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
                controls==(hud.OpenPanel,hud.Tab,hud.UnitDetails,Prefs.Page,GuidePage,hud.GuideTopic,Mode,corners.Count,House,First);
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
            if (focused && Menu==Panel.Main && Installer.Error!=null) Act(Action.Updates);
            // Space and a click on the same displayed button mean one toggle.
            if (pauseRequested && wasPaused==Paused) Act(Action.Pause);
            // Recorded before the loading screen returns early, so a long frame
            // while the field is being prepared is caught too.
            if (recording) Recorder.Record(Rig, focused, Live, Following, Modal, resumed, arriving);
            if (loading!=null) return;

            PreviewRoute=null;
            PreviewMetres=0;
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
            else if (!OverHud) PreviewLine();
            else Invalid=null;
            if (Mode==Tool.Build || searchIndex!=0) SuggestPlot();
            bool locked=Mode==Tool.Build && !OverHud && !Modal && !BuildPending && Conversion==null &&
                (Plan.Line ? Construction==Works.Trench ? From.Attached || To.Attached : defenceLocked : UsingPlot || From.Attached);
            if (locked && !placementLocked) NotifyPlacementSnap(false);
            placementLocked=locked;
            // Focus, menus and guest acknowledgements never stop the LAN clock.
            // Bound a host catch-up frame to eight ticks at 4x, like a guest.
            bool stopped=Paused || (Lan.Active ? Game.Winner!=0 : !focused || Modal);
            bool receiving=Lan.Active && Lan.Guest;
            float clockDt=Lan.Active && !arriving && (!focused || resumed) ? Mathf.Min(Time.deltaTime,.1f) : dt;
            float elapsed=stopped ? 0 : clockDt*MatchSpeed;
            long started=Timings.Cpu;
            StepsThisFrame=guestSteps;
            if (receiving)
            {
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
            // Recall prunes a binding, but losses can reach us before the next recall.
            if (Message!=null && groupNotice.count>0 && (controlGroups[groupNotice.slot] is not { } bound ||
                bound.Count!=groupNotice.count || bound.Exists(static g=>LeftField(g))))
                Message=null;
            if (Message==WithdrawalSent && !Selection.Exists(g=>g.Pending && g.Purpose==MovePurpose.Withdraw))
                Message=null;
            if (Message!=null && shortage.resource!=MissingResource.None && Balance(shortage.resource)!=shortage.balance)
                Message=null;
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
            SimulationMs = guestMs+Elapsed(ref started);
            Timings.Add(Timings.Part.Simulation,SimulationMs);
            RefreshSelection();
            if (Hovered?.Riding!=null) Hovered=null;
            if (House!=null && (House.Collapsed || Modal || Minimal || Mode!=Tool.Select))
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
            // Keep a cutaway open over the person it revealed. Don't lift new
            // roofs as the street passes under a stationary cursor during a pan.
            var roof=HoveredStructure ?? pick.cutaway;
            bool lift=roof!=null && (!panning && HoveredStructure!=null || OpenRoofs.Contains(roof.Id));
            OpenRoofs.Clear();
            if (House!=null) OpenRoofs.Add(House.Id);
            if (lift) OpenRoofs.Add(roof.Id);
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
            long stage=Timings.Lap(Timings.Part.SelectionCamera,started);
            // The last tick can open the results panel. Prime the field ear
            // before any of the view's contact offers, including the late pass.
            stopped|=Modal;
            AudioListener.pause=stopped;
            ambience.Update(Game,Rig,Phase,stopped,Muted || FieldAudio.MasterVolume<=0,Fast,View.Effects);
            stage=Timings.Lap(Timings.Part.Ambience,stage);
            if (!InAir && hud.SupplyOpen && !Modal) hud.PrepareSupplyShot(remainder/Skirmish.Step);
            Rig.Covered=hud.DistrictOpen && !Minimal && !Modal && !InAir && !Away;
            View.Display(Rig.Lens,elapsed,Phase,remainder/Skirmish.Step,Picture,OpenRoofs,owner:this);
            stage=Timings.Lap(Timings.Part.PreGround,stage);
            Voices.Update(stopped);
            stage=Timings.Lap(Timings.Part.Speech,stage);
            View.Ghost(Mode == Tool.Build && Conversion==null && !OverHud && !Modal ? Plan : null,BuildPoint,PreviewRoute,BuildYaw,Invalid == null);
            if (Aiming)
            {
                if (aimTrench || AimHeading==Vector2.zero) View.ClearArrivals();
                else View.ShowArrivals(this);
            }
            Timings.Lap(Timings.Part.Preview,stage);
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
        long poseEnd, contactsStart;
        // Resolve both visual and audible departures from the final pose.
        internal void RenderDepartures()
        {
            poseEnd=Timings.Now;
            float fraction=remainder/Skirmish.Step;
            View.RenderEffects(Rig.Lens,Phase,fraction,OpenRoofs);
            long shakeStart=Timings.Now;
            if (!InAir) Rig.Shake(View.Jolt);
            long audioStart=Timings.Lap(Timings.Part.Shake,shakeStart);
            sounds.Listen(Rig,MatchSpeed,fraction,View.Burning);
            contactsStart=Timings.Lap(Timings.Part.FieldAudio,audioStart);
        }

        // Charge the complete late pass once, excluding the gap after Update.
        internal void FinishFrame(long lateStart)
        {
            // FitFeet supplies its start only after drawing contacts and flushing Foley.
            Timings.Lap(Timings.Part.ContactsFoley,contactsStart);
            Timings.Add(Timings.Part.FitFeet,(poseEnd-lateStart)*Timings.ToMs);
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
            shortage=default;
            groupNotice=default;
            Message=sentRequest && !priority ? "Order sent to host" : text;
            PriorityMessage=priority;
            toastTime = Prefs.Notices.Value;
        }

        int Balance(MissingResource resource) => resource==MissingResource.Supplies ? (int)Game.Supplies : Game.Personnel;

        // A shortfall quotes the balance at the instant of the rejected purchase.
        void TrackShortfall(OrderCheck quote)
        {
            if (quote.Shortage && quote.Error==Message) shortage=(quote.Missing,Balance(quote.Missing));
        }

        void Result(string error, string success, bool priority=false, bool sound=true)
        {
            Diagnostics.Result(error);
            Notify(error ?? success,priority && !sentRequest);
            if (sound) OrderSound(error == null);
        }

        internal Receipt Order(BattleOrder order)
        {
            bool staffing=order.Kind is Request.Watch or Request.Medic or Request.HireRunner ||
                hud.InspectedJob!=null && order.Kind is (Request.Help or Request.CancelWork);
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
            if (Mode!=Tool.Select || Dragging || draggingMap || Aiming || OverHouse || hud.SupplyOpen || Rig.Grabbing ||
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
                string error=Game.BoardError(squad,vehicle,free);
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
            bool manage=selected==null && (!hud.DisplayedDispatch || Game.Serving(site,group)!=null);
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
            public readonly bool Rotate,Recruit,Chart,Unload,Build,Traffic;

            public DrawerKeys(Keyboard k,bool placing)
            {
                bool r=k.rKey.wasPressedThisFrame;
                Rotate=r && placing;
                Recruit=r && !placing;
                Chart=k.mKey.wasPressedThisFrame;
                Unload=k.uKey.wasPressedThisFrame && k.shiftKey.isPressed;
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
                    else if (GuidePage==1 && k.upArrowKey.wasPressedThisFrame) hud.MoveGuideTopic(-1);
                    else if (GuidePage==1 && k.downArrowKey.wasPressedThisFrame) hud.MoveGuideTopic(1);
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
                    if (k.f1Key.wasPressedThisFrame) Act(Action.Guide);
                    else if (step!=0) Act(Action.SettingsPage,(Prefs.Page+step+Prefs.Pages.Length)%Prefs.Pages.Length);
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
                if (hud.BackFromSupply()) return;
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
            if (Mode==Tool.Build && (Linking || Dragging) && k.backspaceKey.wasPressedThisFrame)
            {
                Act(Action.UndoPoint);
                return;
            }
            if (Mode==Tool.Build && Plan.Line && !DiggingIn && !Dragging && !BuildPending && !OverHud &&
                (Construction==Works.Trench ? Shape==TrenchShape.Drawn && k.vKey.wasPressedThisFrame : k.cKey.wasPressedThisFrame))
            {
                PinCorner(Construction==Works.Trench ? WorldMouse : Drawn()[^1]);
                return;
            }
            if (k.f1Key.wasPressedThisFrame) { Act(Action.Guide); return; }
            if (k.uKey.wasPressedThisFrame && !ShiftHeld && !k.altKey.isPressed &&
                Mode is Tool.Select or Tool.Patrol && CanPatrol && !Aiming && !Dragging && !draggingMap)
            {
                Act(Action.Patrol);
                return;
            }
            if (k.f2Key.wasPressedThisFrame)
            {
                ReleasePointer();
                Minimal=!Minimal;
                if (Minimal) hud.Fold();
                return;
            }
            if (drawers.Rotate)
            {
                held=BuildYaw+90;
                NotifyPlacementSnap(true);
            }
            else if (drawers.Recruit) Act(Action.Recruit);
            NumberKeys(k,bind:false);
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
            if (!hud.SupplyOpen && k.kKey.wasPressedThisFrame && (CanFieldOrder || k.shiftKey.isPressed))
            {
                Act(k.shiftKey.isPressed ? Action.Stealth : Action.FieldOrders);
                return;
            }
            if (!hud.SupplyOpen && k.pKey.wasPressedThisFrame)
            {
                Act(k.shiftKey.isPressed ? Action.FireAtWill : Action.ForceTarget);
                return;
            }
            if (!hud.SupplyOpen && k.slashKey.wasPressedThisFrame) { Act(Action.HoldFire); return; }
            if (k.fKey.wasPressedThisFrame) Act(Action.Frame);
            if (Mode==Tool.Select && !hud.SupplyOpen)
            {
                if (drawers.Unload) Act(Action.Unload);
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
            if (k.xKey.wasPressedThisFrame) Act(k.shiftKey.isPressed && !hud.SupplyOpen ? Action.Withdraw : Action.Halt);
            if (k.tKey.wasPressedThisFrame) Act(Action.Blueprint,(int)Works.Trench);
            if (k.bKey.wasPressedThisFrame) Act(Action.Blueprint,(int)Works.ForwardBase);
            if (k.hKey.wasPressedThisFrame) Act(Action.Blueprint,(int)Works.Clinic);
            if (!hud.SupplyOpen && k.gKey.wasPressedThisFrame) Act(Action.Rally);
            if (k.oKey.wasPressedThisFrame) Act(Action.Enemy,NextRival);
            if (Mode == Tool.Build && !Plan.Line)
            {
                int turn=(k.eKey.isPressed?1:0)-(k.qKey.isPressed?1:0);
                if (turn!=0)
                {
                    held=BuildYaw+turn*75*Mathf.Min(Time.unscaledDeltaTime,.05f);
                    if (k.eKey.wasPressedThisFrame || k.qKey.wasPressedThisFrame) NotifyPlacementSnap(true);
                }
            }
            if ((k.deleteKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame) && HoveredWork != null)
                Order(new(Request.CancelWork){Ticket=HoveredWork.Ticket});
            if (k.homeKey.wasPressedThisFrame) Act(Action.LocateBase);
            if (k.backquoteKey.wasPressedThisFrame) Act(Action.Overview);
            if (drawers.Chart) Act(Action.Chart);
            if (drawers.Build) Act(Action.Build);
            if (drawers.Traffic) Act(Action.Traffic);
            if (Mode!=Tool.Build && k.iKey.wasPressedThisFrame && First != null && InspectionCurrent)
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

        // A tilted lens can see a roof in front of the ground under the pointer.
        internal int AirGroundKey(Vector2 terrain)
        {
            var lens=Rig.Lens;
            if (!lens.pixelRect.Contains(Pointer)) return -1;
            var ray=lens.ScreenPointToRay(Pointer);
            var end=terrain.World(Game.Map.Elevation(terrain));
            var point=StructureUnder(Game.Map,ray,end,out float depth)!=null ? ray.GetPoint(depth).Ground() : terrain;
            return Skirmish.StrikePointKey(point);
        }

        // Only the displayed Strike control or Enter fires.
        void PickAirGround()
        {
            if (!InAir || AirPending || Game.Own.Air.Strike==AirStrike.Inbound) return;
            ClearAirContact();
            if (Game.Own.Air.Strike!=AirStrike.Ready) return;
            int key=AirGroundKey(WorldMouse);
            if (!Skirmish.TryStrikePoint(key,out var aim)) { Notify("Choose a point on the battlefield",true); return; }
            if (Game.StrikeError(Game.Own,key,out _) is string error) { Notify(error,true); return; }
            Debug.Assert(Skirmish.StrikePointKey(aim)==key);
            AirSelection=key;
            Message=null;
            SelectSound();
        }

        void MouseOrders(Mouse mouse, (Action action, int value) hit, bool fieldLabel, ref bool pauseRequested)
        {
            if (hit.action is (Action.VoteYes or Action.VoteNo) && mouse.leftButton.wasPressedThisFrame)
            {
                ReleasePointer();
                pauseRequested=false;
                if (!mouse.rightButton.wasPressedThisFrame) Act(hit.action,hit.value);
                return;
            }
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
            bool click = mouse.leftButton.wasPressedThisFrame;
            bool order = mouse.rightButton.wasPressedThisFrame || ModifierOrder;
            if (House!=null && order)
            {
                // Only a field destination can both dismiss inspection and receive the order.
                bool panel=OverHouse || OverHud && !fieldLabel && !hud.OverChart(Pointer);
                House=null;
                if (panel) return;
            }
            // A sidebar destination replaces the popup on the first click.
            if (House!=null && click && hit.action is Action.Menu or Action.Back or Action.ToggleRoster or Action.ToggleScore or Action.ToggleUnit or Action.Chart or Action.MapLayer or
                Action.Traffic or Action.Build or Action.Recruit or Action.Support or Action.Tab or Action.Town or Action.TownLabel or Action.LocateBase or Action.Delivery or
                Action.Group or Action.Unit or Action.Person or Action.Inspect or Action.Care or Action.Outpost or Action.Base or Action.Structure or
                Action.FieldPick or Action.FieldOrders or Action.Withdraw or Action.Stealth)
                House=null;
            if (House!=null && click && hit.action is not (Action.Pause or Action.Speed))
            {
                if (OverHouse && hit.action==Action.Block) return;
                if (OverHouse && hit.action is (Action.Reinforce or Action.Fortify or Action.Man or Action.Route or Action.Adapt or Action.WorkSite or Action.DismissHouse))
                    Act(hit.action,hit.value);
                else House=null;
                return;
            }
            if (order)
            {
                if (Game.Winner != 0) return;
                if (Mode==Tool.Build && !BuildPending && (Linking || Dragging)) { Act(Action.UndoPoint); return; }
                if (Modal || Mode != Tool.Select || Dragging || draggingMap) { Cancel(); return; }
                if (hit.action is Action.Buy or Action.Fleet or Action.AddSupplyTruck or Action.RefundOnly)
                {
                    int ticket=hit.action==Action.RefundOnly ? hit.value : hit.action==Action.AddSupplyTruck ?
                        hud.SupplyRefund : hud.RefundFor(hit.value,hit.action==Action.Fleet);
                    if (ticket!=0) Act(Action.CancelProduction,ticket);
                    return;
                }
                // Supply uses its own destinations. Inspection must never move the hidden field selection.
                if (hud.SupplyOpen || hud.HitUnitCard || hit.action is Action.MapInset or Action.Tab or Action.Blueprint or Action.Extend or Action.SapPost or Action.Delivery) return;
                bool shift = k != null && k.shiftKey.isPressed;
                bool fortify = k != null && k.altKey.isPressed;
                if (fortify && MissionShortcut(hit,fieldLabel) is Vector2 aim && FireMission(aim)) return;
                if (!shift && !fortify && Selection.Count==1 && Game.CanHaul(First))
                {
                    var group=hit.action is Action.Group or Action.Unit ? Game.OwnGroups[hit.value] : Hovered;
                    var site=hit.action is Action.Base or Action.Outpost or Action.Route ?
                        Game.Sites[hit.value] : HoveredStructure?.Service ?? hoveredSite;
                    if (Game.CanSupplyGroup(group)) { OrderSupply(null,group,First); return; }
                    if (Game.CanSupplyTo(site) && site!=Game.Sites[0]) { OrderSupply(site,null,First); return; }
                }
                var work=hit.action is Action.WorkSite or Action.PlanWatch ? Game.Own.WorkByTicket(hit.value) :
                    !OverHud ? HoveredWork : null;
                if (!fortify && work!=null && CanHelp)
                {
                    SendWorkers(work);
                    return;
                }
                if (BoardTarget(hit) is Group vehicle)
                {
                    bool stopping=Game.PickupStop(vehicle);
                    var (sent,total,error)=BoardSquads(vehicle,issue:true);
                    if (sent>0) Mark(vehicle.Position);
                    string status=sent!=total ? $"{sent} of {total} squads boarding {vehicle.Call}  /  {error}" :
                        stopping ? $"{vehicle.Call}  /  Stopping for pickup" : $"Boarding {vehicle.Call}";
                    Result(sent==0 ? error : null,status,priority:true);
                    return;
                }
                if (!shift && !fortify && !OverHud && CanAim() &&
                    hud.EnemyUnderPointer(out _) is VisibleEnemy target)
                {
                    ForceTarget(target);
                    return;
                }
                if (hit.action == Action.Map) Issue(hud.ToMap(Pointer),shift);
                else if (hit.action is Action.Town or Action.TownLabel)
                {
                    var town=Game.Towns[hit.value];
                    Issue(town.Center,shift,town:town,outer:OuterStreets);
                }
                else if (hit.action==Action.Enemy)
                {
                    var site=hud.EnemySite(hit.value);
                    Issue(site.Position,shift,site:site);
                }
                else if (hit.action is Action.Group or Action.Unit)
                    Issue(UnitPoint(hit.value),shift);
                else if (hit.action is Action.Base or Action.LocateBase)
                {
                    var site=Game.Sites[hit.value];
                    Issue(site.Position,shift,site:site);
                }
                else if (hit.action is Action.Outpost or Action.Care && Game.Sites[hit.value].Host is Structure host)
                    Occupy(host,fortify,infantryOnly:HasInfantry);
                else if (HoveredStructure!=null)
                    Occupy(HoveredStructure,fortify,infantryOnly:HasInfantry);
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
                if (PickingPoint && !Modal && (!OverHud || hud.OverChart(Pointer)))
                {
                    if (Mode==Tool.FieldPoint) PlaceFieldOrder(MissionPoint);
                    else if (Mode==Tool.DroneStrike)
                    {
                        int contact=hud.DiveTarget(out var divePoint);
                        if (Game.DiveError(First,contact,out _) is string refusal)
                        {
                            Result(refusal,null);
                            TrackShortfall(OrderCheck.Cost(Game.Own,Skirmish.DivePrice));
                            return;
                        }
                        var dive=Order(new(Request.DroneStrike,First,contact){Ticket=First.DroneLaunch});
                        if (dive.Ok) { Cancel(); Mark(divePoint); }
                        Result(dive.Error,"Dive committed");
                    }
                    else if (Mode==Tool.Patrol)
                    {
                        var point=MissionPoint;
                        var patrolReceipt=Order(new(Request.Patrol,First,flag:ShiftHeld){Point=point,Ticket=First.Issued});
                        if (patrolReceipt.Ok) { Cancel(); Mark(point); }
                        Result(patrolReceipt.Error,(ShiftHeld ? "Drone hover  /  " : "Drone orbit  /  ")+Game.Location(point));
                    }
                    else FireMission(MissionPoint);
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
                    if (hud.SupplyOpen || hud.ZoomedDistrict) hud.StartMapDrag(Pointer);
                    else
                    {
                        BeginNavigation(keepMap:true);
                        frameMap = Rig.Span > 180;
                    }
                    draggingMap = true;
                }
                // Only clicking the same category closes it. Z and R still cycle.
                else if (hit.action is Action.Tab or Action.Recruit)
                {
                    int tab=hit.action==Action.Recruit ? 2 : hit.value;
                    if (hud.Keys && hud.Tab==tab) Back();
                    else Act(Action.Tab,tab);
                }
                else if (hit.action==Action.Pause) pauseRequested=true;
                else if (OverHud && !unit) Act(hit.action, hit.value);
                else if (!Modal && !BuildPending)
                {
                    pressedUnit = unit ? hit.value : -1;
                    boxStarted=false;
                    Dragging = true;
                    DragStart = Pointer;
                    DigFrom = WorldMouse;
                    rotatingSite=false;
                    Path.Clear();
                    Path.Add(WorldMouse);
                }
            }
            if (Dragging && Mode==Tool.Build && !OverHud && Plan.Line) TraceLine();
            if (Dragging && Mode==Tool.Build && !OverHud && !Plan.Line && (Pointer-DragStart).sqrMagnitude>144)
            {
                if (!rotatingSite) { DigFrom=BuildPoint; rotatingSite=true; NotifyPlacementSnap(true); }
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
                if (hud.SupplyOpen || hud.ZoomedDistrict)
                {
                    if (!hud.DragChart(Pointer) && !hud.SupplyOpen && released)
                    {
                        BeginNavigation(keepMap:true);
                        Rig.Center(hud.ToMap(Pointer),Rig.Span>180);
                    }
                }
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
                else if (Minimal && Hovered!=null) Click(Hovered,shift);
                else if (!shift && HoveredWork!=null && (HoveredWork.Type==Works.Outpost || HoveredStructure==null && Hovered==null))
                    Act(HoveredWork.Type==Works.Outpost ? Action.PlanWatch : Action.WorkSite,HoveredWork.Ticket);
                else if (!shift && HoveredStructure is { Collapsed:false } building &&
                    (Hovered==null || Hovered.Garrison==building.Id))
                {
                    if (building.Service is { Type:Works.Clinic or Works.Outpost, Lost:false } site && site.Side==Game.Viewer)
                        Act(site.Type==Works.Clinic ? Action.Care : Action.Outpost,Game.Sites.IndexOf(site));
                    else OpenHouse(building);
                }
                else if (Hovered != null) Click(Hovered, shift);
                else if (HoveredStructure != null && SelectGarrison(HoveredStructure,shift)) { }
                else if (!shift && hoveredSite is { Lost:false, Type:Works.ForwardBase or Works.Clinic })
                    Act(hoveredSite.Type==Works.Clinic ? Action.Care : Action.Base,Game.Sites.IndexOf(hoveredSite));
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
                Result(null, "New units will move to "+Game.Location(rallyPoint)+"  /  G to clear rally point");
            }
            else
            {
                if (Plan.Line && !DiggingIn && !Linking && LineClick)
                {
                    PinCorner(Construction==Works.Trench || FreePlacement ? DigFrom :
                        Game.DefencePoint(Construction,DigFrom,DigFrom,out _));
                    return;
                }
                bool shift=k!=null && k.shiftKey.isPressed;
                bool repeat=Sappers==null && (RepeatBuild || shift);
                bool chain=repeat && Plan.Line && !DiggingIn;
                var path=Plan.Line ? Drawn(releasing:true) : null;
                var at=Plan.Line ? path[0] : BuildPoint;
                if (!Plan.Line && Conversion==null) PreviewSite();
                bool connect=AccessLength>0 && !Plan.Line && Conversion==null;
                var receipt=Conversion!=null
                    ? Order(new(Request.Convert,value:(int)Construction){House=Conversion,Teams=SelectedExcavator})
                    : Order(new(Request.Commission,value:(int)Construction)
                    {
                        Point=at,Yaw=BuildYaw,Teams=Sappers==null ? SelectedExcavator : new List<Group>{Sappers},
                        Flag=Sappers!=null,Connect=connect,Path=connect ? AccessRoute : path,Watch=Watch,Shape=Shape
                    });
                if (receipt.Pending)
                {
                    buildRequest=Lan.LastSubmission;
                    repeatAfterReply=repeat;
                    submittedAt=Conversion?.Center ?? at;
                    chainEnd=chain ? path[^1] : null;
                    if (Construction==Works.Trench)
                    {
                        Game.PlanLine(Game.Own,Construction,path,out var route,out _,out _,trenchPreview,shape:Shape,sappers:Sappers);
                        submittedAt=route[0];
                        if (chain) chainEnd=route[^1];
                    }
                    Notify(FieldHud.WaitingForHost);
                    return;
                }
                if (!receipt.Ok)
                {
                    Result(hud.PlacementReason(receipt.Error),null,priority:true,sound:false);
                    NotifyPlacementBlocked();
                    return;
                }
                var placed=Game.WorksInProgress[Game.WorksInProgress.Count-(receipt.Linked?2:1)];
                Mark(placed.Start);
                Result(null,$"{placed.Label} started at {Game.Map.Size.Grid(placed.Start)}"+
                    (receipt.Linked ? $"  /  {AccessLength} m access trench" : connect ? "  /  Access blocked, dig manually" : "")+
                    (Construction==Works.Outpost ? "  /  "+Skirmish.WatchSummary(Watch,Game.Own.Faction) : ""),sound:false);
                FinishPlacement(repeat,chain ? placed.End : null,placed.Start);
            }
        }

        void PinCorner(Vector2 point)
        {
            if (!Linking || corners[^1]!=point) corners.Add(point);
        }

        internal static bool UndoCorner(List<Vector2> pins,bool dragging)
        {
            if (pins.Count==0) return dragging;
            pins.RemoveAt(pins.Count-1);
            return true;
        }

        void FinishPlacement(bool repeat,Vector2? end,Vector2 placed)
        {
            NotifyPlacementCommit(placed);
            if (!repeat) { Cancel(); return; }
            corners.Clear();
            if (end.HasValue) corners.Add(end.Value);
        }

        void PreviewSite()
        {
            AccessLength=0;
            Invalid=Game.CheckWork(Construction,BuildPoint,BuildPoint,yaw:BuildYaw);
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
            // Keep the selected plot under the press, even if C comes up before the mouse.
            // PreviewSite and the order itself still recheck that exact footprint.
            if (placing && Dragging && UsingPlot && !rotatingSite && !FreePlacement && !OverHud) return;
            UsingPlot=false;
            settledAt=raw;
            settledYaw=camera;
            if (placing && !OverHud)
            {
                bool free=FreePlacement || Dragging && rotatingSite;
                // Don't catch a stationary pointer when the first suggestion is just 1 m away.
                if (!free && NearbyPlot is Vector2 marker && (raw-marker).sqrMagnitude<.64f &&
                    (!held.HasValue || Mathf.Abs(Mathf.DeltaAngle(searchYaw,held.Value))<.1f) &&
                    Game.CheckWork(Construction,marker,marker,yaw:searchYaw)==null)
                {
                    settledAt=marker;
                    settledYaw=searchYaw;
                    UsingPlot=true;
                    return;
                }
                settledAt=Game.Settle(Construction,raw,camera,held,free,out settledYaw,out From);
                if (free) return;
                if (!held.HasValue && !From.Attached && Plan.Garrison &&
                    Game.RoadShoulder(raw,out var edge,out var outward) && (raw-edge).sqrMagnitude<25)
                {
                    float yaw=Mathf.Atan2(-outward.x,-outward.y)*Mathf.Rad2Deg;
                    if (Game.Placement(Game.Own,Construction,raw,yaw)==null) settledYaw=yaw;
                }
                if ((FitNearby || !CommandHeld && Keyboard.current?.cKey.isPressed==true) && NearbyPlot is Vector2 plot &&
                    (raw-searchCenter).sqrMagnitude<=4 && Mathf.Abs(Mathf.DeltaAngle(searchYaw,BuildYaw))<.1f &&
                    Game.CheckWork(Construction,settledAt,settledAt,yaw:BuildYaw)!=null &&
                    Game.CheckWork(Construction,plot,plot,yaw:BuildYaw)==null)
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
            // Keep the suggestion reachable while travelling from the blocked site to its marker.
            if (NearbyPlot is Vector2 offer && !OverHud && !Dragging && !FreePlacement && Conversion==null &&
                Mathf.Abs(Mathf.DeltaAngle(searchYaw,BuildYaw))<.1f &&
                Battlefield.DistanceToLine(WorldMouse,searchCenter,offer)<1.5f &&
                Game.CheckWork(Construction,offer,offer,yaw:BuildYaw)==null) return;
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
            if (LineClick) return;
            // Keep every distinct freehand sample. Generated patterns need only their centre line.
            if (Construction==Works.Trench && Shape==TrenchShape.Drawn ?
                WorldMouse!=Path[^1] : (WorldMouse-Path[^1]).sqrMagnitude>SampleStep*SampleStep)
                Path.Add(WorldMouse);
        }

        void PreviewLine()
        {
            if (Construction!=Works.Trench && !Linking && (!Dragging || LineClick))
            {
                var point=Dragging ? DigFrom : WorldMouse;
                settledAt=FreePlacement ? point : Game.DefencePoint(Construction,point,point,out _);
                defenceLocked=settledAt!=point;
                Invalid=Game.BuildError(Construction) ?? Game.GroundAt(Construction,settledAt);
                return;
            }
            var problem=Game.PlanLine(Game.Own,Construction,Drawn(),out var route,out From,out To,trenchPreview,shape:Shape,sappers:Sappers);
            if (Construction!=Works.Trench) settledAt=route[^1];
            else if (!Linking && !DiggingIn && (!Dragging || LineClick))
            {
                // Before the first click, resolve just the landing with the same
                // snap rules. A roof can be blocked while its port is clear.
                settledAt=From.Point;
                To=default;
                Invalid=Game.BuildError(Construction) ?? Game.GroundAt(Construction,settledAt);
                return;
            }
            PreviewRoute=route;
            PreviewMetres=Assignment.PathLength(route);
            Invalid=Linking && PreviewLength==0 ? null : Game.BuildError(Construction,Sappers) ?? problem;
        }

        // Pinned corners survive a rejected stroke. Only an accepted order advances the start.
        public List<Vector2> Drawn(bool releasing=false)
        {
            bool trace=Dragging || releasing;
            if (DiggingIn && (!trace || Path.Count<=1 && (WorldMouse-DigFrom).sqrMagnitude<SampleStep*SampleStep))
            {
                if (Sappers==null) return DigPath(WorldMouse,Rig.Right,drawing);
                drawing.Clear();
                drawing.Add(Linking ? corners[0] : Sappers.Position);
                drawing.Add(WorldMouse);
                return drawing;
            }
            drawing.Clear();
            drawing.AddRange(corners);
            if (trace && (!Linking || !LineClick))
                for (int i=0;i<Path.Count;i++)
                    if (drawing.Count==0 || Path[i]!=drawing[^1]) drawing.Add(Path[i]);
            if (drawing.Count==0 || WorldMouse!=drawing[^1]) drawing.Add(WorldMouse);
            if (drawing.Count==1) drawing.Add(WorldMouse);
            if (Construction!=Works.Trench)
                defenceLocked=!FreePlacement && Game.FitDefence(Construction,drawing,corners.Count);
            if (Construction==Works.Trench && Shape==TrenchShape.Zigzag && drawing.Count>2)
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

        void SendWorkers(Assignment work)
        {
            var response=Order(new(Request.Help){Teams=Selection,Ticket=work.Ticket});
            Result(response.Error,"Work ordered / "+work.Label);
        }

        void ValidateOrderTool()
        {
            if (Mode==Tool.FieldPoint && (!CanFieldOrder || First!=fieldUnit) ||
                Mode==Tool.Occupy && First==null || Mode==Tool.ForceTarget && !CanAim() ||
                Mode==Tool.AimMission && !CanPickTarget || Mode is Tool.Patrol or Tool.DroneStrike && !CanPatrol)
                Cancel();
        }

        void Cancel()
        {
            fieldUnit=null;
            targetRequest=null;
            House=null;
            ResetBuild();
            ReleasePointer();
            Mode = Tool.Select;
            hud.Fold();
        }

        void ResetBuild()
        {
            corners.Clear();
            buildRequest=null;
            RepeatBuild=FitNearby=DiggingIn=false;
            defenceLocked=placementLocked=UsingPlot=false;
            Sappers=null;
            Shape=TrenchShape.Drawn;
            AccessLength=0;
            NearbyPlot=null;
            searchIndex=0;
            Conversion=null;
        }

        void BeginTool(Tool tool)
        {
            bool close=Mode==tool;
            Cancel();
            if (!close) Mode=tool;
        }

        // Pick a blueprint from the sidebar or a hotkey: check it can start at all,
        // then follow the cursor with its footprint until the player places it.
        void BeginBuild(Works type,Group digging=null)
        {
            if (Mode == Tool.Build && Construction == type) { Cancel(); return; }
            string error = Game.BuildError(type,digging);
            if (error != null && !Blueprint.Of(type).CanRefit) { Result(error,null); return; }
            if (following) BeginNavigation();
            Cancel();
            Sappers=digging;
            hud.ShowBlueprint(type);
            Construction = type;
            Watch=PostRoster.Empty;
            Mode = Tool.Build;
            NotifyBlueprintPick();
            held = null;
            Message=null;
        }

        void Train(int id)
        {
            if (!Training.Available) { Notify(Training.SoloOnly); return; }
            if (id==2) { Training.Skip(); return; }
            if (id==3) { Training.End(); return; }
            if (id==Training.ViewObjective)
            {
                if (Menu!=Panel.Field || !Training.Active || Training.Lesson is not (Training.Step.Move or Training.Step.Capture)) return;
                if (Game.Rules.Mode==BattleMode.Holdout && Game.EvacuationTruck>=0) Act(Action.LocateBase);
                else if (Game.Rules.Mode==BattleMode.Holdout) Act(Action.Town);
                else if (Game.Rules.Mode==BattleMode.Breakthrough)
                    Act(Action.Town,Game.RouteOpen || Game.Viewer!=1 ? Game.Towns.Count-1 : 1);
                else if (!Game.Rules.Towns) Act(Action.Enemy);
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
                Load(Setup.With(mode:BattleMode.TownControl,rival:Difficulty.Easy,versus:false),Panel.Field,train:true);
                return;
            }
            SetRoot(Panel.Field);
            if (!Training.Active) Cancel();
            Minimal=false;
            Training.Start();
        }

        internal void Act(Action action, int id = 0)
        {
            if (action==Action.Training) { Train(id); return; }
            if (action==Action.Fleet && hud.Station!=Game.Sites[0]) { Notify(BattleOrder.Stale); return; }
            if (action is (Action.Buy or Action.Fleet or Action.AddSupplyTruck or Action.CancelProduction or
                Action.PostTeam or Action.HireRunner or Action.Route or Action.SupplyPost) && hud.Station!=null)
            {
                if (hud.StationPending) { Notify(FieldHud.WaitingForHost); return; }
                if (!hud.StationAvailable || action==Action.Buy && Game.Own.Depot!=hud.Station)
                { Notify(BattleOrder.Stale); return; }
            }
            if (action is Action.VisitReport or Action.NextAlert or Action.ReturnView or Action.Speaker && !CanVisit) return;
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
                    PickAirContact(id,AirSelection==id);
                    break;
                case Action.AirCycle: CycleAir(id,ShiftHeld); break;
                case Action.AirTrack:
                    if (InAir && AirSelection>=0 && !Skirmish.TryStrikePoint(AirSelection,out _))
                        PickAirContact(AirSelection,!AirFollowing);
                    break;
                case Action.AirScope:
                    if (InAir)
                    {
                        StopAirMotion();
                        AirFollowing=false;
                        airOffset=hud.ScopeOffset(Pointer);
                        airGoal=Mathf.Min(StationSpan,AirSpan);
                    }
                    break;
                case Action.AirStrike:
                    if (!InAir || AirPending || Game.Own.Air.Strike!=AirStrike.Ready ||
                        AirSelection<0 || !hud.HasPanelControl(action,AirSelection)) break;
                    // Keys run before clicks. A new pick or cancellation must win over Enter.
                    if (Mouse.current is Mouse mouse && (mouse.rightButton.wasPressedThisFrame ||
                        mouse.leftButton.wasPressedThisFrame && hud.Hit(Pointer,out _) != (action,AirSelection))) break;
                    SendAir(Request.Strike);
                    break;
                case Action.RecallAir:
                    if (InAir || Game.Own.Air.Active && id==Game.Own.Air.Ticket)
                        SendAir(Request.RecallAir);
                    break;
                case Action.ToggleUnit: hud.ToggleUnit(); break;
                case Action.Stealth: case Action.Withdraw:
                    InfantryOrder(action==Action.Withdraw);
                    break;
                case Action.FieldPick:
                    if (!CanFieldOrder || !Game.OffersField(First,(FieldOp)id)) break;
                    if (hud.OpenPanel!=Action.FieldOrders && !FieldHud.QuickOrder((FieldOp)id)) break;
                    if (Mode==Tool.FieldPoint && FieldChoice==(FieldOp)id) { Cancel(); break; }
                    Cancel();
                    Mode=Tool.FieldPoint;
                    FieldChoice=(FieldOp)id;
                    fieldUnit=First;
                    break;
                case Action.FieldOrders:
                    if (!CanFieldOrder) break;
                    goto case Action.ToggleRoster;
                case Action.ToggleRoster:
                case Action.ToggleScore:
                case Action.Traffic:
                case Action.Chart:
                case Action.Support:
                {
                    bool close=hud.OpenPanel==action;
                    if (action==Action.Chart && PickingPoint) hud.Fold();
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
                case Action.Outpost:
                case Action.Base:
                {
                    if ((uint)id>=Game.Sites.Count) break;
                    var site=Game.Sites[id];
                    bool forward=action==Action.Base;
                    if (site.Type!=(forward?Works.ForwardBase:Works.Outpost) || !Game.CanSupplyTo(site)) break;
                    bool locate=forward && (hud.ExpandedMap || hud.OverChart(Pointer));
                    Minimal=false;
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
                    Notify(receipt.Error ?? "New units will deploy at "+hud.Station.Name);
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
                case Action.Extend:
                {
                    if (hud.StationPending || !hud.StationAvailable) break;
                    var stationPoint=hud.Station.Position;
                    BeginBuild((Works)id);
                    if (Mode==Tool.Build && Construction==Works.Trench) corners.Add(stationPoint);
                    break;
                }
                case Action.RosterPage:
                    hud.PageRoster(id);
                    break;
                case Action.PlanWatch:
                case Action.WorkSite:
                {
                    var job=Game.Own.WorkByTicket(id);
                    if (job==null || (job.Type==Works.Outpost)!=(action==Action.PlanWatch)) { Notify(BattleOrder.Stale); break; }
                    bool locate=hud.InspectedJob!=null;
                    Minimal=false;
                    Cancel();
                    hud.InspectedJob=job;
                    if (locate) { BeginNavigation(); Rig.Frame(job.Focus); }
                    break;
                }
                case Action.SendWorkers:
                case Action.CancelWork:
                {
                    var job=Game.Own.WorkByTicket(id);
                    if (job==null || job!=hud.InspectedJob) { Notify(BattleOrder.Stale); break; }
                    if (action==Action.SendWorkers) SendWorkers(job);
                    else if (Order(new(Request.CancelWork){Ticket=id}).Error is string error) Notify(error);
                    break;
                }
                case Action.Care:
                    if ((uint)id>=Game.Sites.Count) break;
                    var medbay=Game.Sites[id];
                    if (medbay.Lost || medbay.Type!=Works.Clinic) break;
                    Minimal=false;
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
                case Action.RadioRange:
                    hud.RadioRange=!hud.RadioRange;
                    break;
                case Action.SendToCare:
                    var hospital=hud.Clinic ?? hud.DisplayedCare;
                    if (hospital==null || (uint)id>=Game.OwnGroups.Count) break;
                    var patient=Game.OwnGroups[id];
                    if (hud.Clinic==null && (patient!=First || Selection.Count!=1 || SelectedPerson>=0 || patient.Wounded==0))
                    { Notify(BattleOrder.Stale); break; }
                    Result(Order(new(Request.Care,patient){Site=hospital}).Error,patient.Call+" ordered to "+hospital.Name);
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
                    if (Mode!=Tool.Build || Plan.Line) break;
                    var near=Game.NearestArea(Plan,Rig.Focus);
                    var ground=Game.FindSite(Game.Own,Construction,near.center,BuildYaw)
                        ?? Game.FindSite(Game.Own,Construction,Game.Own.Depot.Position,BuildYaw);
                    if (ground.HasValue)
                    {
                        Rig.Inspect(ground.Value,false);
                        Mark(ground.Value);
                        Notify("Open ground marked  /  Click to place");
                    }
                    else Result("No clear ground nearby. Move a unit or try another base.",null,priority:true);
                    break;
                case Action.MapLayer:
                    var selectedSite=hud.Station;
                    if (PickingPoint && (MapLayer)id!=MapLayer.Field) Cancel();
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
                case Action.ReportFilter:
                    if (hud.Dispatches) hud.FilterReports(id);
                    break;
                case Action.ReportScroll:
                    if (hud.Dispatches) hud.SeekReports(id);
                    break;
                case Action.Speaker:
                    if ((uint)id<Game.OwnGroups.Count && Game.OwnGroups[id] is { ReportedAt:>=0 } voice)
                        Visit(voice.Position,voice.Call,"Last reported position");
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
                        if (Mode!=Tool.Select) Cancel();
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
                    if (Mode!=Tool.Select) Cancel();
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
                case Action.Delivery:
                case Action.LocateBase:
                    BeginNavigation();
                    Rig.Frame(Game.BasePosition(id));
                    if (action==Action.Delivery && Game.CanSupplyTo(0))
                    {
                        Cancel();
                        hud.Station=Game.Sites[0];
                    }
                    break;
                case Action.Town:
                case Action.TownLabel:
                    BeginNavigation();
                    Rig.Glide(Game.Towns[id].Center,2*Town.SearchRadius);
                    break;
                case Action.CycleBase: Order(new(Request.NextBase)); break;
                case Action.Man:
                    if (House!=null && House.Id==id)
                    {
                        var gun=House;
                        House=null;
                        Result(Order(new(Request.Man){House=gun}).Error,"Crew ordered to "+gun.Name);
                    }
                    break;
                case Action.Route:
                    if (id>0 && id<Game.Sites.Count)
                    {
                        House=null;
                        var road=Game.Sites[id];
                        bool pauseRoad=road.Priority!=Urgency.Paused;
                        Result(Order(new(Request.Priority,value:id,flag:pauseRoad)).Error,
                            $"Supply road to {road.Name} {(pauseRoad ? "paused" : "resumed")}");
                    }
                    break;
                case Action.AimMission:
                    if (CanPickTarget) BeginTool(Tool.AimMission);
                    break;
                case Action.Patrol:
                    if (CanPatrol) BeginTool(Tool.Patrol);
                    break;
                case Action.DroneStrike:
                    if (CanPatrol) BeginTool(Tool.DroneStrike);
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
                case Action.SapPost:
                case Action.DigIn:
                {
                    var stationPost=hud.Outpost;
                    var crew=SelectedSappers;
                    if (action==Action.SapPost)
                    {
                        if (stationPost==null || hud.StationPending || !hud.StationAvailable || (uint)id>=Game.OwnGroups.Count) break;
                        crew=Game.OwnGroups[id];
                        if (!Game.CanSap(crew) || crew.Garrison!=stationPost.Host.Id) { Notify(BattleOrder.Stale); break; }
                    }
                    BeginBuild(Works.Trench,crew);
                    DiggingIn=Mode==Tool.Build && Construction==Works.Trench;
                    if (DiggingIn && action==Action.SapPost) corners.Add(stationPost.Position);
                    if (DiggingIn) Notify(Sappers!=null ? "Extend from cover · drag a trench or click its end" : "Click to dig in or drag a trench");
                    break;
                }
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
                    string issue=Order(new(Request.Convert,value:id){House=House,Teams=SelectedExcavator}).Error;
                    Result(issue,$"{House.Name} / {Blueprint.Of((Works)id).Service} planned");
                    if (issue==null) House=null;
                    break;
                case Action.Reinforce:
                case Action.Fortify:
                    var house=House;
                    if (house==null && action==Action.Fortify)
                    {
                        var site=hud.Clinic ?? hud.Outpost;
                        if (site==null || site.Lost || site.Host?.Id!=id) break;
                        house=site.Host;
                    }
                    if (house==null || house.Collapsed) break;
                    House=null;
                    Occupy(house,action==Action.Fortify,infantryOnly:true);
                    break;
                case Action.Structure:
                    var held = Game.Structures[id];
                    if (!held.Collapsed && !ShiftHeld)
                    {
                        OpenHouse(held);
                        break;
                    }
                    if (!SelectGarrison(held,ShiftHeld))
                    {
                        BeginNavigation();
                        Rig.Frame(held.Center);
                    }
                    break;
                case Action.MapInset:
                    hud.CenterDistrict(Pointer);
                    break;
                case Action.Overview:
                    if (hud.ZoomedDistrict) { ReleasePointer(); hud.FitDistrict(); break; }
                    BeginNavigation();
                    Rig.Overview();
                    break;
                case Action.Enemy:
                    BeginNavigation();
                    Rig.Frame(hud.EnemySite(id).Position);
                    NextRival=(id+1)%(Game.Armies.Count-1);
                    break;
                case Action.Pause:
                    if (Lan.Active) Lan.TogglePause();
                    else soloPaused=!soloPaused;
                    break;
                case Action.VoteYes:
                case Action.VoteNo:
                    Lan.Answer(id,action==Action.VoteYes);
                    break;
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
                    // The shortcut uses the local preference to choose a rate for this match.
                    float speed=id==HalfSpeed ? .5f : id==0 ? (MatchSpeed==1 ? Prefs.Fast.Value : 1) : Mathf.Clamp(id,1,MaxSpeed);
                    if (Lan.Active) Lan.ChangeSpeed(speed);
                    else soloSpeed=speed;
                    break;
                case Action.Guide:
                    if (ControlSettings) GuidePage=1;
                    hud.ResetGuideTopic();
                    Push(Panel.Guide);
                    break;
                case Action.GuideTopic:
                    if (Menu==Panel.Guide && GuidePage==1) hud.SelectGuideTopic(id);
                    break;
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
                        Application.OpenURL(DesktopUpdate.ReleasePage);
                    break;
                case Action.Lan:
                    if (Menu!=Panel.Main || !LanLink.Supported) break;
                    soloRules=Setup;
                    soloDistrict=district;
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
                case Action.LanStart: Lan.Start(); break;
                case Action.LanPreset: Lan.Arrange(2,id); break;
                case Action.LanTeams: Lan.Arrange(id); break;
                case Action.LanFaction: Lan.CycleFaction(id); break;
                case Action.LanSide:
                    if ((uint)id>=Lan.Seats.Count || !Lan.Seats[id].Connected) break;
                    int nextTeam=MatchRules.SideAt((MatchRules.IndexOf(Lan.Seats[id].Side)+1)%Lan.Rules.TeamCount);
                    if (Lan.Hosting) Lan.SetSide(id,nextTeam);
                    else if (id==Lan.LocalSeat) Lan.RequestSide(nextTeam);
                    break;
                case Action.LanReady:
                    // HUD actions carry the displayed revision. Direct commands use the current roster.
                    if (Menu==Panel.Lan && Lan.Guest && Lan.Stage==LanStage.Ready && (id==0 || id==hud.LanReadyId))
                        Lan.SetReady(!Lan.Seats[Lan.LocalSeat].Ready);
                    break;
                case Action.LanKick: if (Lan.Hosting && id>0) Lan.Kick(id); break;
                case Action.LanSettings:
                    if (!Lan.Hosting || !Lan.Lobby) break;
                    Setup=Lan.Rules;
                    district=Lan.Map;
                    Push(Panel.Setup);
                    break;
                case Action.Rival:
                    if (Menu==Panel.Setup && ValidDifficulty(id))
                        Setup=Setup.With(rival:(Difficulty)id);
                    break;
                case Action.ChooseFaction:
                    if (Menu==Panel.Setup && (uint)id<MatchRules.FactionCount)
                        Setup=Setup.With(alderFaction:(Faction)id,thornFaction:Lan.Lobby ? Setup.FactionFor(-1) : null);
                    break;
                case Action.District:
                    if (Menu==Panel.Setup && (id==(int)District.RedSalt || id==(int)District.Foundry))
                        district=(District)id;
                    break;
                case Action.ChangeMode: Setup=Setup.With(mode:(BattleMode)id); break;
                case Action.Duration: Setup=Setup.With(minutes:id); break;
                case Action.TownGoal: Setup=Setup.With(townTarget:id); break;
                case Action.Stock: Setup=Setup.With(supplies:id); break;
                case Action.Deploy:
                    if (Lan.Hosting)
                    {
                        dialogs.Pop();
                        hud.MenuFocus=0;
                        if (Lan.Stage==LanStage.Idle) Lan.Host(district,Setup);
                        else Lan.Configure(district,Setup);
                        break;
                    }
                    SavedOptions.Write("BattleDistrict",(int)district);
                    SavedOptions.Write("BattleMode",(int)Setup.Mode);
                    SavedOptions.Write("BattleMinutes",Setup.Minutes);
                    SavedOptions.Write("TownTarget",Setup.TownTarget);
                    SavedOptions.Write("BattleSupplies",Setup.Supplies);
                    SavedOptions.Write("RivalCommand",(int)Setup.Rival);
                    SavedOptions.Write("AlderFaction",(int)Setup.AlderFaction);
                    SavedOptions.Save();
                    if (Game.Winner==0 && Game.Ticks==0 && Game.Rules.Equals(Setup) && Game.Map.Layout.Id==district)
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
                    var fleet=Order(new(Request.Fleet));
                    Result(fleet.Error,$"Convoy upgrade queued at {Game.Sites[0].Name} / {Production.ConvoySeconds}s");
                    if (fleet.Error!=null) TrackShortfall(Game.CheckRecruit(Game.Own,Role.Hauler,true,null,out _));
                    break;
                case Action.AddSupplyTruck:
                    if (hud.Station is not { Type:Works.ForwardBase } receiving || (uint)id>=Game.Sites.Count ||
                        Game.Sites[id]!=receiving || receiving==Game.Sites[0]) { Notify(BattleOrder.Stale); break; }
                    Result(Order(BattleOrder.AddSupplyTruck(receiving)).Error,$"Truck ordered to keep {receiving.Name} supplied");
                    break;
                case Action.HireRunner:
                    if (hud.Outpost is Site runnerPost)
                        Result(Order(new(Request.HireRunner){Site=runnerPost}).Error,$"Runner hired at {runnerPost.Name}");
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
                    bool enable=!hud.DisplayedWatch.Has(request);
                    Result(Order(new(Request.PostTeam,value:(int)request,flag:enable){Site=ring}).Error,enable ?
                        $"{Profile.Roster[id].NameFor(Game.Own.Faction)} requested for {ring.Name}" : $"{Profile.Roster[id].NameFor(Game.Own.Faction)} request cancelled at {ring.Name}");
                    break;
                case Action.Buy:
                    var model=Profile.Orders[id];
                    var role=model.Family;
                    if (!Game.Own.Offers(model)) break;
                    var muster=hud.Station ?? (hud.Keys ? hud.DisplayedMuster : null) ?? Game.Own.Depot;
                    var buy=BattleOrder.Recruit(model,muster);
                    var post=buy.Site;
                    string route=post!=null ? $"{post.Parent?.Name} to {post.Name}" : Game.DepotName;
                    var recruit=Order(buy);
                    Result(recruit.Error,$"{Game.Own.UnitName(model)} queued at {route} / {Skirmish.Duration(role)}s");
                    if (recruit.Error!=null) TrackShortfall(Game.CheckRecruit(Game.Own,role,false,post,out _));
                    break;
                case Action.UndoPoint:
                    if (Mode==Tool.Build && !BuildPending && UndoCorner(corners,Dragging))
                    {
                        ReleasePointer();
                        NotifyPlacementUndo();
                        Message=null;
                    }
                    break;
                case Action.RepeatBuild:
                    if (Mode==Tool.Build && !BuildPending) RepeatBuild=!RepeatBuild;
                    break;
                case Action.FitNearby:
                    if (Mode==Tool.Build && !Plan.Line && !BuildPending) FitNearby=!FitNearby;
                    break;
                case Action.TrenchShape:
                    if (Mode==Tool.Build && Construction==Works.Trench && !Dragging && !BuildPending &&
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
                        Result(null,"Rally point cleared. New units will wait at "+Game.DepotName);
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
                    foreach (var g in Game.OwnDesk.Units)
                        if (Game.CanOrder(g) && !g.Busy && !g.Posted && !g.Reserved) Selection.Add(g);
                    if (First==null) Notify("No mobile units free  /  Select one to change its orders");
                    break;
                case Action.Frame:
                    BeginNavigation();
                    if (Selection.Count>1) Rig.FrameSelection(Selection);
                    else Rig.Frame(First?.Position ?? Game.Own.Sites[0].Position);
                    break;
                case Action.Restart: if (!Lan.Active) Push(Panel.Confirm); break;
                case Action.Confirm:
                    if (Lan.Active) { EndLan(); break; }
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
            Choose(found,false,inspect:true);
            Act(Action.Person,member);
            Notify($"{found.Call} / {found.Reports[member].Name} / {Mathf.Sqrt(farthest):0} m from squad");
        }

        void ClearControlGroups()
        {
            groupSide=Game?.Viewer ?? 0;
            System.Array.Clear(controlGroups,0,controlGroups.Length);
            recalled.Clear();
            lastGroup=-1;
        }

        void NumberKeys(Keyboard k,bool bind)
        {
            if (hud.SupplyOpen || k.altKey.isPressed) return;
            for (int i=0;i<9;++i)
            {
                if (!k[Key.Digit1+i].wasPressedThisFrame) continue;
                if (bind || hud.Keys) lastGroup=-1;
                if (bind) BindGroup(i,k.shiftKey.isPressed);
                else if (hud.Keys) hud.Press(i);
                else SelectNumber(i);
            }
        }

        // Incapacitated squads can recover, and boarding can precede the carrier report.
        static bool LeftField(Group g) => g.Safe || g.LostAt>=0;

        void BindGroup(int slot,bool append)
        {
            var members=controlGroups[slot] ??= new List<Group>();
            if (append) members.RemoveAll(LeftField);
            else members.Clear();
            foreach (var g in Selection)
                if (!LeftField(g) && g.Party<0 && Game.CanOrder(g.Riding ?? g) && !members.Contains(g)) members.Add(g);
            string label=$"Group {slot+1}";
            if (members.Count==0)
            {
                controlGroups[slot]=null;
                Notify(append ? $"{label} empty" : $"{label} cleared");
            }
            else
            {
                Notify(members.Count==1 ? $"{label} · {members[0].Call}" : $"{label} · {members.Count} units");
                if (!sentRequest) groupNotice=(slot,members.Count);
                SelectSound();
            }
        }

        bool RecallGroup(int slot,bool twice)
        {
            var members=controlGroups[slot];
            // A lost group must not silently redirect the next order to the numbered squad.
            if (members==null) return false;
            members.RemoveAll(LeftField);
            recalled.Clear();
            foreach (var g in members)
            {
                // Passengers share one target until they dismount. Keep their original bindings.
                var target=g.Riding ?? g;
                if (Game.CanOrder(target) && !recalled.Contains(target)) recalled.Add(target);
            }
            if (recalled.Count==0)
            {
                Notify($"Group {slot+1} · No units ready");
                return true;
            }
            if (twice && Selection.SequenceEqual(recalled)) Act(Action.Frame);
            else
            {
                BeginSelection(false);
                Selection.AddRange(recalled);
                Training.Picked(First);
                SelectSound();
                lastGroup=slot;
                lastGroupAt=Time.unscaledTime;
            }
            Debug.Assert(!Following && Selection.SequenceEqual(recalled));
            return true;
        }

        void SelectNumber(int slot)
        {
            bool twice=lastGroup==slot && Time.unscaledTime-lastGroupAt<Prefs.DoubleClick.Value*.001f;
            Cancel();
            if (RecallGroup(slot,twice)) return;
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

        void BeginSelection(bool additive)
        {
            ++selectionRevision;
            if (Aiming) ReleasePointer();
            House=null;
            if (following) BeginNavigation(keepMap:true);
            SelectedPerson = -1;
            if (!additive) Selection.Clear();
        }

        void Choose(Group g, bool additive, bool inspect=false)
        {
            BeginSelection(additive);
            if (g == null || g.ReportedAt < 0 || g.Safe || g.Archived(Game.Ticks)) return;
            if (!Selection.Remove(g)) Selection.Add(g);
            if (!additive && !inspect) Training.Picked(g);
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

        internal bool CanAim()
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
            string label="Target  /  "+hud.TargetName(enemy);
            Result(order.Error,label+order.Detail,priority:true);
        }

        void FireDiscipline(bool toggle)
        {
            if (!Selection.Exists(Game.CanControlFire)) { Result("Select an armed unit",null); return; }
            if (Mode!=Tool.Select || Aiming || Dragging) Cancel();
            var order=Order(new(toggle ? Request.HoldFire : Request.FireAtWill,flag:toggle){Teams=Selection});
            if (order.Pending) { Notify(FieldHud.WaitingForHost); return; }
            Result(order.Error,(order.HoldingFire ? "Holding fire" : "Fire at will")+order.Detail);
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
                if (!Game.CanOrder(g) || additive && Selection.Contains(g)) continue;
                if (hud.CounterOverlaps(g.Id,rect))
                {
                    Selection.Add(g);
                    continue;
                }
                for (int m = 0; m < g.Reports.Length; ++m)
                {
                    if (!g.Reports[m].OnField || !View.InBox(this,g,m,rect)) continue;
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

        internal Structure StructureUnder(Vector2 screen) => View.Pick(this,screen,actors:false).house;

        internal static Structure StructureUnder(Battlefield map,Ray ray,Vector3 end,out float depth)
        {
            var hit=ShotPath.Pick(map,ray.origin,end);
            depth=hit.Blocked ? Vector3.Dot(hit.Point-ray.origin,ray.direction) : float.PositiveInfinity;
            return hit.Wall is { Collapsed:false } ? hit.Wall : null;
        }

        bool SelectGarrison(Structure b, bool additive)
        {
            bool any = false;
            foreach (var g in Game.OwnDesk.Units)
            {
                if (g.Garrison != b.Id || !Game.CanOrder(g)) continue;
                if (!any && !additive) Selection.Clear();
                if (!additive || !Selection.Contains(g)) Selection.Add(g);
                any = true;
            }
            if (any)
            {
                SelectedPerson = -1;
                SelectSound();
            }
            return any;
        }

        bool AnyOrderable(System.Predicate<Group> matches)
        {
            foreach (var g in Selection)
                if (matches(g) && Game.CanOrder(g)) return true;
            return false;
        }

        internal Assignment HouseWork(Structure house)
        {
            foreach (var job in Game.WorksInProgress) if (job.Building==house) return job;
            return null;
        }

        void OpenHouse(Structure house)
        {
            Minimal=false;
            if (hud.DetailsOpen) hud.Fold();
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

        // Only an explicit fortify order spends supplies.
        public void Occupy(Structure b, bool fortify = false, bool infantryOnly = false)
        {
            if (fortify)
            {
                bool roof=b.Model=="MGNest" && b.Integrity>=1;
                var request=roof ? new BattleOrder(Request.Convert,value:(int)Works.Bunker) : new BattleOrder(Request.Fortify);
                request.House=b;
                request.Teams=SelectedExcavator;
                string error=Order(request).Error;
                if (error==null) Mark(b.Door);
                Result(error,roof ? $"Upgrade to bunker  /  {Blueprint.Of(Works.Bunker).ConversionCost} supplies" :
                    $"{(b.Model=="MGNest" ? "Repair" : b.Damaged ? "Repair and fortify" : "Fortify")} {b.Name}  /  {Structure.Price} supplies");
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
                    if (g.Stats.Human) people += g.Present;
                }
            }
            if (holding > 0) Mark(b.Door);
            Result(holding == 0 ? "Cannot reach "+b.Name : null,
                (holding == 1 ? unit : holding+" units")+(people > 0 ? " to hold " : " to the door of ")+b.Name+
                (people > b.Capacity ? $"  /  {b.Capacity} posts, the rest in cover outside" : ""));
        }

        Vector2 UnitPoint(int id)
        {
            var unit=Game.OwnGroups[id];
            return (unit.Riding ?? unit).Position;
        }

        Vector2? MissionShortcut((Action action,int value) hit,bool fieldLabel) => hit.action switch
        {
            Action.Enemy=>hud.EnemySite(hit.value).Position,
            Action.Structure=>Game.Structures[hit.value].Center,
            Action.Town or Action.TownLabel=>Game.Towns[hit.value].Center,
            Action.Group or Action.Unit when fieldLabel || hud.OverChart(Pointer)=>UnitPoint(hit.value),
            Action.Base or Action.Outpost or Action.Care or Action.LocateBase when fieldLabel || hud.OverChart(Pointer)=>
                Game.Sites[hit.value].Position,
            Action.WorkSite or Action.PlanWatch when fieldLabel=>Game.Own.WorkByTicket(hit.value)?.Focus,
            Action.Ground or Action.Map=>MissionPoint,
            _=>null
        };

        internal bool WarnMission((Action action,int value) hit,bool fieldLabel=false)
        {
            if (Mode!=Tool.Select || Keyboard.current?.altKey.isPressed!=true || MissionSmoke || OverHouse ||
                Rig.Grabbing || Dragging || draggingMap || Aiming || hud.SupplyOpen || MissionShortcut(hit,fieldLabel) is not Vector2 at)
                return false;
            foreach (var g in Selection)
                if (Profile.Indirect(g.Role) && Game.MissionError(g,at)==null && Game.MissionDanger(g,at)) return true;
            return false;
        }

        // Alt + right-click still fortifies when no indirect weapon is selected.
        bool FireMission(Vector2 at)
        {
            bool smoke=MissionSmoke,danger=false;
            int selected=0, sent=0;
            string error=null, unit=null;
            foreach (var g in Selection)
            {
                if (!Profile.Indirect(g.Role)) continue;
                ++selected;
                // A mixed selection must never substitute explosives for smoke.
                if (smoke && !g.Stats.CanScreen) { error??=NoSmoke; continue; }
                string refused=Order(new(Request.Mission,g,flag:smoke){Point=at}).Error;
                if (refused!=null) { error=refused; continue; }
                if (!smoke && !danger) danger=Game.MissionDanger(g,at);
                ++sent;
                unit??=g.Call;
            }
            if (selected==0) return false;
            if (sent==0) { Result(error,null); return true; }
            Mark(at);
            if (Mode==Tool.AimMission) Cancel();
            string who=sent<selected ? $"{sent} of {selected} units" : sent==1 ? unit : sent+" units";
            Result(null,who+(smoke ? " / Smoke / " : " / Fire mission / ")+Game.Location(at)+
                (danger ? " / Friendlies nearby" : ""),priority:danger);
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

        internal bool OuterStreets
        {
            get
            {
                if (!Game.Rules.Towns || Mode!=Tool.Select || Keyboard.current?.altKey.isPressed!=true) return false;
                bool foot=false;
                foreach (var g in Selection)
                {
                    if (Profile.Indirect(g.Role)) return false;
                    foot|=g.Stats.Human;
                }
                return foot;
            }
        }

        public void Issue(Vector2 destination,bool run=false,Vector2 arrival=default,Town town=null,Site site=null,bool outer=false)
        {
            if (First == null) { Notify("Select a group first"); return; }
            destination = Game.Map.Size.Clamp(destination);
            int sent=0,runners=0,assigned=0;
            bool infantrySent=false,combatSent=false;
            bool crossing=Game.IsGate(town);
            bool pickup=town!=null && Game.Rules.Mode==BattleMode.Holdout;
            var intel=town!=null ? View.Observe(town) : default;
            int streets=crossing ? 0b0110 : Town.AllBlocks;
            bool seize=site!=null && (site.Side==Game.Viewer ? site.Lost : !Game.Protected(site));
            if (town!=null && !pickup)
                foreach (var ally in Game.OwnGroups)
                {
                    if (!ally.Stats.Human || !ally.Ready || ally.Riding!=null || Selection.Contains(ally)) continue;
                    int index=town.BlockAt(ally.EnRoute || ally.Pending ? ally.Destination : ally.Position);
                    if (index>=0) assigned|=1<<index;
                }
            LanSession.MoveBatch moves=null;
            string failure=null;
            for (int i = 0; i < Selection.Count; ++i)
            {
                var unit=Selection[i];
                if ((assigned & streets)==streets) assigned=0;
                int block=town!=null && !pickup && unit.Stats.Human ? town.Approach(unit,assigned,crossing,intel.Seen) : -1;
                var goal=block>=0 ? (outer ? town.OuterPost(block) : town.BlockCenter(block)) :
                    site!=null && (unit.Stats.Human || Game.Evacuating(unit)) ? Game.YardApproach(unit,site) :
                    MoveSlot(i,destination,arrival);
                var receipt=Order(new(Request.Move,unit,flag:run){Point=goal,Heading=arrival});
                if (!receipt.Ok) { failure??=receipt.Error; continue; }
                if (block>=0) assigned|=1<<block;
                if (receipt.Pending) Lan.TrackMove(ref moves,Selection.Count);
                ++sent;
                if (Selection[i].Stats.Human)
                {
                    infantrySent=true;
                    combatSent|=unit.Stats.CanCapture;
                    if (run) ++runners;
                }
            }
            if (sent > 0) { Mark(destination); Training.Moved(); }
            bool needsFoot=(town!=null && !pickup || seize) && !infantrySent;
            bool supporting=infantrySent && !combatSent && (seize || town!=null && Game.Rules.Towns);
            const string supportHint="Support can contest. Send combat infantry to capture.";
            if (moves!=null)
            {
                moves.Error=failure;
                Notify(supporting ? "Order sent  /  "+supportHint : needsFoot ? "Order sent to host  /  Send infantry to secure ground" : "Order sent to host",needsFoot);
                return;
            }
            if (sent < Selection.Count) Notify(sent==0 ?
                (Lan.Guest ? failure : "No clear route / choose open ground") :
                $"{sent} of {Selection.Count} moves confirmed  /  "+(needsFoot?"Send infantry to secure ground":"Check the route"),needsFoot);
            else
            {
                string detail=supporting ? "  /  "+supportHint : needsFoot ? "  /  Dismount infantry to secure ground" :
                    seize ? "  /  Capture the site" :
                    site!=null && Game.Evacuating(First) && site==Game.Company.Sites[0] ? "  /  Bring the group home" :
                    site!=null && site.Side!=Game.Viewer ? "  /  Protected headquarters" :
                    pickup && Game.Viewer==1 ? "  /  Stop truck and escort inside" :
                    crossing && Game.Viewer==1 ? "  /  Cross on foot" :
                    town!=null && Game.Rules.Towns && intel.Required(Game.Viewer)>1 &&
                    sent==1 && intel.Held(Game.Viewer)==0 && (assigned&(assigned-1))==0 ?
                        "  /  Send a second squad" :
                    outer ? "  /  Outer streets" :
                    runners==0 ? "" : runners==sent ? "  /  Run" : "  /  Infantry run";
                Notify((sent==1?First.Call:sent+" units")+" to "+(town?.Name ?? site?.Name ?? Game.Location(destination))+detail,needsFoot);
            }
            OrderSound(sent==Selection.Count);
        }
    }
}
