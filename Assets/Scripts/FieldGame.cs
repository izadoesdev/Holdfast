using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Siltline
{
    public enum Tool { Select, Build, Rally, AimMission, AirStation, ForceTarget, Patrol, DroneStrike, FieldPoint, Land, Stage, OuterStreets, Point }
    // What the next click tells the selected helicopters. It is the order a right click gives them.
    internal enum FlightStep : byte { None, PickUp, SetDown, Next, Circle }
    public enum Panel { Field, Main, Setup, Options, Pause, Guide, Confirm, Leave, Report, Loading, Lan, Updates, WhatsNew, Eliminated, War, Army, GiveUp }
    public enum Action
    {
        Ground, Block, Map, Group, Person, Base, Pause, Speed, Speaker, Guide, Recruit, Buy,
        Trench, Rally, Halt, All, Frame, Back, Restart, Confirm, Build, Chart, Traffic,
        Overview, LocateBase, Structure, Tab, Blueprint, Enemy, Unit, Inspect, Fleet, CancelProduction,
        Menu, Setup, Options, Leave, Main, Quit, Deploy, Continue, Summaries, ChangeMode, Duration, Stock, Rival, District, TownGoal,
        SettingsPage, SetPreference, Defaults, Preset, CycleResolution, CycleRefresh, Route, Man, Town, TownLabel,
        Reinforce, Fortify, UndoPoint, DismissHouse, Adapt, PostTeam, HireRunner, PlanWatch, WatchPreset,
        CareTeam, SendToCare, CarePage, LocateTeam, SupplyPost, SupplyGroup, PinLayer, QuickSupply, EditSupply, SupplyZoom, SupplyOrder, SupplyView,
        MapLayer, MapOptions, SupplyUnit, SupplySite, SupplyStep, SupplyPage, CancelSupply, SendSupply, FindGround, Care, Posture,
        DigIn, RosterPage, Outpost, Extend, SapPost, AimMission, Patrol,
        FindReport, VisitReport, NextAlert, ReturnView, ReportFilter, ToggleRoster, ToggleScore, ToggleUnit, Suppress,
        Lan, LanHost, LanChoose, LanJoin, LanStart, LanRetry, LanPreset, LanTeams, LanFaction, LanSide, LanReady, LanKick, LanEdit, Updates, GetUpdate, AutoDownload, ReleasePage, WhatsNew, NewsTopic,
        GuidePage, Training, ChooseFaction, AirView, Infrared, AirContact, AirStrike, RecallAir, AirZoom, AirCenter,
        AirCycle, AirTrack, AirScope,
        TrenchShape, Support, RefundOnly,
        LanScan, LanCopy, LanPaste, LanClear, LanPage, LanAddress, ForceTarget, HoldFire, FireAtWill, Muster, Unload, VoteYes, VoteNo, RepeatBuild, FitNearby, WorkSite, SendWorkers, CancelWork, ReportScroll, Delivery, RadioRange,
        AddSupplyTruck, DroneStrike, MapInset, FieldOrders, FieldPick, Withdraw, HouseLevel, ChartInfo, LeaveHouse, StopAssault, ChooseOpponent, PlaySample,
        SelectRiders, EditKeys, KeyGroup, BindKey, SwapKeys, CancelKey, ResetKeys,
        PanUp, PanDown, PanLeft, PanRight, TurnLeft, TurnRight, ZoomIn, ZoomOut,
        ToggleHud, CyclePosture, RotateBuild, SnapFree, ClearFire, CheckSight,
        Review, Moment, ToggleWeapon, Land, BuyMounted, Relieve, NextWaiting, SoloArmies, Depot, TakeDown, WatchBattle, ReplayView, ReplayMark, ReplayList, ReplayTurn, SendCrew, TakeWheel, WatchFilm, FilmClip,
        StageUnit, StageArmy, StageMove, StageRemove, StageReset, BattleStart, OverheardTown, Kit, ReportPage, OuterStreets, War, StayLow, FaceNorth, Fly, KeepGroup, RecallGroup,
        OpenArmy, ArmyName, ArmyPreset, ArmyTab, ArmyKit, ArmyAdd, ArmyRemove, ArmyPage, ArmyStart, ArmyRoll, DropStop, HousePlan, SendArrival, FieldOffer,
        FriendName, InviteFriend, JoinFriend, CopyCode, NewCode, AnswerFriend, RefreshInvite, Tempo, GiveUp, DroneView, Point, Weather, FightFromHere
    }

    public sealed partial class FieldGame : MonoBehaviour
    {
        internal readonly LanSession Lan=new();
        readonly MatchSharing sharing=new();
        internal MatchWatch Diagnostics { get; private set; }
        readonly FlightLog flights=new();
        readonly IdleLog standing=new();
        internal string Undone(Group g) => standing.Undone(Game.Sections(g.Side)[g.Id]);
        internal DesktopUpdate Updates { get; private set; }
        internal DesktopInstall Installer { get; private set; }
        MatchRules soloRules;
        internal OrderBatch TargetRequest { get; private set; }
        internal bool TargetPending => TargetRequest?.Pending==true;
        internal Production Arrival { get; private set; }

        public Skirmish Game { get; private set; }
        internal int ViewerAlliance => Game.Rules.Alliance(Game.Viewer);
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
        internal bool Watching { get; private set; }
        internal int GuidePage { get; private set; }
        internal Training Training { get; private set; }
        public MatchRules Setup { get; private set; }
        // Until the player picks a rival, keep the normal matchup for each army.
        internal const int AnyOpponent=-1;
        internal const int TwoPairs=-4;
        readonly int?[] computerChoice=new int?[LanSession.MaxPlayers];
        // Where the country picked for each computer seat is kept.
        static readonly string[] computerKeys={ null,"ThornFaction","BirchFaction","FlintFaction" };
        internal int Opponent => ComputerNation(1);
        internal int ComputerNation(int seat) => computerChoice[seat] ?? (int)Setup.FactionFor(MatchRules.SideAt(seat));

        MatchRules SoloMatch(MatchRules rules)
        {
            for (int seat=1;seat<rules.TeamCount;seat++)
                if (computerChoice[seat]==AnyOpponent)
                    rules=rules.WithFaction(MatchRules.SideAt(seat),(Faction)Random.Range(0,MatchRules.FactionCount));
            return rules;
        }
        internal Preferences Prefs { get; private set; }
#if UNITY_EDITOR
        // Editor checks keep the object inactive, so Awake never runs.
        internal void BindCheckMatch(Skirmish match,FieldCamera rig=null)
        {
            Game=match;
            Rig=rig;
            Prefs??=new Preferences();
        }
#endif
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
        // A pan leaves Follow. Turns and zoom stay with the selected unit.
        public bool Following => following && SelectedPerson >= 0 && First != null;
        public bool Muted => tones.mute;
        public bool Modal => Menu != Panel.Field || Game.Winner != 0;
        // A paused battle still draws every frame, including close looks at the fighting.
        internal bool MeasuringField(bool arriving) => (Application.isFocused || Application.isBatchMode) &&
            !focusTransition && loading==null && !arriving && Game!=null && !Modal;
        public string Message { get; private set; }
        internal SupplyLine DeliveryNotice { get; private set; }
        internal bool PriorityMessage { get; private set; }
        public string Invalid { get; private set; }
        public float Phase { get; private set; }
        // Behind the menu the light stands still, and the air moves on. After the battle the light runs on to the evening.
        float Weather => AtTitle ? Phase+MenuTime : Root==Panel.Report && !OnCourse ? Game.Seconds+MenuTime : Phase;
        public Vector2 WorldMouse { get; private set; }
        public Vector2 DragStart { get; private set; }
        public Vector2 Pointer { get; private set; }
        public Vector2 DigFrom { get; private set; }
        public Vector2 Marker { get; private set; }
        public float Pulse { get; private set; }
        (Vector2 focus,float span,float bearing,float rise)? beforeReports;
        (Action action,int id) visiting;
        int visitRoof=-1;
        // The vehicle a radio call is about. The view goes on with it: from where it has come, how fast it moves
        // and the seconds between the vehicle's reports.
        (Group unit,Vector2 at,Vector2 speed,float pace) radioCaller;
        internal bool Visiting(Action action,int id) => CanReturn && visiting==(action,id);
        (Vector2 start,Vector2 end)? openingRoute;
        int lastAlert, newestAlert;
        internal bool CanReturn => beforeReports.HasValue;
        internal bool CanVisit => CanInspectField && !Aiming;
        internal bool CanInspectField => !Modal && Mode==Tool.Select && !Dragging && !draggingMap && !turningView &&
            !Rig.Grabbing && House==null && !hud.DetailsOpen && !hud.SupplyOpen;
        public bool Dragging { get; private set; }
        internal bool Aiming { get; private set; }
        // The house a right press was on while it is drawn out. The drag says which way they watch from it.
        internal Structure HeldHouse { get; private set; }
        // The right button is held, but the pointer is back on the own unit or on a panel. Let go there and no order goes out.
        internal bool CallsOff { get; private set; }
        internal Vector2 AimPoint { get; private set; }
        internal Vector2 AimHeading { get; private set; }
        readonly List<MovePlace> movePreview=new();
        // One unit on its own has nothing to show beside its order, unless it would ride there.
        internal IReadOnlyList<MovePlace> MovePreview => Selection.Count>1 || townSign || movePreview.Exists(static p=>p.Ride!=null)
            ? movePreview : System.Array.Empty<MovePlace>();
        // Carriers nobody picked that the preview would ask for a ride. Only an aimed order shows them before it is given,
        // so only that one asks. Riding along shows no preview, and the guided battle teaches its walk.
        readonly List<MovePlace> lentRides=new();
        List<MovePlace> Lending => Aiming && !Rig.LowView && !Training.Active ? lentRides : null;
        internal Vector2 MovePreviewAt { get; private set; }
        internal Vector2 MoveFront { get; private set; }
        internal float MoveSentAt { get; private set; }=float.NegativeInfinity;
        Vector2 sampledPointer, sampledHeading;
        internal bool PlacingLine => Aiming && Mode==Tool.Select && AimHeading!=default &&
            movePreview.Count>1 && movePreview.Exists(static p=>p.LineSlot.HasValue);
        Vector2 aimPress,aimGround;
        Group dropCarrier;
        Town aimTown;
        Structure aimHouse;
        internal bool CanDragAttack => HasCombatInfantry;
        internal bool DrawingAttack => Aiming && Mode==Tool.ForceTarget;
        float nextTownSample;
        bool townSign;
        readonly List<AssaultPlan> townPlans=new();
        internal IReadOnlyList<AssaultPlan> TownPlans => townPlans;
        internal IReadOnlyList<MovePlace> TownReserve { get; private set; }
        int dropUses, buildUses;
        const int Lessons=3; // a hint beside the pointer goes once it has been done this often
        internal bool LearningToBuild => buildUses<Lessons && Prefs.Hints.Enabled;
        bool flightHint;
        internal bool AimingDrop => dropCarrier!=null && AimHeading!=default;
        internal bool ShowDropHint => dropUses<Lessons && Live && CanVisit && !OverHud && !Watching && !InAir &&
            Mouse.current is { } mouse && !mouse.leftButton.isPressed && !mouse.rightButton.isPressed &&
            !mouse.middleButton.isPressed && Keyboard.current?.anyKey.isPressed!=true && RiderCarrier()!=null;
        bool aimRun, aimTrench, rotatingSite;
        public bool OverHud { get; private set; }
        public bool Boxing => Dragging && Mode == Tool.Select && (Pointer-DragStart).sqrMagnitude > Prefs.Drag.Value*Prefs.Drag.Value;
        public Group Hovered { get; private set; }
        internal int HoveredMember { get; private set; } = -1;
        Site hoveredSite;
        internal bool HoveredOrderTarget { get; private set; }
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
        internal Group SelectedSappers => Selection.Find(g=>Game.BuildsByHand(Works.Trench,g));
        // The selected squad that will do this work by hand. Everybody else who is selected digs a trench with it.
        internal Group Sappers { get; private set; }
        // The helicopter that is ordered together with the helipad in hand.
        internal Profile Craft { get; private set; }
        internal Group Diggers => Construction==Works.Trench ? Sappers : null;
        internal Group HandCrew(Works type) => Mode==Tool.Build && Construction==type ? Sappers : type==Works.Trench ? SelectedSappers :
            Selection.Count==1 && Game.BuildsByHand(type,First) ? First : null;
        public Structure Conversion { get; private set; }
        internal bool RepeatBuild { get; private set; }
        OrderBatch buildRequest;
        bool defenceLocked, placementLocked;
        internal bool BuildPending => buildRequest?.Pending==true;
        // Gun pits and bunkers (and outposts, built as bunkers) face +z.
        public int Front => Plan.Garrison ? 1 : -1;
        // The path being drawn for a line of work, and the job under the cursor.
        const float SampleStep = 2.4f;
        public readonly List<Vector2> Path = new(40);
        readonly List<Vector2> drawing = new(40);
        readonly List<Vector2> trenchPreview = new(24), dug = new(2);
        (int second,int works,Vector2 point,Vector2 right,TrenchShape shape) dugFor;
        internal readonly List<Vector2> AccessRoute = new(12);
        internal int AccessLength { get; private set; }
        internal bool FreePlacement => Mode==Tool.Build && Construction!=Works.Trench && !CommandHeld && Prefs.Keys.Held(Keyboard.current,Action.SnapFree);
        readonly List<Vector2> corners=new(8);
        internal TrenchShape Shape { get; private set; }
        internal bool Linking => corners.Count>0;
        internal TrenchEnd From, To;
        internal bool Fitted => Mode==Tool.Build && !Plan.Line && Conversion==null &&
            (BuildPoint-(Dragging ? DigFrom : WorldMouse)).sqrMagnitude>.01f;
        internal List<Vector2> PreviewRoute { get; private set; }
        internal float PreviewMetres { get; private set; }
        // The part of a wall drawn since the last pinned corner.
        internal float LiveMetres { get; private set; }
        internal int PreviewLength => Mathf.CeilToInt(PreviewMetres);
        public Assignment HoveredWork { get; private set; }
        internal readonly List<Vector2> TrenchPlaces=new();
        readonly List<Group> trenchSelection=new();
        (int tick,Vector2 point,(int,int,int) terrain) trenchPreviewAt;
        (Vector2 point,(int,int,int) terrain,TrenchLine target) trenchProbe;
        internal AssaultPlan TrenchAttack { get; private set; }
        internal int TrenchNeeded { get; private set; }
        internal bool TrenchFits => TrenchNeeded>0 && TrenchPlaces.Count==TrenchNeeded;
        internal bool ShowTrench => TrenchNeeded>0 && (aimTrench || Pulse<=0);
        internal Vector2 MissionPoint => Game.Map.Size.Clamp(hud.OverChart(Pointer) ? hud.MapTarget(Pointer) : WorldMouse);
        internal bool PickingPoint => Mode is Tool.AimMission or Tool.Patrol or Tool.DroneStrike or Tool.FieldPoint or Tool.Land;
        internal bool ShiftHeld => Keyboard.current?.shiftKey.isPressed==true;
        // Only drone teams are selected. They patrol and hover together; the first one dives.
        internal bool DroneCrew => Selection.Count>0 && SelectedPerson<0 && Selection.TrueForAll(static g=>g.Stats.PilotsDrone);
        bool Patrols(Group g) => g.FlightState is not (DroneState.Diving or DroneState.Refitting) && Game.CanOrder(g);
        internal bool CanPatrol => DroneCrew && Selection.Exists(Patrols);
        internal bool DroneUp => DroneCrew && Patrols(First) && !First.NeedsLaunch;
        internal bool CanDive => DroneCrew && Patrols(First) && First.Scouting;
        // Why none of the selected drones can circle there.
        internal string PatrolError(Vector2 point)
        {
            string refused=null;
            foreach (var g in Selection)
            {
                var error=Game.PatrolError(g,point);
                if (error==null) return null;
                refused??=error;
            }
            return refused;
        }
        // The second button of the same tool: smoke instead of shells.
        bool aimsSmoke;
        internal bool MissionSmoke => Mode==Tool.AimMission && aimsSmoke;
        const string NoSmoke="No smoke rounds";
        // Why none of the selected guns can fire there.
        internal string MissionError(Vector2 point)
        {
            string refused=null;
            foreach (var g in Selection)
            {
                if (!MissionCrew(g)) continue;
                var error=MissionSmoke && !g.Stats.CanScreen ? NoSmoke : Game.MissionError(g,point);
                if (error==null) return null;
                refused??=error;
            }
            return refused;
        }
        internal bool MissionDanger(Vector2 point) => Selection.Exists(g=>MissionCrew(g) && Game.MissionDanger(g,point));
        // One attack for every selection. Guns shell and a drone dives, unless somebody with them can aim at an enemy.
        internal Action MainAttack => DroneUp ? Action.DroneStrike :
            CanPickTarget && !Selection.Exists(g=>!Profile.Indirect(g.Role) && Game.CanDirectFire(g)) ? Action.AimMission : Action.ForceTarget;
        internal (Action action,int id) SmokeKey => Flying ? (Action.StayLow,0) : DroneCrew ? (Action.Patrol,0) :
            CanPickTarget && Selection.Exists(static g=>MissionCrew(g) && g.Stats.CanScreen) ? (Action.AimMission,1) : (Action.FieldPick,(int)FieldOp.Smoke);
        internal Structure FloorAtPointer
        {
            get
            {
                if (hud.ExpandedMap) return null;
                var house=House ?? HoveredStructure;
                if (house==null && First!=null && First.Garrison>=0) house=Game.Structures[First.Garrison];
                return house is { HasUpstairs:true } ? house : null;
            }
        }
        // The first of the selected guns stands for them where a picture or a range is needed.
        internal Group Gunner => SelectedPerson>=0 ? null : Selection.Find(g=>MissionCrew(g) && Game.CanOrder(g));
        internal bool CanPickTarget => Gunner!=null;
        internal int GunRounds
        {
            get
            {
                int rounds=0;
                foreach (var g in Selection) if (MissionCrew(g)) rounds+=Mathf.Max(0,Game.Sections(Game.Viewer)[g.Id].AvailableRounds);
                return rounds;
            }
        }
        internal string NoRounds => Mode!=Tool.AimMission && GunRounds==0 ? "Resupply at a depot or truck" : null;
        public Group First => Selection.Count > 0 ? Selection[0] : null;
        internal Group EvacuationCarrier => Game.Viewer==1 && Game.Rules.Mode==BattleMode.Holdout && Game.EvacuationTruck>=0
            ? Game.OwnGroups[Game.EvacuationTruck] : null;
        internal static bool MissionCrew(Group g) => !LeftField(g) && Profile.Indirect(g.Role);
        internal bool HasCombatInfantry => AnyInfantry(combat:true);
        internal bool HasInfantry => AnyInfantry(combat:false);
        internal Group Excavator => First?.Stats.Excavates==true ? First : null;
        List<Group> SelectedExcavator => Excavator is Group machine ? new List<Group>{machine} : null;
        internal bool HasGuards => Selection.Exists(g=>Town.Holds(g,Game.Ticks));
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
        FieldBanter.Stories lastBanter;
        float closingAir;
        internal FieldAudio Sounds { get; private set; }
        // The company net: squads and the command post talking, with captions.
        internal SquadVoices Voices { get; private set; }
        InterfaceKeys keys;
        float remainder, toastUntil;
        System.Func<bool> messageValid;
        bool draggingMap, panningMap, frameMap, turningView, turnedView, following, focusTransition, steering;
        Vector2? mapPressTarget;
        Preference draggedMixer;
        bool draggedMoment;
        bool plainTab, hadFocus = true;
        // The field takes camera and order input this frame: the window has
        // focus and no menu or end-of-battle screen is up.
        public bool Live { get; private set; }
        // Another app has focus: the battle is paused and the window draws slowly.
        public bool Away { get; private set; }
        // Player checks stand in for the window's focus; null reads the window.
        internal static bool? FocusOverride;
        VideoSettings video;
        internal VideoSettings Video => video;
        ChipTurns chipTurns=new();
        ChipFight chipFight=new();
        Camera lens;
        District district=District.RedSalt,soloDistrict;
        internal District SelectedDistrict => Lan.Lobby ? Lan.Map : AtTitle && Army!=null ? Army.Land.Id : district;
        Faction CampArmy => Lan.Lobby ? Lan.Rules.FactionFor(Lan.LocalSide) : Army?.Yard.Faction ?? Setup.AlderFaction;
        Vale layout;
        internal Vale SelectedLayout => layout?.Id==SelectedDistrict ? layout : (layout=Vale.Load(SelectedDistrict));
        internal int NextRival { get; private set; }
        static bool ValidDifficulty(int id) => (uint)id<=(uint)Difficulty.Veteran;

        // The original preset occupied the 15-minute slot in the menu and in saved games.
        internal const int PresetMinutes=15;
        internal static int DurationChoice(BattleMode mode,int minutes) =>
            minutes==PresetMinutes ? MatchRules.DefaultMinutes(mode) : minutes;
        IEnumerator<object> loading;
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
        // The last order given with the pointer.
        float orderedAt=float.NegativeInfinity;
        Vector2 orderedPointer;
        int orderedSelection;

        internal static void Boot()
        {
            if (SceneManager.GetActiveScene().name == "LowWater" &&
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
#if SILTLINE_CHECKS && UNITY_STANDALONE_OSX && !UNITY_EDITOR
            Updates=Application.isBatchMode && SavedOptions.Flag("-check-updates")
                ? new DesktopUpdate(SavedOptions.Value("-update-archive")) : new DesktopUpdate();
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
            keys = new InterfaceKeys(tones,Prefs);
            Lan.Feedback+=Notify;
            Lan.Pointed+=ShowPoint;
            Lan.Ordered+=ShowFriendOrder;
            Training=new Training(this);
            // Direct-to-field fixtures predate the menu and exercise base conquest.
            bool fixture=SavedOptions.Check && !SavedOptions.Flag("-check-menus") &&
                !SavedOptions.Flag("-check-flow") && !SavedOptions.Flag("-check-towns") && !SavedOptions.Flag("-check-redsalt") && !SavedOptions.Flag("-check-foundry") &&
                !SavedOptions.Flag("-check-lan") && !SavedOptions.Flag("-check-updates") && !SavedOptions.Flag("-check-training");
            district=Vale.Normalize((District)SavedOptions.Read("BattleDistrict",(int)District.RedSalt));
            int mode=fixture ? (int)BattleMode.Conquest : SavedOptions.Read("BattleMode",(int)BattleMode.TownControl);
            int rival=SavedOptions.Read("RivalCommand",(int)MatchRules.DefaultDifficulty);
            int faction=SavedOptions.Read("AlderFaction",0);
            for (int seat=1;seat<computerKeys.Length;seat++)
                if (SavedOptions.Read(computerKeys[seat],-2) is var choice && choice>=AnyOpponent && choice<MatchRules.FactionCount)
                    computerChoice[seat]=choice;
            var battleMode=new MatchRules((BattleMode)mode).Mode;
            Setup = new MatchRules(battleMode,
                DurationChoice(battleMode,Mathf.Clamp(SavedOptions.Read("BattleMinutes",PresetMinutes),1,MatchRules.ClockMinutes)),
                Mathf.Max(0,SavedOptions.Read("BattleSupplies",MatchRules.DefaultSupplies(battleMode))),
                ValidDifficulty(rival) ? (Difficulty)rival : MatchRules.DefaultDifficulty,
                SavedOptions.Read("TownTarget",Town.Default),
                alderFaction:(uint)faction<MatchRules.FactionCount ? (Faction)faction : Faction.Union,
                thornFaction:computerChoice[1]>=0 ? (Faction?)computerChoice[1] : null);
            if (SavedOptions.Read("BattleSky",0) is var sky && (uint)sky<=(uint)Sky.Foul) Setup=Setup.With(sky:(Sky)sky);
            int armies=SavedOptions.Read("BattleArmies",2);
            if (armies is 3 or 4 && MatchRules.Supports(Setup.Mode,armies))
                Setup=Setup.Armies(armies,(1<<armies)-2,SavedOptions.Read("BattlePairs",0)==1);
            for (int seat=2;seat<computerKeys.Length;seat++)
                if (computerChoice[seat]>=0) Setup=Setup.WithFaction(MatchRules.SideAt(seat),(Faction)computerChoice[seat]);
            int start=SavedOptions.Read("BattleStart",0);
            if ((uint)start<=(uint)BattleStart.LastStand) StartChoice=(BattleStart)start;
            hud = FieldHud.Create(this);
            titleVisits=SavedOptions.Read("TitleCamp",0);
            dropUses=SavedOptions.Read("DropOffUses",0);
            buildUses=SavedOptions.Read("BuildUses",0);
            flightHint=SavedOptions.Read("FlightHint",0)==0;
            wheelHint=SavedOptions.Read("WheelHint",0)==0;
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

        // From the click to the first picture of the battle, or of the camp behind the title. The first picture counts:
        // what it needs for the first time is part of the wait.
        double setOutAt, stoodAt;
        void NoteArrival(bool leaving)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            // Another land asked for in the same picture would only stretch the time.
            if (!leaving) Debug.Log($"Siltline arrival: {(AtTitle ? "title" : "battle")} on {Game.Map.Layout.Id} standing {now-setOutAt:F1} s after it was asked for, " +
                $"its first picture {(now-stoodAt)*1000:F0} ms");
            setOutAt=stoodAt=0;
        }

        // The page on the way in opens over the scene that is there. That scene is finished once more, for the
        // picture the page keeps, and goes with the next frame.
        void Load(MatchRules rules,Panel destination,bool train=false,ShortWar.Opening opening=null)
        {
            setOutAt=Time.realtimeSinceStartupAsDouble;
            // The way there opens whatever becomes of the notes on the last battle or the words of the page.
            Frame.Part(this,static play => play.Diagnostics.EndMatch("left"));
            Frame.Part((hud,battle:destination==Panel.Main ? (MatchRules?)null : rules,train,fresh:!world),
                static x => x.hud.SetOut(x.battle,x.train,x.fresh));
            loading=Approach(loading,rules,destination,train,AtTitle && destination==Panel.Field && !train,opening).GetEnumerator();
            AudioListener.pause=true;
            Push(Panel.Loading);
        }

        // Milliseconds a frame may go on building: little behind an open menu, more on the way in, where the page only
        // has to keep moving, and most while nobody looks. At 9 ms half of every wait was spent on the display.
        internal static int LoadStep { get; private set; }=9;

        // A land that is still coming in behind the menu is finished before anything else begins.
        IEnumerable<object> Approach(IEnumerator<object> running,MatchRules rules,Panel destination,bool train,bool fromTitle,ShortWar.Opening opening)
        {
            using (running) while (running?.MoveNext()==true) yield return null;
            // The camp can become the battle. A replay or LAN game already carries its own opening history.
            if (opening==null && !train && destination!=Panel.Lan && !ReplaySeed.HasValue) rules=SavedOptions.WithOpeningHistory(district,rules);
            if (opening==null && ChosenArmy!=null && !train && destination==Panel.Field && !ReplaySeed.HasValue && !Lan.Active)
                opening=ShortWar.Opening.Battle(ChosenArmy,rules,SelectedLayout);
            ChosenArmy=null;
            if (opening==null && !WarBattle && fromTitle && Stands(rules))
            {
                hud.MeetCommander(Game);
                View.Strike();
                Rig.EndCampShot();
                foreach (var _ in Rehearse(Panel.Field)) yield return null;
                SetRoot(Panel.Field);
                SetPhase(0);
            }
            else foreach (var _ in BuildBattle(rules,destination,train,opening:opening)) yield return null;
        }

        // A battlefield that can't be built never keeps the player on the page. The way leads back to the title of a
        // first start, which asks for nothing the player has chosen. If that fails too, the page stays and says so.
        bool turnedBack;
        void TurnBack()
        {
            bool last=turnedBack;
            turnedBack=true;
            loading=null;
            (district,Setup)=(District.RedSalt,new MatchRules(BattleMode.TownControl,rival:MatchRules.DefaultDifficulty));
            Load(Setup,Panel.Main);
            if (last) loading=Stay().GetEnumerator();
            hud.TurnBack(last);
            if (Lan.Stage!=LanStage.Idle) Lan.Dispose();

            static IEnumerable<object> Stay() { while (true) yield return null; }
        }

        // The battle behind the title is the one that is wanted, and nothing has touched it.
        bool Stands(MatchRules rules) => Game.Winner==0 && Game.Ticks==0 && Game.Rules.Equals(rules) &&
            Game.Map.Layout.Id==district && !View.Guests;

        // The battle stands and the page still covers it: what it needs is built now (FieldWarmup), and before a battle its parts
        // are weighed (ChipWeigh). If a step fails, the battle opens all the same.
        IEnumerable<object> Rehearse(Panel destination)
        {
            if (Menu!=Panel.Loading) yield break;
            SetPhase(Game.Seconds);
            var camp=destination==Panel.Main ? Camp.Of(Game.Map,titleVisits) : null;
            foreach (var _ in Safely(FieldWarmup.Finish())) yield return null;
            foreach (var _ in Safely(FieldWarmup.Look(this,video,camp))) yield return null;
            if (camp!=null || destination==Panel.Field) foreach (var _ in Safely(ChipWeigh.Run(View,Rig,video,this,camp:camp))) yield return null;
            if (destination==Panel.Field) foreach (var _ in Safely(ChipTurns.Warm(View,Rig,video,this))) yield return null;

            IEnumerable<object> Safely(IEnumerable<object> pictures)
            {
                using var steps=pictures.GetEnumerator();
                while (true)
                {
                    bool more=false;
                    Frame.Part(steps,step => more=step.MoveNext());
                    if (!more) yield break;
                    yield return null;
                }
            }
        }

        // A picture for nobody. Without the game nothing sounds, shakes or is remembered.
        internal void Unseen()
        {
            video.Fit(-1,0,playing:false);
            View.Display(Rig.Lens,Mathf.Min(Time.deltaTime,.05f),Phase,0,Picture,OpenRoofs);
        }

        // Next time the title opens, the army camps at the other place. A fresh start goes on with the camp
        // in the picture it greets the player with.
        int titleVisits;

        // The camp of the title stands on the chosen land. Until it does, the painted map stands in for it.
        internal bool CampReady => loading==null && AtTitle && Game.Map.Layout.Id==SelectedDistrict;
        // The chosen army, or the lens after a battle, is still on its way there.
        internal bool CampWaits => AtTitle ? (Lan.Stage==LanStage.Idle || Lan.Lobby) && !(CampReady && View.Camped==CampArmy) :
            Root==Panel.Report && way<1;

        // Existing scripted fixtures need a synchronous reset. The player always
        // advances the same builder a slice at a time through Update.
        internal void Restart(MatchRules rules)
        {
            Diagnostics.EndMatch("left");
            foreach (var _ in BuildBattle(rules,Panel.Field)) { }
            Diagnostics.BeginMatch(Game,Voices);
        }

        // Without a destination the menu stays as it is and answers all the while.
        IEnumerable<object> BuildBattle(MatchRules rules,Panel? destination,bool train=false,Skirmish rebuilt=null,ShortWar.Opening opening=null)
        {
            if (rebuilt==null) CloseReplay();
            LeaveAir();
            CloseDroneView();
            Training.End();
            Relief.End();
            yield return null;
            // The marks come last. Without them the last battle failed on its way in and is only partly there.
            bool whole=marks!=null;
            // Only the same district with the same starting yards can reuse ground geometry.
            using var survey=whole && Game.Map.Layout.Id==SelectedDistrict && Game.Map.Layout.Armies==rules.TeamCount
                ? View.DetachSurvey() : null;
            // The undamaged ground the last battle was planned on serves the next one of the same starts.
            var ground=whole && Game.Map.Layout.Id==SelectedDistrict && Game.Rules.TeamCount==rules.TeamCount && Game.Rules.Pairs==rules.Pairs
                ? Game.StartingGround : null;
            bool moving=false, first=!world;
            if (world)
            {
                moving=!whole || Game.Map.Layout.Id!=SelectedDistrict || !Game.Rules.SameArmies(rules) || View.Guests;
                HaltInput();
                if (Game!=null) Game.OwnDesk.Notice -= Notify;
                if (Sounds!=null)
                {
                    if (Game.Ticks>0) lastBanter=Sounds.Banter.Book;
                    Game.OwnDesk.Reported -= Sounds.Report;
                }
                chipFight.End();
                // What can't be cleared away never keeps the next battle from starting.
                Frame.Part(View,static view => view?.Dispose());
                Frame.Part(marks,static marks => marks?.Dispose());
                Frame.Part(Voices,static voices => voices?.Dispose());
                Voices=null;
                View=null;
                marks=null;
                Sounds=null;
                Rig?.Detach();
                Rig=null;
                ambience.Ear.ClearField();
                ambience.Ear.View=null;
                Game=null;
                // The play logs close their battle, and nothing the pointer last touched keeps it.
                flights.Step(null);
                standing.Step(null,0);
                now=default;
                messageValid=null;
                fieldUnit=null;
                (flight,flightAsked)=(null,default);
                (Arrival,TargetRequest,DeliveryNotice)=(null,null,null);
                firstInside=null;
                inside.Clear();
                recalled.Clear();
                arrivalPosts.Clear();
                (garrisonKey,garrisonPlan)=(default,null);
                if (rebuilt==null) (Report,Review)=(null,null);
                attackPreview.Begin(null);
                trenchProbe=default;
                TrenchAttack=null;
                Selection.Clear();
                System.Array.Clear(Points,0,Points.Length);
                FriendOrders.Clear();
                movePreview.Clear();
                MoveSentAt=float.NegativeInfinity;
                ClearControlGroups();
                Picture.Clear();
                hoveredSite=null;
                Hovered=null;
                HoveredStructure=House=null;
                HoveredWork=null;
                trenchSelection.Clear();
                ResetBuild();
                hud.ClearBattle(keepReport:rebuilt!=null);
                world.gameObject.SetActive(false);
                Destroy(world.gameObject);
                yield return null;
                // Let Destroy finish, then reclaim the old grids before the next battle takes its own. The heap never
                // shrinks, so what a film or a jump leaves here would stay for good.
                if (loading!=null) System.GC.Collect();
            }
            // LAN setup and rejoin share the host's seed. Local checks use the fixed opening.
            bool network=destination==Panel.Lan && Lan.NeedsBuild;
            int seed=ReplaySeed ?? (network ? Lan.Seed : train || Application.isBatchMode ? 0 : System.Environment.TickCount);
            // A city takes the rules seconds. They lay it out while the old models are cleared away or the shaders warm up,
            // and the page goes on being drawn.
            if (opening is { Solo:false }) seed=War.Seed;
            var raising=rebuilt==null ? Raise(SelectedLayout,rules,seed,ground,opening) : null;
            ground=null;
            if (first) FieldWarmup.Run();
            // The last map's houses and the last armies' vehicles stay loaded until somebody asks.
            AsyncOperation sweep=null;
            if (moving && loading!=null)
            {
                hud.DetachSurvey();
                sweep=FieldWarmup.Unload();
            }
            while (sweep is { isDone: false } || raising is { IsCompleted: false }) yield return null;
            world = new GameObject("Match").transform;
            world.SetParent(transform, false);
            yield return null;
            Watching=false;
            Game = rebuilt ?? raising.GetAwaiter().GetResult();
            if (rebuilt==null) warOpening=opening;
            Game.Fault=Frame.Fault;
            ambience.Reset(Game.Map);
            // Each LAN player sees and commands from their own side.
            if (network) Game.Viewer=Lan.LocalSide;
            if (!train && (destination==Panel.Field || network)) hud.MeetCommander(Game);
            NextRival=hud.EnemySlot(0);
            Game.OwnDesk.Notice += Notify;
            Rig = new FieldCamera(lens, Game.Map, Game.Viewer) { Bindings=Prefs.Keys };
            openingRoute=null;
            bool pickup=rules.Contest.Pickup;
            var ahead=Game.ForwardObjective(Game.Viewer);
            if (ahead==null && Game.Towns.Count>0) ahead=(pickup ? Game.Wells : Game.Viewer==1 ? Game.Towns[1] : Game.EastGate).Center;
            if (ahead is Vector2 objective)
            {
                // A battle opens on the army's own base, unless its first squad starts out in the field.
                var yard=Game.Own.Yard;
                var squad=Game.OwnGroups.Count>0 ? Game.OwnGroups[0].Position : yard;
                bool home=Vector2.Distance(squad,yard)<=ControlHistory.YardReach;
                Rig.Center(home ? yard : squad);
                // Keep the first trip available even after the squad moves or is lost.
                var start=home || pickup && Game.Viewer==1 ? yard : squad;
                openingRoute=(start,objective);
            }
            EndVisits();
            Rig.Halt();
            yield return null;
            View = new FieldView(Game, world) { Foley=ambience.Foley };
            yield return null;
            foreach (var _ in View.Build(survey)) yield return null;
            ambience.Ear.View=View;
            if (rebuilt==null && (AtTitle || destination==Panel.Main))
            {
                var clock=System.Diagnostics.Stopwatch.StartNew();
                while (!View.Pitch(Camp.Of(Game.Map,titleVisits),CampArmy,display:Army?.Display))
                {
                    if (clock.ElapsedMilliseconds<LoadStep) continue;
                    yield return null;
                    clock.Restart();
                }
            }
            foreach (var _ in FieldAudio.Unpack()) yield return null;
            Sounds = new FieldAudio(Game, world) { Ear=ambience.Ear };
            View.Banter=Sounds.Banter;
            Sounds.Banter.Book.Follow(lastBanter);
            Game.OwnDesk.Reported += Sounds.Report;
            Voices = new SquadVoices(Game, world) { Nearby=Sounds.Banter };
            Sounds.Voices=Voices;
            ApplyOptions();
            marks = new FieldMarks(this, world);
            hud.PinLayer(MapLayer.Field);
            hud.ResetPanels();
            hud.Tab = 0;
            if (destination is Panel next && loading!=null) foreach (var _ in Rehearse(next)) yield return null;
            if (destination is Panel panel) SetRoot(panel);
            Mode = Tool.Select;
            soloSpeed=1;
            soloPaused=following=false;
            Minimal = false;
            SelectedPerson = -1;
            MenuTime = remainder = Pulse = toastUntil = 0;
            SetPhase(0);
            TrenchNeeded=0;
            TrenchPlaces.Clear();
            Path.Clear();
            OpenRoofs.Clear();
            Message = Invalid = null;
            hud.OpenAtStart=(rebuilt==null || Game.Rules.Contest.Sandbox) && !train;
            if (train) Training.Start();
        }

        internal void SetPhase(float seconds)
        {
            Phase=seconds;
            // The title has its own hour. Settings preview the light chosen for battle.
            Frame.Part(this,static play =>
            {
                bool title=play.AtTitle && play.Menu!=Panel.Options;
                if (play.video.UpdateLighting(play.Game.Map.Layout.Id,play.Phase,title,title ? null : play.View?.Effects.Storm)) play.Rig.RefreshHaze();
            });
        }

        void ApplyOptions()
        {
            Diagnostics.SetEnabled(Prefs.Diagnostics.Enabled);
            sharing.SetEnabled(Diagnostics.CanShare && Prefs.ShareMatches);
            bool record=Prefs.Diagnostics.Enabled && !Diagnostics.DisabledByFlag;
            if (record!=Recording)
            {
                Recording=record;
                ResetFrameStats();
                Recorder.Clear();
                firstUse?.Dispose();
                firstUse=record ? new FirstUse() : null;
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
            // A field on its way takes the rest when it stands.
            if (Sounds==null) return;
            Rig.PanSpeed = Prefs.Pan.Factor;
            // In a check nobody holds the mouse, and it lies in the corner.
            Rig.EdgePan = Prefs.Edge.Enabled && !SavedOptions.Check;
            Rig.ZoomSpeed = Prefs.Zoom.Factor;
            Rig.TurnSpeed = Prefs.Turn.Factor;
            Rig.ShiftBoost = Prefs.Boost.Factor;
            Rig.ReverseWheel = Prefs.Invert.Enabled;
            // Versus never shows a player what the other side's troops see.
            View.RevealEnemies=(!Prefs.FogOfWar.Enabled || Game.Rules.Contest.Sandbox) && !AgainstPlayers;
            View.SetDetail(Prefs.Scenery.Factor,Prefs.Foliage.Factor,Prefs.Particles.Value);
        }

        internal bool AgainstPlayers => Lan.Stage!=LanStage.Idle && Lan.Versus;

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
            else
            {
                if (option.Selected!=choice && Prefs.MixerSlider(option)) keys.Offer(KeySound.Step);
                option.Choose(choice);
            }
            bool window=option==Prefs.Window || option==Prefs.Size || option==Prefs.Refresh || (option==null && Prefs.Page==0);
            if (option==Prefs.Size || (option==null && window)) Prefs.UpdateRates();
            SavedOptions.Save();
            ApplyOptions();
            if (option!=Prefs.Mute && Prefs.Page<3) video.Apply(window);
        }

        // Behind the loading page the lens rests from its last look (FinishFrame) until the page lifts. Turned to
        // nothing it would still grade and sharpen an empty picture of the whole screen in every frame.
        bool resting;
        void Rest()
        {
            if (!lens.enabled) return;
            resting=true;
            lens.enabled=false;
        }

        void LateUpdate()
        {
            if (Menu==Panel.Loading) { if (View==null) Rest(); }
            else if (resting) lens.enabled=!(resting=false);
            Frame.Part(this,static play => play.keys.Flush(play.Menu,play.hud.OpenPanel,play.Lan,play.Sounds?.Mixer));
            Frame.Part(this,static play => play.ambience.Passage(play.Root,play.CampArmy,play.Game,play.Away || play.Muted,
                !string.IsNullOrEmpty(play.Voices?.Caption),play.View));
        }

        internal void BoundKey() => keys.Offer(KeySound.Bind);
        void SelectSound() => keys.Offer(KeySound.Select);
        internal void OrderSound(bool success)
        {
            keys.Offer(success ? KeySound.Sent : KeySound.Refused);
            if (success) Voices?.Ordered();
        }

        void NotifyPlacementCommit(Vector2 at)
        {
            keys.Offer(KeySound.Placed);
            View.Effects.SiteCommit(FieldEffects.GroundPoint(Game.Map,at),Plan.Radius);
        }

        void BeginBattle()
        {
            video.BeginBattle();
            chipFight.End();
            (chipTurns,chipFight)=(new(),new());
            // The title has said what goes out after a battle, and this one begins: the switch stays as it stands.
            if (hud.EndSummaries()) ChangePreference(Prefs.Diagnostics,Prefs.Diagnostics.Selected);
            Diagnostics.BeginMatch(Game,Voices);
            if (!Lan.Active) BeginSolo();
            else Notify(!Lan.Versus ? "LAN co-op · Every player shares command" :
                "LAN · "+hud.YourArmy(Game.Rules));
            keys.Offer(KeySound.Begin);
            if (Training.Active || Game.Ticks!=0) return;
            if (WarBattle && War.LessonLine!=null)
            {
                Notify(War.LessonLine+" "+War.Expect);
                return;
            }
            string opponents=null;
            // In the playground nobody leads an army before the player has put one there.
            if (!Game.Rules.Contest.Sandbox) foreach (var army in Game.sides)
                if (Game.Rules.Hostile(Game.Viewer,army.Side) && Game.Planner(army) is Commander opponent)
                    opponents+=(opponents==null ? "Facing " : " · ")+opponent.Name+" ("+MatchRules.FactionName(army.Faction)+")";
            if (opponents!=null) Notify(Message==null ? opponents : Message+" · "+opponents);
        }

        void SetRoot(Panel panel)
        {
            if (panel==Panel.Field && Menu!=Panel.Field)
            {
                Rig.Halt();
                hud.ClosePreviews();
            }
            if (AtTitle && panel!=Panel.Main) titleVisits++;
            if (Menu==Panel.Options) hud.CloseKeys();
            CloseArmy();
            dialogs.Clear();
            Root=panel;
            hud.ResetMenuFocus();
            if (panel!=Panel.Field)
            {
                if (battleFile==null && solo!=null) EndRecording();
                LeaveAir();
                SetLive(false);
            }
        }

        void Push(Panel panel)
        {
            if (Menu==Panel.Options) hud.CloseKeys();
            Diagnostics.Push(panel);
            dialogs.Push(panel);
            hud.ResetMenuFocus();
            SetLive(false);
        }

        void Back()
        {
            if (OnCourse || Seeking) { LeaveCourse(); return; }
            if (Menu==Panel.Options && hud.BackFromKeys()) return;
            if (Menu==Panel.Report && Review is not { Over:false })
            {
                if (ReplayPage>=0) ReplayPage=-1;
                else if (hud.ReportPage!=0) hud.ShowReport(0);
                else Act(Action.Block);
                return;
            }
            keys.Offer(KeySound.Close);
            if (Menu==Panel.Report) { EndReview(); return; }
            if (Menu==Panel.War) hud.LeaveWar();
            if (Menu==Panel.Army) LeaveArmy();
            Diagnostics.Back(Menu);
            if (Menu==Panel.Updates) Installer.Abort();
            if (Menu==Panel.WhatsNew) hud.SelectNews(0);
            if (Menu==Panel.Lan)
            {
                if (hud.ChoosingSeat) hud.EditSeats(0);
                // Closing a lobby others sit in is asked first, as leaving a battle is.
                else if (Lan.Hosting && Lan.Count()>1) Push(Panel.Leave);
                else EndLan();
                return;
            }
            if (Menu==Panel.Field && Mode==Tool.Stage) DropTool();
            else if (Menu == Panel.Field) Cancel();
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
            // A returning player's battle is rebuilt behind the lobby page, so the rebuild may take most of each frame:
            // 50 ms still answers the page. A slice the length of one screen frame gains nothing with VSync.
            steps=Lan.Advance(Time.unscaledDeltaTime,.05,int.MaxValue);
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
            else if (stage!=Lan.Stage) hud.ResetMenuFocus();
        }

        void OnDestroy()
        {
            EndName();
            CloseReplay();
            // Do not start an HTTP request while Unity is tearing down.
            sharing.Dispose();
            Diagnostics?.EndMatch("left");
            flights.Close();
            Diagnostics?.Dispose();
            Installer?.Abort();
            Updates?.Dispose();
            firstUse?.Dispose();
            Lan.Quit();
            Voices?.Dispose();
            ambience?.Dispose();
            loading?.Dispose();
            Rig?.Detach();
            chipFight.End();
            video?.Restore();
            View?.Dispose();
            marks?.Dispose();
            if (Game!=null && Sounds!=null) Game.OwnDesk.Reported -= Sounds.Report;
        }

        void ReleasePointer()
        {
            if (Aiming)
            {
                View?.ClearArrivals();
                if (MoveSentAt<0) movePreview.Clear();
            }
            Aiming=aimTrench=rotatingSite=CallsOff=false;
            dropCarrier=null;
            HeldHouse=null;
            aimTown=null;
            aimHouse=null;
            townPlans.Clear();
            TownReserve=null;
            nextTownSample=0;
            AimHeading=default;
            Dragging = draggingMap = panningMap = turningView = false;
            mapPressTarget=null;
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
            sightHold=default;
            ReleasePointer();
            if (InAir) StopAirMotion();
            plainTab=false;
            Rig?.Halt();
        }

        void BeginNavigation(int person = -1, bool keepMap=false)
        {
            CloseDroneView();
            EndVisits();
            if (!keepMap) hud.LeaveMap();
            ReleasePointer();
            Rig.CancelNavigation();
            following = false;
            SelectedPerson = person;
        }

        // A jump keeps the way back: to the view it left, or to the first one of a run of jumps. A hand pan ends the run.
        bool panned;
        void Jump(int person=-1,bool keepMap=false)
        {
            var origin=!panned && beforeReports is { } first ? first : (Rig.Focus,Rig.Span,Rig.Bearing,Rig.FocusRise);
            BeginNavigation(person,keepMap);
            (beforeReports,panned)=(origin,false);
            visiting=default;
        }

        void FrameBase(Vector2 point)
        {
            if (hud.OrdersOpen) Rig.Locate(point,hud.CommandView,zoom:FieldCamera.Opening);
            else Rig.Frame(point);
        }

        void EndVisits()
        {
            beforeReports=null;
            visitRoof=-1;
            radioCaller=default;
            newestAlert=lastAlert=0;
        }

        // The log can gain a line between drawing a row and clicking it.
        // Resolve by serial, never by list position or a unit's live transform.
        void VisitReport(int serial)
        {
            if (serial!=0 && Visiting(Action.VisitReport,serial)) { ReturnToView(); return; }
            var chosen=hud.Alert(serial,lastAlert,newestAlert,out int head);
            var source=chosen.Serial!=0 && (uint)chosen.Unit<Game.OwnGroups.Count ? Game.OwnGroups[chosen.Unit] : null;
            var fix=chosen.Position ?? (source is { ReportedAt:>=0 } ? source.Position : (Vector2?)null);
            if (fix is not Vector2 point)
            {
                Notify(serial==0 ? "No alert to go to yet" : "That report is no longer in the log");
                return;
            }
            // A sighting is about the contact, not the unit which called it in.
            // Keep historical fixes and wrecks where the report put them.
            bool live=chosen.Kind is DeskUpdate.UnderFire or DeskUpdate.Incoming or DeskUpdate.Pinned or DeskUpdate.Hull or DeskUpdate.ManDown;
            if (source!=null && chosen.Position.HasValue && (source.ReportedAt!=chosen.ObservedAt || source.Position!=point))
            {
                if (!live || Game.Ticks-chosen.At>=CommandPost.FightQuiet ||
                    (source.Position-point).sqrMagnitude>FieldCamera.Opening*FieldCamera.Opening) source=null;
            }
            Town fight=null;
            if (chosen.Kind==DeskUpdate.Contested)
                foreach (var town in Game.Towns)
                    if (town.Center==point && town.Contested)
                    {
                        point=TownFight(town,View.Observe(town)) ?? point;
                        fight=town;
                        break;
                    }
            Visit(Action.VisitReport,chosen.Serial,point,hud.ReportText(chosen),hud.ReportAge(chosen),source,fight);
            if ((live || !chosen.Position.HasValue) && source is { Stats:{ Human:false } })
                radioCaller=(source,source.Position,default,Game.Sections(source.Side)[source.Id].ReportInterval*Skirmish.Step);
            if (serial==0) { newestAlert=head; lastAlert=chosen.Serial; }
            hud.Acknowledge(chosen.Serial);
        }

        void Visit(Action action,int id,Vector2 point,string label,string age,Group source=null,Town fight=null)
        {
            Jump(SelectedPerson);
            visiting=(action,id);
            if (hud.Dispatches) hud.Fold();
            // A formation centre can be empty. Prefer a fighting member, then
            // the closest reported man. Never consult the simulation's live poses.
            float best=float.PositiveInfinity, up=0;
            bool fighting=false;
            var target=point;
            int block=fight?.BlockAt(point) ?? -1;
            if (block>=0)
            {
                foreach (var unit in Game.OwnGroups)
                    if (Game.Ticks-unit.ReportedAt<CommandPost.FightQuiet) Consider(unit);
            }
            else if (source!=null) Consider(source);

            void Consider(Group unit)
            {
                if (unit.LostAt>=0 || unit.Safe || unit.ReportedAt<0) return;
                foreach (ref readonly var man in unit.Reports)
                {
                    if (!man.OnField || man.At<0) continue;
                    bool active=man.Firing || man.UnderFire;
                    if (block>=0 && (!active || fight.BlockAt(man.Position)!=block)) continue;
                    float distance=(man.Position-point).sqrMagnitude;
                    if (active==fighting ? distance>=best : !active) continue;
                    (best,fighting,target,up,visitRoof)=(distance,active,man.Position,man.FlightHeight,man.Building);
                }
            }
            if (visitRoof>=0) OpenRoofs.Add(visitRoof);
            Rig.Visit(target,hud.CommandView,hud,up);
            Mark(target);
            Notify(age==null ? label : $"{label}  ·  {age}",true);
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

        bool AirShortcut(Keyboard k) => !Watching && Prefs.Keys.Press(k,Action.AirView);

        // Measure the previous Update interval, independent of captureFramerate
        // and the gameplay time caps. Background time never enters percentiles.
        int collections, gapCount, steeringFrames, slowSteering, slowRun, longestRun;
        double previousUpdate, lastNote, lastPicture, focusedMs, gapMs;
        float noted, notedPicture;
        long previousCpu;
        bool inGap;
        internal bool Recording { get; private set; }
        double gpuSum, gpuWorst;
        int gpuSamples;
        readonly List<float> frameTimes = new List<float>(4096);
        // The last five seconds of input and camera, dumped to the log on F8, on
        // unprompted camera motion and on stalls (see FlightRecorder).
        public readonly FlightRecorder Recorder = new FlightRecorder();
        FirstUse firstUse;
        internal void Reached(Stretch stretch) => firstUse?.Reached(stretch);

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
            FieldWarmup.Learn();
            if (!Recording && !Timings.On) return;
            firstUse?.Note();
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
                firstUse?.Pick(Recorder.Gpu,wall,Rig.Span,View);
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
                // One note in two seconds, but a stall never hides behind a much shorter one noted just before.
                if (wall > 30 && (now-lastNote >= 2 || wall > 2*noted+50))
                {
                    noted = wall;
                    lastNote = now;
                    int people = 0;
                    foreach (var g in Game.OwnGroups) people += g.Reports.Length;
                    Debug.Log($"Slow frame {Time.frameCount}: {wall:F0} ms ({cpu:F0} ms main-thread CPU) at {Game.Seconds:F0} s" +
                        (steering ? " (steering)" : "") +
                        $"; last frame sim {SimulationMs:F1} ms ({StepsThisFrame} ticks), field {FieldMs:F1}, marks {MarksMs:F1}, " +
                        $"hud {hud.BuildMs:F1}, gpu {gpu:F1}, collections {gc-collections}; span {Rig.Span:F0} m, {hud.OpenPanel}" +
                        $"{(Following ? ", following" : "")}, {MatchSpeed}x, {Game.OwnGroups.Count} units, {people} people, focused {Application.isFocused}" +
                        (Timings.On ? "; parts over 1 ms: "+Timings.Heavy(Timings.Part.PreGround,Timings.Part.Counters) : "") +
                        (firstUse!=null ? "; "+firstUse.Clock()+"; "+Processor.Report()+firstUse.Report() : ""));
                }
                // The same picture comes back a few frames later with the time each thread and the GPU spent on it.
                if (Recorder.Whole > 30 && (now-lastPicture >= 2 || Recorder.Whole > 2*notedPicture+50))
                {
                    notedPicture = Recorder.Whole;
                    lastPicture = now;
                    Debug.Log($"Slow picture: {Recorder.Whole:F0} ms, main thread {Recorder.Main:F1} and {Recorder.Wait:F1} waiting to show it, " +
                        $"drawing thread {Recorder.Drawing:F1}, gpu {Recorder.Gpu:F1}; {Recorder.Way}");
                }
                if (focusedMs >= 30000)
                {
                    frameTimes.Sort();
                    int n = frameTimes.Count, over = 0;
                    foreach (float t in frameTimes) if (t > 25) ++over;
                    Debug.Log($"Frames over 30 s: {n}, p50 {frameTimes[n/2]:F1} ms, p95 {frameTimes[n*95/100]:F1}, p99 {frameTimes[n*99/100]:F1}, " +
                        $"max {frameTimes[n-1]:F0}, {over} over 25 ms; gpu mean {(gpuSamples > 0 ? gpuSum/gpuSamples : 0):F1} ms, worst {gpuWorst:F1}; " +
                        $"steering {slowSteering}/{steeringFrames} over 25 ms, longest run {longestRun}; " +
                        $"excluded {gapCount} focus gaps ({gapMs:F0} ms); {(AtTitle ? "title" : "battle")} on {Game.Map.Layout.Id} at {Game.Seconds:F0} s, {MatchSpeed}x, view {Rig.Span:F0} m");
                    if (firstUse!=null) Debug.Log(firstUse.Chip());
                    if (View?.CityReport() is { } masons) Debug.Log(masons);
                    if (Timings.On)
                    {
                        Debug.Log("Timings simulation per tick: "+Timings.Report(Timings.Part.Tick,Timings.Part.Routes));
                        if (Game.SlowStep() is { } step) Debug.Log("Slowest step: "+step);
                        Debug.Log("Timings view per frame: "+Timings.Report(Timings.FirstView,Timings.Part.Counters));
                        // A check owns its whole sampling window, even across several reports.
                        if (!SavedOptions.Check) Timings.Reset();
                    }
                    ResetFrameStats();
                }
            }
            inGap = gap;
            collections = gc;
        }

        // The menu works on while the land behind it changes. There is no field to order about.
        void AnswerMenu()
        {
            if (!(FocusOverride ?? (Application.isFocused || Application.isBatchMode))) return;
            var mouse=Mouse.current;
            if (mouse!=null) Pointer=mouse.position.ReadValue();
            var hit=hud.Hit(Pointer,out _);
            bool current=hud.BeginPointerFrame(draggedMixer!=null), pause=false;
            var before=Menu;
            if (Keyboard.current is Keyboard keyboard) KeyboardOrders(keyboard,ref pause);
            if (current && mouse!=null && Menu==before && hud.LayoutCurrent) MouseOrders(mouse,hit,false,ref pause);
        }

        void Update()
        {
            // A Mac starting behind another window initially runs at 15 fps.
            // Restore the chosen rate as soon as focused, including during load.
            Pace(Application.isFocused);
            // While one drives, the mouse turns the view. It must not run out of the window on the way.
            bool sighting=Sighting && Application.isFocused;
            Cursor.visible=!sighting;
            // In full screen a pointer pushed to the side of a battle mustn't slip onto another monitor, or the view
            // stops. Menus let it cross. Unity can't hold it on a Mac, and a window stays a window.
            bool penned=Application.isFocused && Menu==Panel.Field && Rig is { EdgePan:true } &&
                Screen.fullScreenMode!=FullScreenMode.Windowed;
            var hold=sighting && !Application.isBatchMode ? CursorLockMode.Locked :
                penned ? CursorLockMode.Confined : CursorLockMode.None;
            if (Cursor.lockState!=hold) Cursor.lockState=hold;
            hud.Unveil();
            bool arriving=loading!=null;
            if (stoodAt>0) NoteArrival(arriving);
            if (arriving)
            {
                if (Menu==Panel.Loading && Root!=Menu) SetRoot(Panel.Loading);
                hud.SetVerticesDirty();
                LoadStep=Menu!=Panel.Loading ? 9 : Application.isFocused ? 24 : 80;
                bool? more=null;
                Frame.Part(this,play => more=play.loading.MoveNext());
                if (more==null) TurnBack();
                if (more!=false)
                {
                    if (Menu!=Panel.Loading) AnswerMenu();
                    return;
                }
                loading.Dispose();
                loading=null;
                turnedBack=false;
                if (setOutAt>0) stoodAt=Time.realtimeSinceStartupAsDouble;
                hud.Arrive();
                if (Lan.NeedsBuild && !AtTitle) Lan.Loaded(Game);
                else if (Menu==Panel.Field) BeginBattle();
            }
            var before=Menu;
            int beforeLan=Lan.MenuRevision;
            var beforeAir=(InAir,Mode==Tool.AirStation);
            var previousMode=Mode;
            bool waitingForBuild=BuildPending,waitingForTarget=TargetPending;
            bool wasPaused=Paused;
            int beforeNetwork=Game.Ticks;
            int beforeSelection=selectionRevision;
            int guestSteps=0;
            double guestMs=0;
            if (Lan.Stage!=LanStage.Idle)
            {
                UpdateLan(out guestSteps,out guestMs);
                if (guestSteps!=0) RefreshSelection();
                // A reply can replace the entire view before input. Discard
                // presses aimed at the old controls on this frame.
                if (InAir || airRequest!=null || Mode==Tool.AirStation) SyncAir();
            }
            Frame.Part((play:this,arriving),static x =>
            {
                var play=x.play;
                var clock=play.Recorder;
                clock.Measure();
                bool field=play.MeasuringField(x.arriving);
                string step=play.video.Fit(play.chipFight.Busy ? -1 : clock.Gpu,Time.unscaledDeltaTime,field,
                    Mathf.Max(clock.Main-Mathf.Max(0,clock.Wait),clock.Drawing),field ? play.Rig.Span : 0,field ? play.Game.People.Count : 0);
                if (step!=null && x.play.Recording) Debug.Log(step);
                play.chipTurns.Step(play.video,clock.Gpu,Time.unscaledDeltaTime,field,play.Rig.Span);
                if (play.View!=null) play.chipFight.Step(play.View,play.Rig,play.video,clock.Gpu,Time.unscaledDeltaTime,field && !play.chipTurns.Busy,play.Paused);
            });
            if (Recording && (Time.frameCount==120 || Time.frameCount==600))
                Debug.Log($"Siltline rendering: frame {Time.frameCount}, focused={Application.isFocused}");
            bool focused = FocusOverride ?? (Application.isFocused || Application.isBatchMode);
            if (focused != hadFocus)
            {
                hadFocus = focused;
                if (!focused && !Modal && !Lan.Active && Prefs.FocusPause.Enabled) soloPaused=true;
                BeginFocusTransition();
                if (Recording) Debug.Log($"Siltline focus: {(focused ? "back" : "lost")} at {Time.realtimeSinceStartup:F1} s");
            }
            if (focusTransition) ResetSessionInput(focused);
            // Throttle drawing separately from updates while the window is away.
            Away = !focused;
            int interval = focused ? 1 : BackgroundInterval();
            if (UnityEngine.Rendering.OnDemandRendering.renderFrameInterval != interval)
                UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = interval;
            // The pointer and keys still belong to the previous screen on a LAN transition.
            bool acceptInput = !arriving && HandsOff<=0 && Menu==before && focused && !focusTransition &&
                (Root!=Panel.Field || Game.Winner==0 && (!Game.Own.Beaten || Watching)) &&
                (before!=Panel.Lan || beforeLan==Lan.MenuRevision) &&
                previousMode==Mode && waitingForBuild==BuildPending && waitingForTarget==TargetPending &&
                beforeAir==(InAir,Mode==Tool.AirStation) && beforeSelection==selectionRevision;
            // Acknowledge the last focused layout before Back can close it.
            if (acceptInput && Menu==Panel.WhatsNew && Updates.NewsPending && hud.HasPanelControl(Action.NewsTopic,0))
                Updates.MarkNewsSeen();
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
            if (!acceptInput || keyboard==null || CommandHeld || Modal) plainTab=false;
            SetLive(acceptInput && !Modal);
            if (groupSide!=Game.Viewer) ClearControlGroups();
            Frame.Part((play:this,gap:!acceptInput),static x => x.play.NoteFrame(x.gap));
            if (keyboard!=null && keyboard.f8Key.wasPressedThisFrame) Diagnostics.Mark();
            steering = false;
            // Local controls and solo play discard the window switch interval.
            float dt = arriving || focusTransition ? 0 : Mathf.Min(Time.deltaTime, .05f);
            bool resumed = focusTransition;
            focusTransition = false;
            // Each step may lose a frame of its own and never takes the others with it.
            Frame.Part((play:this,acceptInput,before,wasPaused,focused,resumed,arriving,dt),static x =>
                x.play.Control(x.acceptInput,x.before,x.wasPaused,x.focused,x.resumed,x.arriving,x.dt));
            Frame.Part(this,static play => play.Preview());
            var (elapsed,stopped,started)=Clock(dt,focused,resumed,arriving,guestSteps,guestMs);
            Frame.Part((play:this,beforeNetwork,dt),static x => x.play.Outcome(x.beforeNetwork,x.dt));
            Frame.Part(this,static play => play.Attend());
            Frame.Part(this,static play => play.Look());
            Draw(elapsed,stopped,started);
            // A press on the frame a jump completes still belongs to the picture on screen.
            if ((Seeking || seek!=null) && loading==null) FinishSeek();
            PrepareFilm();
#if UNITY_WEBGL && !UNITY_EDITOR
            // Input on a frame that changed screens belonged to the old panel.
            webInputPanel=acceptInput ? before : null;
#endif
        }

        // What the pointer and the keys say in this frame. Its steps share it, and each frame starts with an empty one: a
        // step that fails leaves nothing of the last frame to the ones after it.
        struct Reading
        {
            internal Action Wheel;
            internal Vector2 Drive;
            internal (Action action,int value) Hit;
            internal (Group group,int member,int? enemy,Structure house,Site site,Structure cutaway,Group behind) Pick;
            internal bool OpensMap,OpensDrawer,OverPanel,Panning,FieldLabel,UnitCard,CurrentLayout,Keys,WasModal,Interrupt,Pause,Reviewing;
        }
        Reading now;
        // FollowPick.enemy is a stable key. Draw rebuilds EnemyPoses before the HUD paints.
        internal (Group group,int member,int? enemy,Structure house,Site site,Structure cutaway,Group behind) FollowPick =>
            Following && Rig.Arrived && !Rig.InEyes ? now.Pick : default;

        // The pointer and the keys: the camera, the selection and the orders.
        void Control(bool acceptInput,Panel before,bool wasPaused,bool focused,bool resumed,bool arriving,float dt)
        {
            var keyboard=Keyboard.current;
            now=default;
            now.WasModal = Modal;
            now.Reviewing = acceptInput && Reviewing;
            if (Message!=null && FilmTime.Now>=toastUntil) Message=null;
            Pulse = Mathf.Max(0, Pulse - dt);
            HandsOff -= dt;
            var mouse = Mouse.current;
            var previousPointer=Pointer;
            if (Sighting) Pointer = Rig.Lens.pixelRect.center;
            else if (acceptInput && mouse != null) Pointer = mouse.position.ReadValue();
            ReadSightHold(keyboard,mouse);
            if (Boxing) boxStarted=true;
            // A release and another press can arrive together, even when a shortcut consumes this frame.
            var aimButton=mouse==null ? null : AimButton(mouse);
            if (Aiming && (aimButton==null || aimButton.wasPressedThisFrame ||
                !aimButton.isPressed && !aimButton.wasReleasedThisFrame)) ReleasePointer();
            if ((Dragging || draggingMap || turningView) && (mouse == null ||
                (!mouse.leftButton.isPressed && !mouse.leftButton.wasReleasedThisFrame)))
                ReleasePointer();
            now.Hit = hud.Hit(Pointer,out now.FieldLabel);
            now.UnitCard=hud.HitUnitCard;
            now.CurrentLayout=hud.BeginPointerFrame(Aiming || Dragging || draggingMap || turningView || Rig.Grabbing || airDragging || draggedMixer!=null);
            if (!now.CurrentLayout)
            {
                ReleasePointer();
                now.Hit=(Action.Block,0);
                now.FieldLabel=false;
            }
            // Nothing is pressed with the sight. What happens to lie over the middle of the picture stops no shot.
            if (Sighting && now.CurrentLayout) (now.Hit,now.FieldLabel)=((Action.Ground,0),false);
            // The sign of a unit that gets the order lies over the ground: what is under it is meant. Boarding and aid mean the unit.
            if (now.FieldLabel && now.Hit.action==Action.Unit && Selection.Contains(Game.OwnGroups[now.Hit.value]) &&
                (ModifierOrder || mouse?.rightButton.wasPressedThisFrame==true) && BoardTarget(now.Hit)==null && AidTarget(now.Hit)==null)
                (now.Hit,now.FieldLabel)=((Action.Ground,0),false);
            OverHud = now.Hit.action != Action.Ground;
            now.OverPanel=OverHud && !now.FieldLabel;
            // While placing a building, Q and E turn it instead of the camera.
            Rig.SpinLocked = Mode == Tool.Build && !Plan.Line;
            now.Keys=acceptInput && keyboard!=null && (now.WasModal || !CommandHeld);
            if (now.Keys && !now.WasModal && !InAir)
            {
                now.OpensMap=Prefs.Keys.Press(keyboard,Action.Chart);
                now.OpensDrawer=!Rig.SpinLocked && Prefs.Keys.Press(keyboard,Action.Recruit) ||
                    Prefs.Keys.Press(keyboard,Action.Build) || Prefs.Keys.Press(keyboard,Action.Traffic);
            }
            // While riding along with someone, the wheel zooms on them, not on the cursor.
            Rig.ZoomOnFocus = Following || Prefs.Anchor.Enabled;
            // Give the menu its opening frame, including a drag or wheel sample
            // delivered with the shortcut, before steering can consume it.
            now.Interrupt=keyboard!=null && !CommandHeld &&
                (Prefs.Keys.Press(keyboard,Action.Guide) || keyboard.escapeKey.wasPressedThisFrame || Live && AirShortcut(keyboard));
            Frame.Part((play:this,dt,previousPointer),static x => x.play.Steer(x.dt,x.previousPointer));
            Frame.Part((play:this,previousPointer),static x => x.play.Hover(x.previousPointer));
            Frame.Part((play:this,acceptInput,before,wasPaused,focused,resumed,arriving),static x =>
                x.play.Command(x.acceptInput,x.before,x.wasPaused,x.focused,x.resumed,x.arriving));
            VehicleInput();
        }

        void Steer(float dt,Vector2 previousPointer)
        {
            var keyboard=Keyboard.current;
            var mouse=Mouse.current;
            if (Live && !now.Interrupt)
            {
                // Field steering already caps stalls at 50 ms. A second cap
                // at 33 ms slowed down the controls whenever frames ran long.
                float navigationTime=hud.SupplyOpen ? Mathf.Min(dt,1f/30) : dt;
                // Hits still describe the previous draw. Let the camera classify a
                // covered scroll as panel input without moving the field underneath.
                bool covered=now.OpensMap || now.OpensDrawer && hud.OverDrawer(Pointer);
                if (covered && Rig.Grabbing) Rig.CancelNavigation();
                bool blockPointer=hud.ExpandedMap ?
                    draggingMap || !now.CurrentLayout || !hud.OverChart(Pointer) ||
                    hud.SupplyOpen && now.Hit.action is not (Action.Map or Action.SupplySite or Action.SupplyUnit) :
                    now.OverPanel && !hud.OverTopPlate(Pointer);
                bool turnWheel=Rig.SpinLocked && now.Keys && keyboard.shiftKey.isPressed && !OverHud && !covered &&
                    !Dragging && !Rig.Grabbing && !BuildPending && mouse!=null && mouse.scroll.ReadValue().y!=0;
                bool wasDistrict=hud.DistrictOpen;
                Rig.HandOn=Sighting;
                var navigation=Rig.Update(navigationTime,covered || blockPointer || turnWheel,
                    AtControls || draggingMap || turningView || Dragging || Aiming || !InAir && (ModifierOrder || Rig.LowView && Armed),
                    hud.ExpandedMap || InAir || Scoping,AtControls);
                now.Drive=navigation.Pan;
                if (turnWheel && Rig.PanelWheel!=0)
                {
                    held=BuildYaw+15*Mathf.Clamp(Rig.PanelWheel,-1,1);
                    keys.Snap(true);
                }
                if (hud.Dispatches && hud.OverDrawer(Pointer) && Rig.PanelWheel!=0)
                    hud.ScrollReports(Rig.PanelWheel);
                if (InAir) SteerAir(navigation,navigationTime,now.OverPanel);
                else if (Scoping) SteerLens(navigation,navigationTime);
                if (hud.SupplyOpen && !draggingMap) hud.SteerSupply(navigation,navigationTime);
                bool press=mouse!=null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame);
                if (wasDistrict && !draggingMap && !covered && now.CurrentLayout)
                {
                    bool heldPan=panningMap && mouse!=null && mouse.middleButton.isPressed && !blockPointer;
                    panningMap=heldPan || navigation.Grab && mouse.middleButton.wasPressedThisFrame;
                    hud.NavigateDistrict(navigation,navigationTime,heldPan ? Pointer-previousPointer : Vector2.zero,press);
                }
                else panningMap=false;
                if (wasDistrict!=hud.DistrictOpen)
                {
                    now.CurrentLayout=now.FieldLabel=false;
                    now.Hit=(Action.Block,0);
                    OverHud=true;
                }
                if (Rig.Steered && draggingMap) ReleasePointer();
                steering = Rig.Steered || draggingMap;
                if (Rig.Steered) following = false;
                panned|=navigation.Pan!=Vector2.zero || navigation.Grab;
            }
            else if (now.Reviewing && !now.Interrupt) Rig.Update(dt,now.OverPanel,draggedMoment);
            // The lens glides to where the battle was decided. No hand moves it.
            else if (Holding) Rig.Update(dt,true,true);
            else
            {
                if (Live && now.Interrupt) Rig.ReadWheel(mouse,dt,overPanel:true);
                if (Root==Panel.Field && !InAir && !hud.SupplyOpen) Rig.RefitField();
            }
        }

        void Hover(Vector2 previousPointer)
        {
            var previousTarget=(HoveredStructure,HoveredWork,Hovered,HoveredMember);
            // Never leave the last frame's target standing for an order.
            (hoveredSite,HoveredOrderTarget,HoveredMember,Hovered,Conversion,HoveredWork,HoveredStructure)=(null,false,-1,null,null,null,null);
            // Riding along, an order looks under the pointer as from above. A hover or a left drag stays a look around.
            bool low=Rig.LowView, ordering=low && Ordering(Mouse.current);
            if (low && !ordering)
            {
                hud.Pointing(false,true,FilmTime.Now);
                // A label can describe a direct hit. Never turn a glance into a ground order.
                if (Rig.Arrived && !Rig.InEyes && Following && !now.WasModal && now.CurrentLayout &&
                    !now.OverPanel && !Rig.Grabbing && Mode==Tool.Select)
                {
                    now.Pick=View.Pick(this,Pointer,assist:false);
                    KeepGlance();
                }
                OverHud=true;
                PreviewUpgrade=false;
                return;
            }
            var ground=now.CurrentLayout ? Rig.Intersect(Pointer) : Rig.Focus;
            now.Panning=Rig.Grabbing || Pointer==previousPointer && ground!=WorldMouse;
            WorldMouse=ground;
            bool selecting = !now.WasModal && !InAir && Mode == Tool.Select;
            bool inspectBuilding=!now.WasModal && !InAir && Mode is Tool.Select or Tool.ForceTarget;
            if (inspectBuilding && !OverHud) Frame.Part(this,static play => play.now.Pick=play.View.Pick(play,play.Pointer));
            hoveredSite=now.Pick.site;
            HoveredOrderTarget=now.Pick.enemy.HasValue || now.Pick.site!=null && now.Pick.house==null;
            // Whoever shows through a house can be pointed at there. Inside it the house answers for him.
            var body=now.Pick.group ?? (now.Pick.behind is { } hidden && hidden.Garrison!=now.Pick.cutaway?.Id ? hidden : null);
            HoveredMember=selecting && !Rig.Wide && body?.Stats.Human==true ? now.Pick.member : -1;
            Hovered = !selecting ? null :
                now.FieldLabel && now.Hit.action == Action.Unit || now.Hit.action == Action.Group ? Game.OwnGroups[now.Hit.value] : body;
            Conversion=Mode==Tool.Build && Plan.CanRefit && !OverHud && !now.WasModal ? StructureUnder(Dragging?DragStart:Pointer) : null;
            if (Conversion!=null && (Plan.UpgradeOf!=null ? !Conversion.Nest || FreePlacement : !Conversion.CanAdapt))
                Conversion=null;
            PreviewUpgrade=House is { Nest:true } && now.Hit.action==Action.Adapt && now.Hit.value==(int)Works.Bunker;
            HoveredWork = selecting && !OverHud && now.Pick.group==null && now.Pick.enemy==null && hoveredSite==null ?
                Game.WorkAt(WorldMouse) : null;
            HoveredStructure = !inspectBuilding ? null :
                now.Hit.action is Action.Structure or Action.HousePlan ? Game.Structures[now.Hit.value] :
                OverHud ? null : now.Pick.house ?? HoveredWork?.Building;
            if (Arrival?.Stats.Human==true && !now.WasModal && !OverHud)
                HoveredStructure=StructureUnder(Pointer);
            // A roof or label may project outside the job's ground footprint.
            if (selecting && HoveredStructure != null && HoveredWork?.Building != HoveredStructure)
                HoveredWork=HouseWork(HoveredStructure);
            if (ordering)
            {
                // A ray that climbs past everything meets no ground to go to.
                var point=Rig.PointerPoint(Pointer,out var ray);
                if (!OverHud && ray.direction.y>=0 && now.Pick is { group:null, behind:null, enemy:null, house:null, site:null } &&
                    point.y-Game.Map.GroundHeight(Game.Map.Size.Clamp(point.Ground()))>1)
                {
                    if (!Aiming) Notify("That's the sky. Click the ground.");
                    (OverHud,now.Hit)=(true,(Action.Block,0));
                }
                KeepGlance();
            }

            // A camera move or a unit walking under a parked pointer isn't a request for help.
            bool moved=Pointer!=previousPointer;
            bool clear=!selecting || now.OverPanel || now.Panning || Dragging || Aiming ||
                !moved && previousTarget!=(HoveredStructure,HoveredWork,Hovered,HoveredMember);
            hud.Pointing(moved,clear,FilmTime.Now);
        }

        // A tool that takes the left press itself.
        bool Armed => PickingPoint || NextFlight!=FlightStep.None || Mode is Tool.ForceTarget or Tool.OuterStreets or Tool.Stage or Tool.AirStation or Tool.Point;

        // A right press, a drag under way or a click with a tool in the hand. At the wheel these drive and shoot.
        bool Ordering(Mouse mouse) => !AtControls && mouse!=null && (Aiming || mouse.rightButton.wasPressedThisFrame || ModifierOrder ||
            mouse.leftButton.wasPressedThisFrame && Armed);

        // The glance's label is drawn after the enemies are listed anew, so it holds the man and not his place in the list.
        void KeepGlance()
        {
            if (now.Pick.enemy is int i) now.Pick.enemy=View.EnemyPoses[i].Key;
        }

        void Command(bool acceptInput,Panel before,bool wasPaused,bool focused,bool resumed,bool arriving)
        {
            var keyboard=Keyboard.current;
            var mouse=Mouse.current;
            var display=(InAir,Minimal);
            var controls=(hud.PanelLayout,hud.Tab,hud.UnitDetails,Prefs.Page,GuidePage,Mode,corners.Count,House,First);
            int drawnSelection=selectionRevision;
            var inspection=(SelectedPerson,Following);
            if (now.Keys) Frame.Part(this,static play => play.KeyboardOrders(Keyboard.current,ref play.now.Pause));
            else if (Live && keyboard!=null && !InAir && !Watching && CommandHeld) NumberKeys(keyboard,bind:true);
            Frame.Part(this,static play => play.Settle());
            Frame.Part(this,static play => play.ValidateOrderTool());
            if (flightHint && Prefs.Hints.Enabled && CanVisit && Flying && First.Seats>0)
            {
                flightHint=false;
                SavedOptions.Write("FlightHint",1);
                SavedOptions.Save();
                Notify("Right-click soldiers to fetch them, or the ground to set them down.");
            }
            TrenchAttack=null;
            if (!InAir && !Modal && First!=null && Game.Map.Cuts.Count!=0 && !OverHud &&
                (aimTrench && !CallsOff || Mode==Tool.Select && !Dragging && !Aiming &&
                 HoveredStructure==null && HoveredWork==null && BoardTarget(now.Hit)==null && AidTarget(now.Hit)==null))
                Frame.Part(this,static play => play.PreviewOccupation(play.aimTrench ? play.AimPoint : play.WorldMouse));
            else if (TrenchNeeded!=0)
            {
                TrenchNeeded=0;
                TrenchPlaces.Clear();
                trenchSelection.Clear();
            }
            // The clock and the menu button stay where they are when Escape or a key changes the panels.
            bool fixedPress=!InAir && !Modal && now.Hit.action is (Action.Pause or Action.Speed or Action.Menu) &&
                mouse!=null && mouse.leftButton.wasPressedThisFrame && !mouse.rightButton.wasPressedThisFrame;
            bool sameControls=!now.Interrupt && hud.LayoutCurrent && (!now.OverPanel || drawnSelection==selectionRevision) &&
                (!now.UnitCard || inspection==(SelectedPerson,Following)) &&
                controls==(hud.PanelLayout,hud.Tab,hud.UnitDetails,Prefs.Page,GuidePage,Mode,corners.Count,House,First);
            if ((!Rig.LowView && !Following || now.OverPanel || Ordering(mouse)) &&
                acceptInput && now.CurrentLayout && mouse!=null && Menu==before && Modal==now.WasModal &&
                display==(InAir,Minimal) && (sameControls || fixedPress))
            {
                // AimMove would consume this press just to cancel the aim.
                if (Aiming && fixedPress) ReleasePointer();
                MouseOrders(mouse,now.Hit,now.FieldLabel,ref now.Pause);
            }
            else (draggedMixer,draggedMoment)=(null,false);
            // Let Back cancel before claiming a helper that became ready this frame.
            Installer.Tick(Updates,Menu==Panel.Main || Menu==Panel.Updates);
            if (focused && Menu==Panel.Main && Installer.Error!=null) Act(Action.Updates);
            // Space and a click on the same displayed button mean one toggle.
            if (now.Pause && wasPaused==Paused) Act(Action.Pause);
            // Recorded before the loading screen returns early, so a long frame
            // while the field is being prepared is caught too.
            if (Recording) Recorder.Record(Rig, focused, Live, Following, Modal, resumed, arriving);
            // Another land chosen for the next battle comes in behind the open menu.
            if (AtTitle && loading==null && (Lan.Stage==LanStage.Idle || Lan.Lobby) && Game.Map.Layout.Id!=SelectedDistrict)
                loading=BuildBattle(SavedOptions.WithOpeningHistory(SelectedDistrict,Setup),null).GetEnumerator();
        }

        // What the chosen tool would do where the pointer is.
        void Preview()
        {
            PreviewRoute=null;
            PreviewMetres=LiveMetres=0;
            AccessLength=0;
            if (Arrival!=null) Invalid=OverHud || HoveredStructure?.Holdable==true ? null :
                Game.MoveError(Arrival.Stats,Game.MoveGoal(WorldMouse));
            else if (Mode==Tool.Rally) Invalid=Game.RallyError(WorldMouse);
            else if (Mode==Tool.AirStation) Invalid=OverHud ? null : Game.AirStationError(Game.Own,WorldMouse);
            else if (Mode!=Tool.Build) Invalid=null;
            else if (Conversion!=null) Invalid=Game.RefitError(Conversion,Construction);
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
            if (Dragging && locked && !placementLocked) keys.Snap(false);
            placementLocked=locked;
        }

        // Runs the battle up to this frame.
        (float elapsed,bool stopped,long started) Clock(float dt,bool focused,bool resumed,bool arriving,int guestSteps,double guestMs)
        {
            // Focus, menus and guest acknowledgements never stop the LAN clock.
            // Bound a host catch-up frame to eight ticks at 4x, like a guest.
            if (OnCourse) return Filming ? FilmClock(focused ? dt : 0) : ReplayClock(focused ? dt : 0);
            bool stopped=Paused || (Lan.Active ? Game.Winner!=0 : !focused || Modal);
            bool receiving=Lan.Active && Lan.Guest && Game.Winner==0;
            float clockDt=Lan.Active && !arriving && (!focused || resumed) ? Mathf.Min(Time.deltaTime,.1f) : dt;
            float elapsed=stopped ? 0 : clockDt*MatchSpeed;
            Reached(Stretch.Orders);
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
            while (!stopped && !receiving && remainder >= Skirmish.Step && Game.Winner == 0)
            {
                // Off the clock first, or a step that fails would be played again in every frame, even while paused.
                remainder -= Skirmish.Step;
                ++StepsThisFrame;
                Frame.Part(Game,static game => game.Tick());
            }
            if (StepsThisFrame>0) Game.LookAhead();
            flights.Step(Game);
            standing.Step(Game,MatchSpeed);
            Lan.Publish();
            SimulationMs = guestMs+Elapsed(ref started);
            Reached(Stretch.Battle);
            Timings.Add(Timings.Part.Simulation,SimulationMs);
            return (elapsed,stopped,started);
        }

        // What the last steps mean for whoever is at the screen, up to the end of the match.
        void Outcome(int beforeNetwork,float dt)
        {
            if (OnCourse) return;
            if (!WarBattle && beforeNetwork==0 && Game.Ticks>0 && !Training.Active && !Lan.Guest) SavedOptions.RememberOpening(Game);
            if (Message!=null && messageValid?.Invoke()==false) Message=null;
            WeatherNotice(beforeNetwork);
            if (InAir) SyncAir();
            else if (!Modal && Game.Own.Air.OnStation(Game.Ticks) && beforeNetwork<Game.Own.Air.Arrival)
                Notify(Game.Own.Aircraft.Name+" on station · "+Prefs.Keys.Label(Action.AirView)+" to view",true);
            Frame.Part((play:this,dt),static x => x.play.Training.Update(x.dt));
            Frame.Part(this,static x => x.WatchRelief());
            if (Root==Panel.Field && (Game.Winner!=0 || Game.Own.Beaten && !Watching))
            {
                // The page comes first. Nothing else about the end may keep it from the player.
                if (Game.Winner==0)
                {
                    Watching=true;
                    SetRoot(Panel.Field);
                    Push(Panel.Eliminated);
                }
                else Conclude();
                // Retirements travel by radio. Drop tools and old selections immediately,
                // including on a guest that caught up while a local menu was open.
                LeaveAir();
                BeginNavigation();
                Cancel();
                Selection.Clear();
                ClearControlGroups();
                movePreview.Clear();
                Message=null;
                Minimal=false;
                hud.PinLayer(MapLayer.Field);
                hud.RadioRange=false;
                if (Game.Winner==0) return;
                bool won=Game.Relative(Game.Winner)==1;
                Training.End();
                Diagnostics.EndMatch(won?"won":"lost");
                closingAir=4.5f;
                keys.Offer(won ? KeySound.Won : KeySound.Lost);
            }
        }

        // Who is chosen, and which enemies he and his squad know of.
        void Attend()
        {
            RefreshSelection();
            if (Hovered?.Riding!=null) Hovered=null;
            if (House!=null && (!House.Holdable || Modal || Minimal || Mode!=Tool.Select))
                House=null;
            // A replacement takes the slot, but the old member's local view lasts until the new roll call.
            if (!InspectionCurrent) SelectedPerson=-1;
            // The picture lasts while its crew alone is chosen, the field is up and the drone is on patrol.
            if (Scoping && (Selection.Count!=1 || First!=lensTeam || SelectedPerson>=0 || Site!=null || hud.ExpandedMap))
                CloseDroneView();
            else if (Scoping && !DroneFlies(lensTeam))
            {
                Notify("The drone is off its patrol");
                CloseDroneView();
            }
            // A lost rider stops the camera without dismissing the player's current panel. One who climbs aboard is ridden with.
            if (following && (SelectedPerson<0 || First.Reports[SelectedPerson] is var rode && (rode.Condition==Condition.Dead || rode.Recovered)))
            {
                following=false;
                Rig.CancelNavigation();
            }
            Picture.Clear();
            if (!View.RevealEnemies) Game.OwnDesk.CopyContacts(Picture,Game.Ticks,First,SelectedPerson);
        }

        // Where the camera stands, and which roofs are off.
        void Look()
        {
            if (Site!=null || InAir || hud.ExpandedMap)
            {
                if (Rig.LowView) Rig.EndCampShot();
            }
            else if (Scoping) DroneShot();
            else
            {
                Rig.EndSurveyShot();
                var rider=Following && First.Id<View.VisibleGroups ? First : null;
                float fraction=remainder/Skirmish.Step;
                var motion=rider==null ? default : Game.FriendlyMotion(rider,SelectedPerson,fraction);
                // The body can fall before the next roll call reaches the desk.
                if (rider!=null && rider.Stats.Human && (motion.Dead || motion.Recovered))
                {
                    following=false;
                    Rig.CancelNavigation();
                    rider=null;
                }
                int slot=SelectedPerson;
                int? passenger=null;
                // Aboard, the view goes with what carries him, and is his own again when he is out.
                if (rider!=null && motion.Aboard && Carrying(motion.CarrierKey) is { } carrier)
                {
                    (rider,slot,passenger)=(carrier,0,selectedPersonKey);
                    motion=Game.FriendlyMotion(carrier,0,fraction);
                }
                Rig.Follow(this,rider,slot,motion,fraction,Time.deltaTime,passenger);
            }
            Rig.Watch(FilmTime.Step, Live && !InAir && !Scoping && !hud.DistrictOpen, now.OverPanel);
            Rig.Settle(Time.deltaTime);
            // Keep a cutaway open over the person it revealed. Don't lift new
            // roofs as the street passes under a stationary cursor during a pan.
            var roof=HoveredStructure ?? now.Pick.cutaway;
            bool lift=roof!=null && (!now.Panning && HoveredStructure!=null || OpenRoofs.Contains(roof.Id));
            OpenRoofs.Clear();
            if (Rig.Steered || draggingMap || turningView) (visitRoof,radioCaller)=(-1,default);
            // Taking one report's time to make up each, the view rolls on instead of hopping to every report.
            // Under the map or in the air the lens is elsewhere, and the way gone meanwhile is made up afterwards.
            if (radioCaller.unit is { } caller && !InAir && !hud.ExpandedMap)
            {
                var from=radioCaller.at;
                radioCaller.at=Vector2.SmoothDamp(from,caller.Position,ref radioCaller.speed,radioCaller.pace,
                    float.PositiveInfinity,FilmTime.Step);
                if (radioCaller.at!=from) Rig.Carry(radioCaller.at-from);
            }
            if (visitRoof>=0) OpenRoofs.Add(visitRoof);
            if (House!=null) OpenRoofs.Add(House.Id);
            if (lift) OpenRoofs.Add(roof.Id);
            foreach (var g in Selection)
            {
                if (g.Garrison >= 0) OpenRoofs.Add(g.Garrison);
                if (g.Target >= 0 && g.ActiveOrder) OpenRoofs.Add(g.Target);
                if (Game.Indoors(g) is { } room) OpenRoofs.Add(room.Id);
            }
            if (InAir || Scoping || Rig.LowView) OpenRoofs.Clear();
            if (InAir) AirShot();
            idle=0;
            Frame.Part(this,static play => play.idle=play.Encamp());
            if (Filming && OnCourse) FilmLens();
            video.Focus(Rig.Reach);
        }

        Group Carrying(int key)
        {
            for (int i=0;i<View.VisibleGroups;i++)
                if (Game.OwnGroups[i] is { ReportedAt:>=0,Safe:false,HasReports:true } group && group.Reports[0].Key==key) return group;
            return null;
        }

        float idle;
        void Draw(float elapsed,bool stopped,long started)
        {
            long stage=Timings.Lap(Timings.Part.SelectionCamera,started);
            // The last tick can open the results panel. Prime the field ear
            // before any of the view's contact offers, including the late pass.
            // Keep the final command audible on the report. The camp camera can be
            // stationary, so count the same time as the radio, independently of MenuTime.
            if (Root!=Panel.Report) closingAir=0;
            bool closing=closingAir>0 && Menu==Panel.Report && !Away;
            if (closing) closingAir-=Time.deltaTime;
            stopped=(stopped || Modal && !OnCourse) && !closing;
            AudioListener.pause=stopped;
            Frame.Part((play:this,stopped),static x => x.play.ambience.Update(x.play.Game,x.play.Rig,x.play.Phase,x.stopped,
                x.play.Muted || FieldAudio.MasterVolume<=0,x.play.Fast,x.play.View.Effects));
            stage=Timings.Lap(Timings.Part.Ambience,stage);
            if (!InAir && hud.SupplyOpen && !Modal) Frame.Part(this,static play => play.hud.PrepareSupplyShot(play.remainder/Skirmish.Step));
            Rig.Covered=hud.DistrictOpen && !Minimal && !Modal && !InAir && !Away;
            Frame.Part((play:this,dt:elapsed+idle),static x => x.play.View.Display(x.play.Rig.Lens,x.dt,x.play.Weather,
                x.play.PictureFraction,x.play.Picture,x.play.OpenRoofs,owner:x.play));
            stage=Timings.Lap(Timings.Part.PreGround,stage);
            Frame.Part((play:this,stopped),static x => x.play.Voices.Update(x.stopped));
            stage=Timings.Lap(Timings.Part.Speech,stage);
            Frame.Part(this,static play => play.View.Ghost(play.Mode == Tool.Build && play.Conversion==null && !play.OverHud && !play.Modal ? play.Plan : null,
                play.BuildPoint,play.PreviewRoute,play.BuildYaw,play.Invalid == null));
            if (Aiming)
            {
                if (DrawingAttack || aimTrench || AimingDrop || HeldHouse!=null || townPlans.Count>0 || OverHud || (Selection.Count>1 ? movePreview.Count==0 : AimHeading==default)) View.ClearArrivals();
                else Frame.Part(this,static play => play.View.ShowArrivals(play));
            }
            Timings.Lap(Timings.Part.Preview,stage);
            earlyFieldMs=Elapsed(ref started);
            Reached(Stretch.Field);
            Frame.Part(marks,static marks => marks.Render());
            MarksMs=Elapsed(ref started);
            Reached(Stretch.Marks);
            Timings.Add(Timings.Part.Marks,MarksMs);
            hud.RequestDraw();
        }

        double earlyFieldMs;
        long poseEnd, contactsStart;
        // Resolve both visual and audible departures from the final pose.
        internal void RenderDepartures()
        {
            poseEnd=Timings.Now;
            Rig.PoseEyes(Time.deltaTime);
            float fraction=PictureFraction;
            View.RenderEffects(Rig.Lens,Weather,fraction,OpenRoofs);
            long shakeStart=Timings.Now;
            if (!InAir && !Scoping && Prefs.Shake.Enabled) Rig.Shake(View.Jolt);
            long audioStart=Timings.Lap(Timings.Part.Shake,shakeStart);
            Sounds.Chosen=First?.Id ?? -1;
            Frame.Part((play:this,fraction),static x => x.play.Sounds.Listen(x.play.Rig,x.play.MatchSpeed,x.fraction,x.play.View.Burning));
            contactsStart=Timings.Lap(Timings.Part.FieldAudio,audioStart);
        }

        // Charge the complete late pass once, excluding the gap after Update.
        internal void FinishFrame(long lateStart)
        {
            // FinishPoses supplies its start only after drawing contacts and flushing Foley.
            Timings.Lap(Timings.Part.ContactsFoley,contactsStart);
            Timings.Add(Timings.Part.FinishPoses,(poseEnd-lateStart)*Timings.ToMs);
            FieldMs=earlyFieldMs+Elapsed(ref lateStart);
            Reached(Stretch.Field);
            Timings.Add(Timings.Part.Display,FieldMs);
            Timings.Add(Timings.Part.View,FieldMs+MarksMs);
            if (Menu!=Panel.Loading) return;
            hud.Keep(Rig.Lens,AtTitle);
            if (AtTitle) SavedOptions.Write("TitleCamp",titleVisits);
            // The page covers the screen, so the lens need not draw the same thing again.
            Rest();
        }

        // Aim for 12 fps while away. Unity retires temporary render jobs
        // on a drawn frame and their allocations may live for four updates.
        static int BackgroundInterval()
        {
            double limit = QualitySettings.vSyncCount > 0 ?
                Screen.currentResolution.refreshRateRatio.value/QualitySettings.vSyncCount : Application.targetFrameRate;
            // No limit, or a display that reports no rate, counts as a fast one.
            double rate = limit > 0 ? limit : 120;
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

        void Notify(string text) => Notify(text,false);

        void Notify(string text,bool priority)
        {
            messageValid=null;
            DeliveryNotice=null;
            Message=text;
            PriorityMessage=priority;
            toastUntil=FilmTime.Now+Prefs.ReadingSeconds(text);
        }

        int Balance(MissingResource resource) => resource==MissingResource.Supplies ? (int)Game.Supplies : Game.Personnel;

        // A shortfall quotes the balance at the instant of the rejected purchase.
        void TrackShortfall(OrderCheck quote)
        {
            if (!quote.Shortage) return;
            int balance=Balance(quote.Missing);
            messageValid=()=>Balance(quote.Missing)==balance;
        }

        void Result(Receipt receipt,string success,bool priority=false)
        {
            if (receipt.Pending) WhenTaken(receipt.Reply,success,priority);
            else Result(receipt.Check,success,priority);
        }

        // A joined player reads the line once the host has taken the order, unless the rules worded their own answer.
        void WhenTaken(OrderBatch request,string success,bool priority)
        {
            if (success!=null) request.Resolved+=answer=>
            {
                if (answer.Ok && answer.Confirmation==null) Notify(success+answer.Detail,priority);
            };
        }

        void Result(OrderCheck check,string success,bool priority=false)
        {
            Result(check.Error,success,priority);
            TrackShortfall(check);
        }

        void Result(string error, string success, bool priority=false)
        {
            Diagnostics.Result(error);
            Notify(error ?? success,priority);
            OrderSound(error == null);
        }

        // The host's approval doesn't mean the squad has the order yet, so only a refusal sounds.
        void Answered(string message,bool all,OrderCheck check=default)
        {
            Notify(message,!all);
            TrackShortfall(check);
            if (!all) OrderSound(false);
        }

        void Answered(Receipt answer) =>
            Answered(answer.Error ?? (answer.Confirmation ?? "Order confirmed")+answer.Detail,answer.Ok,answer.Check);

        void AimArrival(int ticket)
        {
            var job=Game.Own.Queue.Find(item=>item.Ticket==ticket);
            if (job==null) { Notify(BattleOrder.Stale); return; }
            if (!job.CanDirect) { Notify(Production.Assigned); return; }
            BeginSelection(false);
            BeginTool(Tool.Rally);
            Arrival=job;
        }

        void PlaceArrival(Vector2 point,Structure house=null)
        {
            if (TargetPending) return;
            var kind=house!=null ? Request.Garrison : Arrival.Mounted && ShiftHeld ? Request.DropOff : Request.Move;
            var order=new BattleOrder(kind){Ticket=Arrival.Ticket,Point=house==null ? point : default,House=house};
            Given(Order(order),house?.Center ?? point,Arrival.Name+" · "+(house?.Name ?? Game.Location(point)));
        }

        internal void PlaceRally(Vector2 point)
        {
            if (Mode!=Tool.Rally || TargetPending) return;
            if (Arrival!=null)
            {
                PlaceArrival(point,HoveredStructure is { Holdable:true } ? HoveredStructure : null);
                return;
            }
            var order=Order(new(Request.Rally){Point=point});
            point=order.Ok && !order.Pending ? Game.Rally : Game.Map.Size.Clamp(point);
            Given(order,point,"New units will move to "+Game.Location(point));
        }

        // An order for a place: the place is marked at the click, and once the order stands the tool is put away.
        void Given(Receipt order,Vector2 at,string success,bool priority=false)
        {
            if (order.Pending) { AwaitTarget(order.Reply,at); WhenTaken(order.Reply,success,priority); return; }
            if (order.Ok) Placed(at);
            Result(order.Check,success,priority);
        }

        void Placed(Vector2 at)
        {
            if (Mode!=Tool.Select) Cancel();
            Mark(at);
        }

        // A joined player's click is marked like any other. Only the tool waits for the host, in case it refuses.
        void AwaitTarget(OrderBatch request,Vector2 point)
        {
            Mark(point);
            TargetRequest=request;
            request.Resolved+=_ =>
            {
                if (TargetRequest!=request) return;
                TargetRequest=null;
                if (request.Accepted>0 && Mode!=Tool.Select) Cancel();
            };
        }

        // When every order is accepted the guest reads what the host would, if the caller has it.
        void AwaitBatch(OrderBatch orders,int selected,string error,string label,string done=null,bool urgent=false)
        {
            orders.Resolved=answer=>
            {
                string reason=error ?? answer.Error;
                string message=selected==1 ? reason ?? answer.Confirmation ?? (label=="move" ? "Move confirmed" : "Order confirmed") :
                    $"{orders.Accepted} of {selected} {label}s confirmed";
                if (selected>1 && reason!=null) message+="  ·  "+reason;
                bool all=orders.Accepted==selected && reason==null;
                Answered(all && done!=null ? done : message,all,answer.Check);
                if (all && urgent) PriorityMessage=true;
            };
        }

        // One order to each chosen unit it suits. A host answers for all of them together.
        (int given,string refused,OrderBatch reply) Each(System.Func<Group,BattleOrder?> wanted,string label,int selected=0)
        {
            int given=0;
            string refused=null;
            OrderBatch reply=null;
            foreach (var unit in Selection)
            {
                if (wanted(unit) is not BattleOrder order) continue;
                var receipt=Order(order,ref reply);
                if (receipt.Ok) ++given;
                else refused??=receipt.Error;
            }
            if (reply!=null) AwaitBatch(reply,selected>0 ? selected : reply.Remaining,refused,label);
            return (given,refused,reply);
        }

        Receipt Order(BattleOrder order,ref OrderBatch batch)
        {
            var receipt=Order(order,batch);
            batch??=receipt.Reply;
            return receipt;
        }

        internal Receipt Order(BattleOrder order,OrderBatch batch=null)
        {
            bool staffing=order.Kind is Request.Watch or Request.Medic or Request.HireRunner ||
                hud.InspectedJob!=null && order.Kind is (Request.Help or Request.CancelWork);
            if (staffing && hud.StationPending) return new Receipt { Error=FieldHud.WaitingForHost };
            trenchSelection.Clear();
            var result=Lan.Active ? Lan.Submit(order,batch) : SoloOrder(order);
            Diagnostics.Order(order.Kind,result.Error);
            if (order.Kind==Request.ControlGun) return result;
            // Those who did get it answer, even when others of the selection were refused.
            if (result.Ok || result.Pending) Voices?.Ordered();
            if (order.Kind is Request.Recruit or Request.Fleet && !result.Pending) Purchased(result);
            if (result.Pending)
            {
                if (batch==null)
                {
                    result.Reply.Resolved=Answered;
                    if (order.Kind is Request.Recruit or Request.Fleet) result.Reply.Resolved+=Purchased;
                    Notify(FieldHud.WaitingForHost);
                    OrderSound(true);
                }
                if (staffing || hud.OrdersOpen && order.Kind==Request.Base || hud.Station!=null && order.Kind is (Request.Base or Request.Recruit or Request.Fleet or
                    Request.TakeDown or Request.Refund or Request.PostTeam or Request.Priority or Request.Deliver))
                    hud.StationRequest=result.Reply;
            }
            return result;
        }

        void Purchased(Receipt result)
        {
            if (!result.Ok) return;
            // A delayed host reply can arrive with the queue already on screen.
            if (hud.Keys) Message=null;
            keys.Offer(Game.Own.Queue[^1].Waiting ? KeySound.Queued : KeySound.Bought);
        }

        static bool BoardingCandidate(Group g) => g.Stats.Human && g.Commandable && g.Riding==null;

        // The own unit a right click goes to, by its sign or on the field.
        Group FriendUnder((Action action,int value) hit)
        {
            if (Mode!=Tool.Select || Dragging || draggingMap || Aiming || OverHouse || hud.SupplyOpen || Rig.Grabbing ||
                ShiftHeld) return null;
            var row=OrderRow.Of(hit.action);
            return row.ForUnit ? row.Sign(this,hit.value) as Group : hit.action==Action.Ground ? Hovered : null;
        }

        // The wounded man a right click sends somebody to. A squad's sign, or one seen from high up, stands for whoever of it is down.
        internal (Group squad,int member)? AidTarget((Action action,int value) hit)
        {
            if (FriendUnder(hit) is not { Stats:{ Human:true } } squad ||
                !Selection.Exists(g=>Game.CanOrder(g) && (g.Role==Role.Ambulance || g.Stats.Human && !g.Stats.Unarmed))) return null;
            int member=hit.action==Action.Ground ? HoveredMember : -1;
            bool wounded=false;
            for (int i=0;i<squad.Reports.Length;i++)
                wounded|=squad.Reports[i] is { OnField:true } p &&
                    (p.Condition==Condition.Unable ? member<0 || member==i : p.Condition==Condition.Injured && member==i);
            return wounded ? (squad,member) : null;
        }

        internal Group BoardTarget((Action action,int value) hit,bool hint=false)
        {
            var vehicle=FriendUnder(hit);
            return vehicle!=null && !vehicle.Stats.Human && (hint || vehicle.Seats>0) &&
                Selection.Exists(g=>BoardingCandidate(g)) ? vehicle : null;
        }

        internal (int sent,int total,string error,bool pending) BoardSquads(Group vehicle,bool issue)
        {
            // Reserve in selection order even when guest orders haven't reached the host.
            OrderBatch boarding=null;
            int free=vehicle.Seats-Game.SeatsUsed(vehicle)-Game.SeatsReserved(vehicle);
            int sent=0,total=0;
            string failure=null;
            foreach (var squad in Selection)
            {
                if (!BoardingCandidate(squad)) continue;
                ++total;
                string error=Game.BoardError(squad,vehicle,free);
                if (error==null && issue)
                {
                    var receipt=Order(new(Request.Board,squad){Target=vehicle},ref boarding);
                    error=receipt.Error;
                }
                if (error!=null) { failure??=error; continue; }
                free-=squad.Present;
                ++sent;
            }
            if (boarding!=null) AwaitBatch(boarding,total,failure,"squad");
            return (sent,total,failure,boarding!=null);
        }

        void Unload()
        {
            int sent=0;
            string failure=null;
            OrderBatch unloads=null;
            Group carrier=null;
            foreach (var vehicle in Selection)
            {
                if (vehicle.Seats<=0 || Game.SeatsUsed(vehicle)==0) continue;
                var result=Order(new(Request.Unload,vehicle),ref unloads);
                if (!result.Ok) { failure??=result.Error; continue; }
                carrier=vehicle;
                ++sent;
            }
            if (unloads!=null) { AwaitBatch(unloads,unloads.Remaining,failure,"order"); return; }
            if (sent==0) { Result(failure ?? "Select a vehicle with soldiers aboard",null,priority:true); return; }
            string status=sent>1 ? $"{sent} vehicles ordered to unload" :
                Game.SeatsUsed(carrier)==0 ? $"{carrier.Call} · Passengers unloaded" :
                carrier.EnRoute ? $"{carrier.Call} · Stopping to unload" : $"{carrier.Call} · Unloading passengers";
            Result(null,failure==null ? status : $"{status} · {failure}",priority:true);
        }

        void OrderSupply(Site site,Group group,Group selected=null)
        {
            bool manage=selected==null && (!hud.DisplayedDispatch || Game.Serving(site,group)!=null);
            if (!manage)
            {
                var receipt=Order(new(Request.Deliver,selected){Site=site,Target=group});
                if (receipt.Pending) return;
                var route=receipt.Line;
                string error=receipt.Error;
                if (error==null)
                {
                    Result(null,$"{route.Truck.Call} · {route.Status} · {route.Source.Name} to {site?.Name??group.Call}");
                    DeliveryNotice=route;
                    return;
                }
                Result(error,null);
                if (selected!=null) return;
            }
            Act(Action.MapLayer,(int)MapLayer.Supply);
            hud.SuggestDelivery(site,group);
        }

        // The key of an order. Its row says when the key counts and what it means just then.
        bool Obey(Keyboard k,OrderRow row)
        {
            if (!Prefs.Keys.Press(k,row) || row.KeyWhen?.Invoke(this)==false) return false;
            var (action,id)=row.KeyGives?.Invoke(this) ?? (row.Action,row.Id);
            Act(action,id);
            return true;
        }
        bool Obey(Keyboard k,Action action) => Obey(k,OrderRow.Of(action));

        void KeyboardOrders(Keyboard k,ref bool pauseRequested)
        {
            var keys=Prefs.Keys;
            if (Modal)
            {
                if (Menu==Panel.Options && hud.ReadBinding(k)) return;
                if (Renaming) { EditName(k); return; }
                bool enter=k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame;
                if (k.escapeKey.wasPressedThisFrame || (Menu == Panel.Guide && keys.Press(k,Action.Guide))) Back();
                else if (Menu is Panel.Guide or Panel.Options)
                {
                    int horizontal=(k.rightArrowKey.wasPressedThisFrame?1:0)-(k.leftArrowKey.wasPressedThisFrame?1:0);
                    int vertical=(k.downArrowKey.wasPressedThisFrame?1:0)-(k.upArrowKey.wasPressedThisFrame?1:0);
                    bool tab=k.tabKey.wasPressedThisFrame;
                    int step=tab?(ShiftHeld?-1:1):horizontal;
                    if (keys.Press(k,Action.Guide)) Act(Action.Guide);
                    else if (Menu==Panel.Options)
                    {
                        if (tab || horizontal!=0 && !hud.EditingKeys && !hud.SettingSelected)
                            Act(Action.SettingsPage,(Prefs.Page+step+Prefs.Pages.Length)%Prefs.Pages.Length);
                        else if (vertical!=0 || horizontal!=0 || enter) hud.NavigateSettings(vertical,horizontal,enter);
                    }
                    else if (step!=0) Act(Action.GuidePage,1-GuidePage);
                    else if (vertical!=0 || enter) hud.MenuStep(vertical);
                }
                // Over the field the arrows belong to the lens.
                else if (OnCourse || Seeking)
                {
                    if (OnCourse && !Filming) ClockKeys(k,ref pauseRequested);
                    if (enter || k.tabKey.wasPressedThisFrame) hud.MenuStep(enter ? 0 : ShiftHeld ? -1 : 1);
                }
                else if (Reviewing)
                {
                    if (keys.Press(k,Action.Pause)) Act(Action.Pause);
                    else if (enter || k.tabKey.wasPressedThisFrame) hud.MenuStep(enter ? 0 : ShiftHeld ? -1 : 1);
                }
                else if (Menu is Panel.Lan or Panel.Setup or Panel.Report or Panel.War or Panel.Army or Panel.Leave or Panel.Confirm or Panel.GiveUp)
                {
                    // Any key ends the lens's way down to the camp.
                    if (Menu==Panel.Report && k.anyKey.wasPressedThisFrame) Act(Action.Block);
                    bool browse=Menu==Panel.Lan && Lan.Stage==LanStage.Browse;
                    int vertical=(k.downArrowKey.wasPressedThisFrame?1:0)-(k.upArrowKey.wasPressedThisFrame?1:0);
                    int step=k.tabKey.wasPressedThisFrame?(k.shiftKey.isPressed?-1:1):
                        k.rightArrowKey.wasPressedThisFrame?1:k.leftArrowKey.wasPressedThisFrame?-1:0;
                    if (browse && Lan.Edit(k)) hud.FocusLanAddress();
                    else if (browse && k.f5Key.wasPressedThisFrame) Act(Action.LanScan);
                    else if (browse && vertical!=0) hud.NavigateMenu(vertical);
                    else if (vertical!=0 || step!=0 || enter) hud.MenuStep(vertical!=0?vertical:step);
                }
                else if (Menu==Panel.WhatsNew)
                {
                    // The topics stand in two columns.
                    int step=(k.rightArrowKey.wasPressedThisFrame?1:0)-(k.leftArrowKey.wasPressedThisFrame?1:0)+
                        2*((k.downArrowKey.wasPressedThisFrame?1:0)-(k.upArrowKey.wasPressedThisFrame?1:0));
                    if (enter) Back();
                    else if (k.tabKey.wasPressedThisFrame) Act(Action.Updates);
                    else if (step!=0) hud.MoveNews(step);
                }
                else if (Menu==Panel.Updates)
                {
                    if (k.tabKey.wasPressedThisFrame || keys.Press(k,Action.WhatsNew)) Act(Action.WhatsNew);
                    else if (enter && Updates.State!=DesktopUpdate.Phase.Downloading &&
                        hud.HasPanelControl(Action.GetUpdate,(int)Updates.State))
                        Act(Action.GetUpdate,(int)Updates.State);
                }
                else if (Menu is Panel.Main or Panel.Pause)
                {
                    bool back=k.upArrowKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame && k.shiftKey.isPressed;
                    if (keys.Press(k,Action.Guide)) Act(Action.Guide);
                    else if (back) hud.NavigateMenu(-1);
                    else if (k.downArrowKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) hud.NavigateMenu(1);
                    else if (enter) hud.NavigateMenu(0);
                }
                else if (enter && Menu==Panel.Eliminated) Back();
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
                Act(Action.AirView);
                return;
            }
            if (k.escapeKey.wasPressedThisFrame)
            {
                if (AtControls) { now.Wheel=Action.Back; return; }
                if (Following) { BeginNavigation(); return; }
                if (DrawingAttack) { Cancel(); return; }
                if (Aiming || draggingMap && hud.SupplyOpen) { ReleasePointer(); return; }
                if (hud.LayersOpen) { Act(Action.MapOptions); return; }
                if (hud.ScoreOpen) { hud.ScoreOpen=false; return; }
                if (House!=null) { House=null; return; }
                // Back out of the active interaction before clearing its selection.
                if (turningView) { ReleasePointer(); return; }
                if (Mode!=Tool.Select || NextFlight!=FlightStep.None || Dragging || draggingMap) { Cancel(); return; }
                if (Scoping) { CloseDroneView(); return; }
                if (hud.DistrictRadio) { Act(Action.Traffic); return; }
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
                (Construction!=Works.Trench ? keys.Press(k,Action.FitNearby) :
                    Shape==TrenchShape.Drawn && (keys.Press(k,Action.FitNearby) || keys.Press(k,Action.SnapFree))))
            {
                PinCorner(Construction==Works.Trench ? WorldMouse : Drawn()[^1]);
                return;
            }
            if (Obey(k,Action.TakeWheel)) return;
            if (Obey(k,Action.Guide) || Obey(k,Action.ToggleHud)) return;
            if (Watching)
            {
                foreach (var row in OrderRow.FieldKeys) Obey(k,row);
                ClockKeys(k,ref pauseRequested);
                return;
            }
            if (Arrival!=null && !TargetPending)
            {
                bool unload=Arrival.Mounted && keys.Press(k,Action.CyclePosture);
                bool clear=keys.Press(k,Action.ClearFire);
                if (unload || clear || keys.Press(k,Action.HoldFire))
                {
                    var kind=unload ? Request.Unload : clear || Arrival.HoldFire ? Request.FireAtWill : Request.HoldFire;
                    var result=Order(new(kind){Ticket=Arrival.Ticket});
                    Result(result,unload ? "Unload on arrival" : kind==Request.HoldFire ? "Holding fire" : "Fire at will");
                    if (result.Ok) Cancel();
                    return;
                }
            }
            if (Rig.SpinLocked && keys.Press(k,Action.RotateBuild))
            {
                held=BuildYaw+90;
                this.keys.Snap(true);
            }
            Obey(k,Action.Recruit);
            NumberKeys(k,bind:false);
            ClockKeys(k,ref pauseRequested);
            if (Obey(k,Action.NextAlert) || Obey(k,Action.ReturnView) || Obey(k,Action.NextWaiting)) return;
            // Alt+Tab and focus loss cancel a pending select-all gesture.
            if (k.altKey.isPressed || k.shiftKey.isPressed) plainTab=false;
            else if (keys.Press(k,Action.All)) plainTab=true;
            if (k[keys.Physical(Action.All)].wasReleasedThisFrame)
            {
                if (plainTab) Act(Action.All);
                plainTab=false;
            }
            // An order for the selection takes the frame, also when it can't be given now. While a building is
            // placed the posture key holds it off the grid and must not stop a turn in the same frame.
            // R and C turn it, so Retreat and Hold fire keep quiet too.
            foreach (var row in OrderRow.Keys)
                // The mouse aims already.
                if (row.ForSelection && !(AtControls && row.Action==Action.ForceTarget) && !(Mode==Tool.Build && row.Action is Action.CyclePosture or Action.HoldFire) &&
                    !(Rig.SpinLocked && row.Action==Action.Withdraw) &&
                    (!hud.SupplyOpen || row.Action==Action.Halt) && keys.Press(k,row))
                {
                    if (!Obey(k,row)) Notify(row.Action==Action.FieldOrders ? "No other orders for this selection" :
                        row.Name+" · Unavailable for this selection");
                    return;
                }
            if (Obey(k,Action.FindReport)) return;
            foreach (var row in OrderRow.FieldKeys) Obey(k,row);
            if (Mode == Tool.Build && !Plan.Line)
            {
                var right=k[keys.Physical(Action.TurnRight)];
                var left=k[keys.Physical(Action.TurnLeft)];
                int turn=(right.isPressed?1:0)-(left.isPressed?1:0);
                if (turn!=0)
                {
                    held=BuildYaw+turn*75*Mathf.Min(FilmTime.Step,.05f);
                    if (right.wasPressedThisFrame || left.wasPressedThisFrame) this.keys.Snap(true);
                }
            }
            if ((k.deleteKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame) && HoveredWork != null)
                Order(new(Request.CancelWork){Ticket=HoveredWork.Ticket});
            if (Following && First.Stats.Human && InspectionCurrent)
            {
                int step=k.leftArrowKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame ? -1 :
                    k.rightArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame ? 1 : 0;
                var people=First.Reports;
                for (int i=1;step!=0 && i<people.Length;i++)
                {
                    int slot=(SelectedPerson+step*i+people.Length)%people.Length;
                    // Whoever rides can be switched to as well: the view is already with what carries them.
                    if (people[slot].Condition==Condition.Dead || people[slot].Recovered) continue;
                    Act(Action.Inspect,slot);
                    return;
                }
            }
            if (Mode!=Tool.Build && keys.Press(k,Action.Inspect) && First != null && InspectionCurrent)
            {
                if (Following) { BeginNavigation(); return; }
                if (First.Riding is { } carrier && First.FollowSlot()<0) Choose(carrier,false);
                if (First==null) return;
                bool inspected=SelectedPerson>=0 && First.Reports[SelectedPerson].CanFollow;
                Act(Action.Inspect,inspected ? SelectedPerson : First.FollowSlot());
            }
        }

        (Action,int) PostureKey()
        {
            if (FloorAtPointer!=null) return (Action.HouseLevel,-1);
            var action=hud.PositionKey(out int id);
            return (action,id);
        }

        void ClockKeys(Keyboard k,ref bool pauseRequested)
        {
            var keys=Prefs.Keys;
            if (keys.Press(k,Action.Pause)) pauseRequested=true;
            if (keys.Press(k,Action.Speed)) Act(Action.Speed);
            else
            {
                int delta=(keys.Press(k,Action.Speed,1)?1:0)-(keys.Press(k,Action.Speed,-1)?1:0);
                if (delta!=0) Act(Action.Speed,SpeedChoice(Mathf.Clamp(SpeedStep+delta,0,MaxSpeed)));
            }
        }

        // Only helicopters are selected.
        internal bool Flying => Selection.Count>0 && SelectedPerson<0 && Selection.TrueForAll(static g=>g.Stats.Helicopter && g.Riding==null && g.Commandable);

        internal FlightStep NextFlight { get; private set; }
        // Another button pressed while Next asks still adds its stop to the route.
        bool queueing;
        bool FlyLater => ShiftHeld || NextFlight==FlightStep.Next || queueing;

        // Pressed a second time, those aboard get out right where they are.
        void BeginFlight(FlightStep step)
        {
            bool again=NextFlight==step, then=queueing || NextFlight==FlightStep.Next;
            Cancel();
            if (!again) (NextFlight,queueing)=(step,then && step!=FlightStep.Next);
            else if (step==FlightStep.SetDown) Unload();
        }

        void ReturnHome()
        {
            // The first order may put the tool away, and the others queue as it did.
            bool later=FlyLater;
            foreach (var craft in Selection.ToArray())
            {
                var back=Game.ChooseFlight(craft,craft.Position,act:FlightAct.Return,later:later);
                if (back.Refusal!=null) Result(back.Refusal,null,priority:true);
                else Given(Order(BattleOrder.Fly(back)),back.At,Told(back),priority:true);
            }
            Cancel();
        }

        // Which of the helicopters answers a click: for a squad the first that can take it, else the first that would set somebody down.
        Group Answering(Group squad)
        {
            // Asked every frame, so without a closure.
            Group seated=null;
            foreach (var g in Selection)
                if (squad==null ? Game.WillCarry(g,FlyLater) : Game.BoardError(squad,g)==null) return g;
                else if (squad!=null && g.Seats>0) seated??=g;
            return seated??First;
        }

        FlightChoice flight;
        (int second,int selection,FlightAct? act,Group craft,Group squad,Structure house,int? enemy,Vector2 at,Vector2? walk,bool later) flightAsked;

        // What a click here means for the helicopter that is selected, or for the one the selected soldiers are sent to.
        // False when it means nothing for a helicopter. The click carries out this same answer.
        internal bool TryFlight(out FlightChoice choice)
        {
            choice=null;
            if (Game.Winner!=0 || Modal || Rig.Grabbing || InAir || Watching) return false;
            var hit=now.Hit;
            Group craft=null, squad=null;
            Structure house=null;
            Vector2 at;
            Vector2? walk=null;
            Sighting? enemy=null;
            FlightAct? act=Mode==Tool.Land ? FlightAct.Land : NextFlight==FlightStep.Circle ? FlightAct.Circle : null;
            bool chart=hud.OverChart(Pointer);
            if (Mode==Tool.Land && Flying)
            {
                if (OverHud && !chart) return false;
                (craft,at)=(First,MissionPoint);
            }
            else if (Mode!=Tool.Select) return false;
            else if (Aiming)
            {
                if (dropCarrier==null || !Flying) return false;
                (craft,at)=(dropCarrier,AimPoint);
                if (AimingDrop) (walk,house)=(WorldMouse,HoveredStructure);
            }
            else if (BoardTarget(hit) is { Stats: { Helicopter:true } } called)
            {
                craft=called;
                squad=Selection.Find(static g=>BoardingCandidate(g));
                at=squad.Position;
            }
            else
            {
                if (!Flying || Dragging || draggingMap || OverHouse || hud.SupplyOpen) return false;
                object sign=OrderRow.Of(hit.action).Sign?.Invoke(this,hit.value);
                var there=sign as Group ?? (OverHud ? null : Hovered);
                if (act==null && Selection.Find(static g=>g.Stats.Gunship) is { } gunship &&
                    hud.EnemyUnderPointer(out _,throughSign:hit.action==Action.Unit) is { } seen && Picture.TryGetValue(seen.Key,out var report))
                    (craft,enemy)=(gunship,report);
                // While Set down asks where, a squad under the pointer only marks the place.
                else if (act==null && NextFlight!=FlightStep.SetDown && there!=null && BoardingCandidate(there) && Selection.Exists(static g=>g.Seats>0)) squad=there;
                craft??=Answering(squad);
                var site=sign as Site ?? (OverHud ? null : hoveredSite ?? HoveredStructure?.Service);
                if (enemy is { } foe) at=foe.Position;
                else if (there!=null) at=UnitPoint(there);
                else if (sign is Town town) at=town.Center;
                else if (site!=null) at=site.Position;
                else if (chart) at=hud.MapTarget(Pointer);
                else if (OverHud) return false;
                else (at,house)=(WorldMouse,HoveredStructure);
            }
            if (NextFlight==FlightStep.PickUp && squad==null)
            {
                choice=new FlightChoice { Craft=craft,At=at,Walk=at,Refusal="Click a squad" };
                return true;
            }
            var asked=(Game.Ticks/Production.TicksPerSecond,selectionRevision,act,craft,squad,house,enemy?.Key,at,walk,FlyLater);
            if (flight==null || asked!=flightAsked)
            {
                flightAsked=asked;
                flight=Game.ChooseFlight(craft,at,squad,house,walk,act,FlyLater,enemy);
                foreach (var other in Selection)
                    if (squad!=null && craft!=First && other!=squad && BoardingCandidate(other)) Game.WalkToo(flight,other);
            }
            choice=flight;
            return true;
        }

        static string Told(FlightChoice given) =>
            given.Craft.Call+" · "+(given.Later ? "Then "+char.ToLowerInvariant(given.Text[0])+given.Text[1..] : given.Text);

        // Every helicopter that is selected gets the same order. A squad needs only one of them.
        void Fly(FlightChoice choice)
        {
            string refusal=choice.Refusal;
            OrderBatch flights=null;
            FlightChoice given=null;
            int refusedHere=0;
            foreach (var craft in Selection)
            {
                if (choice.Act==FlightAct.Attack && !craft.Stats.Gunship) continue;
                var own=craft==choice.Craft ? choice : Game.ChooseFlight(craft,flightAsked.at,choice.Squad,flightAsked.house,flightAsked.walk,
                    choice.Act is FlightAct.Land or FlightAct.Return or FlightAct.Circle ? choice.Act : null,choice.Later,choice.Enemy);
                string error=own.Refusal;
                if (error==null)
                {
                    var receipt=Order(BattleOrder.Fly(own),ref flights);
                    error=receipt.Error;
                }
                if (error!=null) { refusal??=error; ++refusedHere; continue; }
                // The words and the lesson are those of the helicopter the click was about.
                if (given==null || craft==choice.Craft) given=own;
                if (choice.Squad!=null) break;
            }
            if ((Mode==Tool.Land || NextFlight!=FlightStep.None) && given!=null) Cancel();
            if (given==null) { Result(refusal,null,priority:true); return; }
            if (given.Act is FlightAct.SetDown or FlightAct.Ropes) UsedDrop();
            string text=Told(given);
            if (flights!=null)
            {
                // A squad needs one helicopter, so one that couldn't take it says nothing about the order.
                bool one=given.Squad!=null;
                Mark(given.At);
                AwaitBatch(flights,flights.Remaining+(one ? 0 : refusedHere),one ? null : refusal,"helicopter",text);
                return;
            }
            Placed(given.At);
            Result((string)null,text,priority:true);
        }

        // One of the stops still to come is left out.
        void DropStop(int index)
        {
            var stops=Game.Stops(First);
            if (index>=stops.Count) return;
            var stop=stops[index];
            Given(Order(BattleOrder.DropStop(First,index,stop)),stop.At,First.Call+" · Stop taken out",priority:true);
        }

        // The button asks for the place. While it asks, it says "Land now" and brings them down where they are.
        void LandHere()
        {
            if (Mode!=Tool.Land)
            {
                bool then=queueing || NextFlight==FlightStep.Next;
                BeginTool(Tool.Land);
                queueing=Mode==Tool.Land && then;
                return;
            }
            foreach (var craft in Selection.ToArray())
            {
                var here=Game.ChooseFlight(craft,Game.HaltPoint(craft),act:FlightAct.Land);
                var receipt=here.Refusal==null ? Order(BattleOrder.Fly(here)) : default;
                if (here.Refusal!=null) Result(here.Refusal,null,priority:true);
                else Given(receipt,here.At,craft.Call+" · "+here.Text,priority:true);
            }
            Cancel();
        }

        internal Group RiderCarrier() => Game.DropCarrier(Selection);

        void DropRiders()
        {
            if (TargetPending) return;
            var riders=new List<Group>();
            if (Game.DropCarrier(Selection,riders)!=dropCarrier) { Result(BattleOrder.Stale,null); return; }
            var house=HoveredStructure;
            if (!Game.Map.Size.Inside(AimPoint) || house==null && !Game.Map.Size.Inside(WorldMouse))
            { Result("Choose two points on the map",null); return; }
            var receipt=Order(new BattleOrder(Request.DropOff,dropCarrier,flag:aimRun) {
                Teams=riders,Point=AimPoint,House=house,Heading=house==null ? WorldMouse : default
            });
            Given(receipt,AimPoint,"Drop off, then "+(house==null ? "move to "+Game.Location(WorldMouse) : "enter "+house.Name));
            if (receipt.Pending) receipt.Reply.Resolved+=answer=>{ if (answer.Ok) UsedDrop(); };
            else if (receipt.Ok) UsedDrop();
        }

        void UsedDrop() => Learned("DropOffUses",ref dropUses);

        static void Learned(string lesson,ref int uses)
        {
            if (uses>=Lessons) return;
            SavedOptions.Write(lesson,++uses);
            SavedOptions.Save();
        }

        void AimAttack(Mouse mouse)
        {
            if (Rig.Grabbing || mouse.rightButton.wasPressedThisFrame || Modal || Game.Winner!=0 || !CanDragAttack)
            { Cancel(); return; }
            bool release=mouse.leftButton.wasReleasedThisFrame;
            if (!mouse.leftButton.isPressed && !release) { ReleasePointer(); return; }
            float threshold=Mathf.Max(7,Prefs.Drag.Value);
            if (now.OverPanel || (Pointer-aimPress).sqrMagnitude<=threshold*threshold)
            {
                townPlans.Clear();
                nextTownSample=0;
                AimHeading=default;
                if (!release) return;
                ReleasePointer();
                if (!now.OverPanel) FireAt(AimPoint);
                return;
            }

            var town=now.Hit.action is Action.Town or Action.TownLabel ? Game.Towns[now.Hit.value] : null;
            var house=town==null ? HoveredStructure ?? StructureUnder(Pointer) : null;
            if (house==null && town==null && Game.Rules.Towns)
                foreach (var place in Game.Towns)
                    if (place.Contains(WorldMouse)) { town=place; break; }
            AimHeading=(WorldMouse-AimPoint).normalized;
            if (release || house!=aimHouse || town!=aimTown || FilmTime.Now>=nextTownSample)
            {
                aimTown=town;
                aimHouse=house;
                townPlans.Clear();
                if (house!=null)
                {
                    var plan=new AssaultPlan();
                    TownReserve=Game.PlanStorm(Selection,house,AimHeading,plan);
                    if (TownReserve!=null) townPlans.Add(plan);
                }
                else if (town!=null) TownReserve=Game.PlanTown(Selection,town,AimHeading,townPlans);
                nextTownSample=FilmTime.Now+.1f;
            }
            if (!release) return;
            if (townPlans.Count==0) Result("Drag to an enemy house or trench that somebody has seen",null,priority:true);
            else if (house!=null)
                Given(Order(BattleOrder.Attack(Selection,house,AimHeading)),townPlans[0].Entry,"Attack "+house.Name);
            else AttackTown();
            ReleasePointer();
        }

        void AttackTown() =>
            Given(Order(new(Request.Assault){Teams=Selection,Point=aimTown.Center,Heading=AimHeading}),
                aimTown.Center,"Attack "+aimTown.Name);

        // A Ctrl or Command click aims with the left button, as a right click does with the right one.
        bool aimLeft;
        UnityEngine.InputSystem.Controls.ButtonControl AimButton(Mouse mouse) =>
            DrawingAttack || aimLeft ? mouse.leftButton : mouse.rightButton;

        void BeginMove(Mouse mouse,bool shift,Town town=null)
        {
            Aiming=true;
            aimLeft=!mouse.rightButton.wasPressedThisFrame;
            movePreview.Clear();
            MoveSentAt=float.NegativeInfinity;
            aimTrench=town==null && TrenchNeeded>0;
            dropCarrier=aimTrench || town!=null ? null : !Flying ? RiderCarrier() : Selection.Find(g=>Game.WillCarry(g,shift));
            townSign=town!=null;
            aimTown=town;
            aimGround=WorldMouse;
            AimPoint=town?.Center ?? aimGround;
            if (!aimTrench && dropCarrier==null && town==null && Game.Rules.Towns && HasInfantry)
                aimTown=TownAt(AimPoint);
            aimPress=Pointer;
            aimSince=FilmTime.Double;
            aimRun=shift;
            AimMove(mouse);
        }

        void BeginHold(Mouse mouse,Structure house)
        {
            Aiming=true;
            aimLeft=!mouse.rightButton.wasPressedThisFrame;
            movePreview.Clear();
            MoveSentAt=float.NegativeInfinity;
            aimTrench=townSign=aimRun=false;
            (dropCarrier,aimTown,HeldHouse)=(null,null,house);
            aimGround=AimPoint=house.Center;
            aimPress=Pointer;
            aimSince=FilmTime.Double;
            AimMove(mouse);
        }

        void AimMove(Mouse mouse)
        {
            var button=AimButton(mouse);
            if (Rig.Grabbing || (aimLeft ? mouse.rightButton : mouse.leftButton).wasPressedThisFrame || Mode!=Tool.Select ||
                First==null || Game.Winner!=0 || Modal) { ReleasePointer(); return; }
            float threshold=Mathf.Max(7,Prefs.Drag.Value);
            bool drawn=(Pointer-aimPress).sqrMagnitude>threshold*threshold;
            CallsOff=drawn && (Selection.Contains(Hovered) || hud.SelectedSign(Pointer)!=null) ||
                OverHud && !((aimTown!=null || HeldHouse!=null) && now.FieldLabel) && (dropCarrier==null || HoveredStructure==null);
            if (CallsOff)
            {
                AimHeading=default;
                townPlans.Clear();
                movePreview.Clear();
                if (!button.isPressed) ReleasePointer();
                return;
            }
            AimHeading=drawn ? (WorldMouse-aimGround).normalized : default;
            if (aimTown!=null)
            {
                if (AimHeading==default)
                {
                    townPlans.Clear();
                    nextTownSample=0;
                }
                else if (button.wasReleasedThisFrame || FilmTime.Now>=nextTownSample)
                {
                    TownReserve=Game.PlanTown(Selection,aimTown,AimHeading,townPlans);
                    nextTownSample=FilmTime.Now+.1f;
                }
            }
            if (button.isPressed)
            {
                if (dropCarrier!=null || aimTrench || HeldHouse!=null || townPlans.Count>0 || !townSign && Selection.Count<=1 && (Training.Active || !HasInfantry))
                    movePreview.Clear();
                else if (!SameMove(AimPoint) || ChangedAim)
                    PreviewMove(AimPoint,AimHeading,townSign ? aimTown : null,run:aimRun,roads:1);
                else if (ridesOpen) ridesOpen=!Game.PlanRides(movePreview,1,Lending);
                return;
            }
            if (button.wasReleasedThisFrame)
            {
                if (dropCarrier!=null && TryFlight(out var flight)) Fly(flight);
                else if (AimingDrop) DropRiders();
                else if (HeldHouse!=null) Occupy(HeldHouse,toward:AimHeading);
                else if (aimTrench) TakeTrench(aimRun,AimHeading);
                else if (townPlans.Count>0) AttackTown();
                else if (townSign) Issue(aimTown.Center,aimRun,AimHeading,town:aimTown);
                else Issue(AimPoint,aimRun,AimHeading);
            }
            ReleasePointer();
        }

        // A tilted lens can see a roof in front of the ground under the pointer.
        internal int AirGroundKey()
        {
            var lens=Rig.Lens;
            if (!lens.pixelRect.Contains(Pointer)) return -1;
            var end=Rig.PointerPoint(Pointer,out var ray);
            if (StructureUnder(Game.Map,ray,end,out float depth)!=null) end=ray.GetPoint(depth);
            return Game.Map.Size.StrikePointKey(end.Ground());
        }

        // Only the displayed Strike control or Enter fires.
        void PickAirGround()
        {
            if (!InAir || AirPending || Game.Own.Air.Strike==AirStrike.Inbound) return;
            ClearAirContact();
            if (Game.Own.Air.Strike!=AirStrike.Ready) return;
            int key=AirGroundKey();
            if (!Game.Map.Size.TryStrikePoint(key,out var aim)) { Notify("Choose a point on the battlefield",true); return; }
            if (Game.StrikeError(Game.Own,key,out _) is string error) { Notify(error,true); return; }
            Debug.Assert(Game.Map.Size.StrikePointKey(aim)==key);
            AirSelection=key;
            Message=null;
            SelectSound();
        }

        // What a right click means where the pointer is.
        internal enum PointedOrder { Move, Supply, Help, Attack, Fly, Board, Aid, Trench, Enter }

        // The click carries it out and the sign at the pointer only asks, so the two can't differ.
        PointedOrder OrderAt(Mouse mouse,(Action action,int value) hit,bool fieldLabel,bool shift,bool run,bool issue,
            out VisibleEnemy? enemy,out Group vehicle)
        {
            (enemy,vehicle)=(null,null);
            var pressed=OrderRow.Of(hit.action);
            object sign=pressed.Sign?.Invoke(this,hit.value);
            if (!shift && Selection.Count==1 && Game.CanHaul(First))
            {
                var group=sign as Group ?? Hovered;
                var site=pressed.Has(OrderTrait.TakesLoad) ? Game.Sites[hit.value] : HoveredStructure?.Service ?? hoveredSite;
                if (Game.CanSupplyGroup(group)) { if (issue) OrderSupply(null,group,First); return PointedOrder.Supply; }
                if (Game.CanSupplyTo(site) && site!=Game.Sites[0]) { if (issue) OrderSupply(site,null,First); return PointedOrder.Supply; }
            }
            var work=sign as Assignment ?? (OverHud ? null : HoveredWork);
            if (work!=null)
            {
                var help=Game.HelpError(work,Selection);
                if (help==null) { if (issue) SendWorkers(work); return PointedOrder.Help; }
                if (help==Skirmish.AlreadyAssigned) { if (issue) Notify(hud.WorkLabel(work)); return PointedOrder.Help; }
            }
            if (Flying && TryFlight(out var strike) && strike.Act==FlightAct.Attack) { if (issue) Fly(strike); return PointedOrder.Fly; }
            // A friendly plate takes selection clicks, but must not shield a visible enemy.
            if (!shift && TrenchAttack==null && (CanAim() || CanPickTarget) &&
                hud.EnemyUnderPointer(out _,throughSign:fieldLabel && hit.action==Action.Unit) is VisibleEnemy target)
            {
                if (target.Stats==Profile.Crewman && HasInfantry)
                {
                    if (issue) Issue(target.Motion.Position);
                    return PointedOrder.Move;
                }
                if (issue) ForceTarget(target,advance:true);
                enemy=target;
                return PointedOrder.Attack;
            }
            // Drawn out from the place to get out, they are told where to go from there.
            if (Flying && TryFlight(out var flight) && (flight.Act!=FlightAct.Move || flight.Later))
            {
                if (!issue) return PointedOrder.Fly;
                if (!OverHud && HoveredStructure==null &&
                    flight.Act is FlightAct.SetDown or FlightAct.Ropes) BeginMove(mouse,run);
                else Fly(flight);
                return PointedOrder.Fly;
            }
            if (BoardTarget(hit) is Group carrier)
            {
                vehicle=carrier;
                if (!issue) return PointedOrder.Board;
                bool stopping=Game.PickupStop(carrier);
                var (sent,total,error,pending)=BoardSquads(carrier,issue:true);
                if (sent>0) Mark(carrier.Position);
                if (pending) return PointedOrder.Board;
                string status=sent!=total ? $"{sent} of {total} squads boarding {carrier.Call} · {error}" :
                    stopping ? $"{carrier.Call} · Stopping for pickup" : $"Boarding {carrier.Call}";
                Result(sent==0 ? error : null,status,priority:true);
                return PointedOrder.Board;
            }
            if (AidTarget(hit) is var (squad,member))
            {
                if (issue) Given(Order(new(Request.Fetch,value:member){Teams=Selection,Target=squad}),
                    member<0 ? UnitPoint(squad) : squad.Reports[member].Position,Receipt.ForTheWounded);
                return PointedOrder.Aid;
            }
            if (TrenchAttack!=null) { if (issue) Attack(TrenchAttack); return PointedOrder.Attack; }
            if (hit.action == Action.Map) { if (issue) Issue(hud.MapTarget(Pointer),run); }
            else if (sign is Town town)
            {
                if (!issue) return PointedOrder.Move;
                if (fieldLabel && Game.Rules.Towns && HasInfantry)
                    BeginMove(mouse,run,town);
                else Issue(town.Center,run,town:town);
            }
            else if (sign is Group unitThere) { if (issue) Issue(UnitPoint(unitThere),run); }
            else if ((sign as Site ?? hoveredSite ?? HoveredStructure?.Service) is Site site)
            {
                if (site.Host is { } host && (pressed.Has(OrderTrait.Holdable) ||
                    sign==null && (site.Plan.Ring || site.Plan.Medical)))
                {
                    if (issue) Occupy(host);
                    return PointedOrder.Enter;
                }
                if (issue) Issue(site.Position,run,site:site);
            }
            else if (HoveredStructure!=null)
            {
                // A house to hold is taken on the release, so that a drag can say which way to watch. An attack goes at once.
                if (issue)
                    if (mouse!=null && HasInfantry && PreviewAssault(HoveredStructure)==null) BeginHold(mouse,HoveredStructure);
                    else Occupy(HoveredStructure);
                return PointedOrder.Enter;
            }
            else if (!OverHud && First!=null && (Hovered==null || TrenchNeeded>0))
            {
                var there=TrenchNeeded>0 ? PointedOrder.Trench : PointedOrder.Move;
                if (issue) BeginMove(mouse,run);
                return there;
            }
            else if (TrenchNeeded>0)
            {
                if (issue) TakeTrench(run);
                return PointedOrder.Trench;
            }
            else if (!OverHud && issue) Issue(WorldMouse,run);
            return PointedOrder.Move;
        }

        // The order a right click would give now, where that says more than "go there". Refused: it wouldn't do any good.
        internal bool TryPointedOrder(out PointedOrder order,out bool refused)
        {
            (order,refused)=(PointedOrder.Move,false);
            var (hit,label)=(now.Hit,now.FieldLabel);
            var row=OrderRow.Of(hit.action);
            // Only where the click would get as far as that rule.
            // Helicopters have their own words and marks.
            if (First==null || Flying || Game.Winner!=0 || Watching || Modal || InAir || Scoping || Rig.LowView || Rig.Grabbing || Mode!=Tool.Select ||
                NextFlight!=FlightStep.None || Aiming || Dragging || draggingMap || turningView || hud.ExpandedMap || hud.SupplyOpen ||
                OverHouse || hud.HitUnitCard || row.Refund!=null || row.Has(OrderTrait.LeftOnly) ||
                hit.action is Action.CancelProduction or Action.SendArrival) return false;
            order=OrderAt(null,hit,label,ShiftHeld,ShiftHeld,false,out var enemy,out var vehicle);
            refused=order==PointedOrder.Board ? BoardSquads(vehicle,issue:false).sent==0 : enemy is { } foe && !CanHurt(foe);
            return order switch
            {
                PointedOrder.Fly or PointedOrder.Trench => false, // Each has its own words and marks.
                PointedOrder.Move => (!OverHud || label) && (hit.action!=Action.Ground || HoveredOrderTarget || Hovered!=null ||
                    HoveredStructure!=null || HoveredWork!=null || hoveredSite!=null),
                _ => true
            };
        }

        bool CanHurt(VisibleEnemy enemy)
        {
            foreach (var g in Selection)
            {
                if (Shells(g,enemy.Motion.Position)) return true;
                hud.FireStatus(g,enemy.Key,enemy.Vehicle,enemy.Motion.Position,out bool harmless,enemy.Motion.FlightHeight);
                if (!harmless) return true;
            }
            return false;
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
            if (DrawingAttack) { AimAttack(mouse); return; }
            if (Aiming) { AimMove(mouse); return; }
            if (Modal)
            {
                if (mouse.rightButton.wasPressedThisFrame) { (draggedMixer,draggedMoment)=(null,false); Back(); }
                else if (mouse.leftButton.wasPressedThisFrame)
                {
                    hud.PointerMenu();
                    var row=Menu==Panel.Options && hit.action==Action.SetPreference ? Prefs.Rows[hit.value/10] : null;
                    draggedMixer=mouse.leftButton.isPressed && Prefs.MixerSlider(row) ? row : null;
                    if (Seeking && hit.action is not (Action.Moment or Action.Back)) LeaveCourse();
                    draggedMoment=hit.action==Action.Moment;
                    Act(hit.action,draggedMoment ? hud.TickAt(Pointer) : hit.value);
                }
                else if (draggedMoment)
                {
                    draggedMoment=mouse.leftButton.isPressed;
                    if (draggedMoment || OnCourse || Seeking) SeekCourse(hud.TickAt(Pointer));
                }
                else if (draggedMixer!=null)
                {
                    if ((mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame) &&
                        hit.action==Action.SetPreference && Prefs.Rows[hit.value/10]==draggedMixer && draggedMixer.Selected!=hit.value%10)
                        Act(hit.action,hit.value);
                    if (!mouse.leftButton.isPressed) draggedMixer=null;
                }
                return;
            }
            if (InAir) { AirClick(mouse,hit,ref pauseRequested); return; }
            if (Rig.Grabbing) return;
            // A click on the drone's picture neither picks nor orders. A tool in hand, as Patrol, works on it.
            if (Scoping && Mode==Tool.Select && (!OverHud || fieldLabel)) return;
            if (hud.SupplyOpen && hud.UpdateTruckDrag(hit.action,hit.value,mouse.leftButton.isPressed,
                mouse.leftButton.wasReleasedThisFrame,mouse.rightButton.wasPressedThisFrame)) return;
            var k = Keyboard.current;
            bool click = mouse.leftButton.wasPressedThisFrame;
            bool order = mouse.rightButton.wasPressedThisFrame || ModifierOrder;
            if ((click || order) && hit.action!=Action.MapOptions) hud.LayersOpen=false;
            if (Watching && (order || click && hit.action is Action.Ground or Action.Unit)) return;
            if (House!=null && order)
            {
                // Only a field destination can both dismiss inspection and receive the order.
                bool panel=OverHouse || OverHud && !fieldLabel && !hud.OverChart(Pointer);
                House=null;
                if (panel) return;
            }
            // A sidebar destination replaces the popup on the first click.
            var pressed=OrderRow.Of(hit.action);
            // So does any other button of the interface, and it does its own work too.
            if (House!=null && click && !pressed.Has(OrderTrait.KeepsHouse) && (pressed.Has(OrderTrait.ClosesHouse) ||
                OverHud && !fieldLabel && !OverHouse && !hud.OverChart(Pointer)))
                House=null;
            if (House!=null && click && !pressed.Has(OrderTrait.KeepsHouse))
            {
                if (OverHouse && hit.action==Action.Block) return;
                if (OverHouse && pressed.Has(OrderTrait.InHouse))
                    Act(hit.action,hit.value);
                else House=null;
                return;
            }
            if (click && NextFlight!=FlightStep.None && (!OverHud || fieldLabel || hud.OverChart(Pointer) || hit.action==Action.Group) &&
                TryFlight(out var next))
            {
                // Pick up stays in the hand until a squad is clicked.
                if (NextFlight==FlightStep.PickUp && next.Squad==null) Result(next.Refusal,null,priority:true);
                else if (next.Act!=FlightAct.Move || next.Later) Fly(next);
                else { Issue(next.At); Cancel(); }
                return;
            }
            if (order)
            {
                if (Game.Winner != 0) return;
                if (Mode==Tool.Build && !BuildPending && (Linking || Dragging)) { Act(Action.UndoPoint); return; }
                if (turningView) { ReleasePointer(); return; }
                if (Modal || Mode != Tool.Select || NextFlight!=FlightStep.None || Dragging || draggingMap) { Cancel(); return; }
                if (hit.action is Action.CancelProduction or Action.SendArrival) { AimArrival(hit.value); return; }
                if (pressed.Refund!=null)
                {
                    int ticket=pressed.Refund(this,hit.value);
                    if (ticket!=0) Act(Action.CancelProduction,ticket);
                    return;
                }
                // Supply uses its own destinations. Inspection must never move the hidden field selection.
                if (hud.SupplyOpen || hud.HitUnitCard || pressed.Has(OrderTrait.LeftOnly)) return;
                bool shift = k != null && k.shiftKey.isPressed;
                // A second click on the same spot soon after the first runs, as Shift does. Vehicles alone would back up.
                bool run=shift || HasInfantry && selectionRevision==orderedSelection &&
                    FilmTime.Now-orderedAt<Prefs.DoubleClick.Value*.001f &&
                    (Pointer-orderedPointer).sqrMagnitude<=Prefs.Drag.Value*Prefs.Drag.Value;
                (orderedSelection,orderedAt,orderedPointer)=(selectionRevision,FilmTime.Now,Pointer);
                OrderAt(mouse,hit,fieldLabel,shift,run,true,out _,out _);
                return;
            }
            bool released=mouse.leftButton.wasReleasedThisFrame && !mouse.leftButton.isPressed;
            bool unit=click && fieldLabel && hit.action==Action.Unit;
            if (click)
            {
                // While a place is being chosen every mark on the map is a place. Its own buttons stay buttons.
                bool chart=hud.OverChart(Pointer) && hit.action is not (Action.MapOptions or Action.Chart or Action.FaceNorth);
                if (Arrival!=null && hit.action is Action.Town or Action.TownLabel)
                {
                    var town=Game.Towns[hit.value];
                    PlaceArrival(Game.Rules.Mode==BattleMode.Holdout ? town.Center : town.BlockCenter(town.Keystone(Game.Viewer)));
                    return;
                }
                if (Mode==Tool.Rally && chart) { PlaceRally(MissionPoint); return; }
                if (Mode==Tool.Point && (!OverHud || fieldLabel || chart)) { Lan.PointAt(MissionShortcut(hit,fieldLabel) ?? MissionPoint); Cancel(); return; }
                if (Mode==Tool.OuterStreets && (pressed.Sign?.Invoke(this,hit.value) is Town || !OverHud || chart))
                {
                    var town=pressed.Sign?.Invoke(this,hit.value) as Town ?? TownAt(MissionPoint);
                    if (town==null) { Notify("Click a town"); return; }
                    Issue(town.Center,ShiftHeld,town:town,outer:true);
                    if (Mode!=Tool.Select) Cancel();
                    return;
                }
                if (Mode==Tool.ForceTarget && (!OverHud || chart))
                {
                    if (TargetPending) return;
                    if (OverHud) FireAt(MissionPoint);
                    else if (hud.EnemyUnderPointer(out _) is VisibleEnemy enemy) ForceTarget(enemy);
                    else if (CanDragAttack)
                    {
                        Aiming=true;
                        PriorityMessage=false;
                        aimPress=Pointer;
                        AimPoint=WorldMouse;
                        AimAttack(mouse);
                    }
                    else FireAt(MissionPoint);
                    return;
                }
                if (Mode==Tool.AirStation && !OverHud)
                {
                    if (Game.AirStationError(Game.Own,WorldMouse)!=null) { OrderSound(false); return; }
                    SendAir(Request.CallAir,WorldMouse);
                    return;
                }
                if (Mode==Tool.Stage && CanStage && (!OverHud || fieldLabel || chart))
                {
                    StageClick(MissionShortcut(hit,fieldLabel) ?? MissionPoint);
                    return;
                }
                if (PickingPoint && !Modal && (!OverHud || chart))
                {
                    if (TargetPending) return;
                    if (Mode==Tool.FieldPoint) PlaceFieldOrder(MissionPoint);
                    else if (Mode==Tool.Land)
                    {
                        if (TryFlight(out var flight)) Fly(flight);
                    }
                    else if (Mode==Tool.DroneStrike)
                    {
                        int contact=hud.DiveTarget(out var divePoint);
                        var quote=Game.CheckDive(First,contact,out _,out _);
                        if (quote.Success) Given(Order(new(Request.DroneStrike,First,contact){Ticket=First.DroneLaunch}),divePoint,"Drone is diving");
                        else Result(quote,null);
                    }
                    else if (Mode==Tool.Patrol)
                    {
                        PatrolDrones(MissionPoint);
                    }
                    else FireMission(MissionPoint,MissionSmoke);
                    return;
                }
                // An already completed tap goes straight to the normal SupplyUnit action.
                if (!released && hud.SupplyOpen && hit.action==Action.SupplyUnit && Game.OwnGroups[hit.value].Role==Role.Hauler)
                {
                    hud.StartTruckDrag(Game.OwnGroups[hit.value]);
                    return;
                }
                // A building isn't placed from up here: the picture goes there and the tool stays in the hand.
                if (hit.action==Action.Map || chart && Mode is Tool.Build or Tool.AirStation)
                {
                    if (hud.SupplyOpen || hud.ZoomedDistrict) hud.StartMapDrag(Pointer);
                    else
                    {
                        Jump(keepMap:true);
                        frameMap = Rig.Span > 180;
                        DragStart=Pointer;
                        mapPressTarget=hud.MapTarget(Pointer);
                    }
                    keys.Offer(KeySound.Mark);
                    draggingMap = true;
                }
                else if (hit.action==Action.FaceNorth)
                {
                    DragStart=Pointer;
                    turningView=true;
                    turnedView=false;
                }
                // Only clicking the same category closes it. Z and B still cycle.
                else if (hit.action is Action.Tab or Action.Recruit)
                {
                    int tab=hit.action==Action.Recruit ? 2 : hit.value;
                    if (hud.Keys && hud.Tab==tab) Back();
                    else Act(Action.Tab,tab);
                }
                else if (hit.action==Action.Pause) pauseRequested=true;
                else if (OverHud && !unit) Act(hit.action, hit.value);
                // A click at the tank's controls fires. A miss must not drop the selection and the controls with it.
                else if (!AtControls && !Modal && !BuildPending && (Mode==Tool.Select || !TargetPending))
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
                if (!rotatingSite) { DigFrom=BuildPoint; rotatingSite=true; keys.Snap(true); }
                Vector2 dir=(WorldMouse-DigFrom)*Front;
                held=Mathf.Atan2(dir.x,dir.y)*Mathf.Rad2Deg;
                Settle();
            }
            if (turningView)
            {
                turnedView|=(Pointer-DragStart).sqrMagnitude>Prefs.Drag.Value*Prefs.Drag.Value;
                if (turnedView) Rig.Face(hud.ArrowBearing(Pointer));
                if (!released) return;
                turningView=false;
                if (!turnedView) Act(Action.FaceNorth);
                return;
            }
            if (draggingMap)
            {
                // Keep the gesture captured across base badges and unit labels, and a drag
                // on the corner map while it slips onto its frame or the bare field.
                if (!hud.OverChart(Pointer) && (hud.ExpandedMap || OverHud && !fieldLabel && !(hit.action==Action.Block && hud.OnMapFrame(Pointer))))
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
                        Jump(keepMap:true);
                        Rig.Center(hud.ToMap(Pointer),Rig.Span>180);
                    }
                }
                else
                {
                    if ((Pointer-DragStart).sqrMagnitude>Prefs.Drag.Value*Prefs.Drag.Value) mapPressTarget=null;
                    Rig.Center(mapPressTarget ?? hud.ToMap(Pointer),frameMap);
                }
            }
            if (!released) return;
            draggingMap = false;
            if (!Dragging) return;
            bool box = Boxing;
            // Returning a box to its origin cancels the drag. A same-update tap still hits its counter.
            // A box let go over the map, a card or the orders still takes what it went around on the field.
            if (Modal || OverHud && !unit && !(box && Mode==Tool.Select) || boxStarted && !box) { ReleasePointer(); return; }
            Dragging = false;
            if (Mode == Tool.Select)
            {
                bool shift = k != null && k.shiftKey.isPressed;
                if (hud.Station!=null) hud.Fold();
                // A box or ground gesture breaks the pair even if it leaves the same squad selected.
                if (box || (pressedUnit<0 && Hovered==null && HoveredStructure==null)) lastClicked=null;
                if (box) SelectBox(shift);
                else if (pressedUnit >= 0) Click(Game.OwnGroups[pressedUnit], shift);
                else if (Minimal && Hovered!=null) Click(Hovered,shift);
                else if (!shift && HoveredWork!=null && (HoveredWork.Plan.Ring || HoveredStructure==null && Hovered==null))
                    Act(HoveredWork.Plan.Ring ? Action.PlanWatch : Action.WorkSite,HoveredWork.Ticket);
                else if (HoveredStructure is { } building && (Hovered==null || Hovered.Garrison==building.Id) &&
                    (ClickInside(building,shift,PointedInside) || !shift && ShowHouse(building))) { }
                else if (Hovered != null) Click(Hovered, shift);
                else if (!shift && hoveredSite is { Lost:false, Type:Works.Depot } && hoveredSite.Side==Game.Viewer)
                    Act(Action.Depot,Game.Sites.IndexOf(hoveredSite));
                else if (!shift && hoveredSite is { Lost:false, Plan: { TakesPatients:true } })
                    Act(hoveredSite.Plan.Medical ? Action.Care : Action.Base,Game.Sites.IndexOf(hoveredSite));
                else if (!shift && hoveredSite is { Lost:false } && hoveredSite.Side==Game.Viewer && FieldHud.PlainService(hoveredSite))
                    Act(Action.Care,Game.Sites.IndexOf(hoveredSite));
                else if (!shift)
                {
                    ++selectionRevision;
                    Selection.Clear();
                }
            }
            else if (Mode==Tool.Rally) PlaceRally(WorldMouse);
            else
            {
                if (Plan.Line && !DiggingIn && !Linking && LineClick)
                {
                    PinCorner(Construction==Works.Trench || FreePlacement ? DigFrom :
                        Game.DefencePoint(Construction,DigFrom,out _));
                    return;
                }
                bool shift=k!=null && k.shiftKey.isPressed;
                bool repeat=Craft==null && (RepeatBuild || shift);
                bool chain=repeat && Plan.Line && !DiggingIn;
                var path=Plan.Line ? Drawn(releasing:true) : null;
                var at=Plan.Line ? path[0] : BuildPoint;
                if (!Plan.Line && Conversion==null) PreviewSite();
                bool connect=AccessLength>0 && !Plan.Line && Conversion==null;
                var crews=Sappers==null ? SelectedExcavator : Diggers!=null && Selection.Contains(Sappers) ? new List<Group>(Selection) : new List<Group>{Sappers};
                var receipt=Conversion!=null
                    ? Order(new(Request.Convert,value:(int)Construction){House=Conversion,Teams=SelectedExcavator})
                    : Craft!=null ? Order(BattleOrder.PadFor(Craft,at,BuildYaw,crews))
                    : Order(new(Request.Commission,value:(int)Construction)
                    {
                        Point=at,Yaw=BuildYaw,Teams=crews,
                        Connect=connect,Path=connect ? AccessRoute : path,Watch=Watch,Shape=Shape
                    });
                // What the player is told once the order stands, asked about what was in his hand at the click.
                int length=AccessLength;
                var brings=Craft;
                var watch=Watch;
                bool ring=Plan.Ring;
                Assignment Newest(Receipt answer) => Game.WorksInProgress[Game.WorksInProgress.Count-(answer.Linked?2:1)];
                string Told(Receipt answer)
                {
                    var works=Newest(answer);
                    return $"{works.Name} ordered at {Game.Map.Size.Grid(works.Start)}"+
                        (works.Funded ? "" : " · "+Game.Own.Short(works.Paid,works.Staff))+(answer.Check.Warning is string danger ? " · "+danger : "")+
                        (answer.Linked ? $" · {length} m access trench" : connect ? " · No room for the trench to it, dig one yourself" : "")+
                        (ring ? " · "+Skirmish.WatchSummary(watch,Game.Own.Faction) : "")+
                        (brings!=null ? $" · {brings.NameFor(Game.Own.Faction)} comes when it stands" : "");
                }
                if (receipt.Pending)
                {
                    receipt.Reply.Resolved+=answer=>{ if (answer.Ok) Notify(Told(answer)); };
                    var submittedAt=Conversion?.Center ?? at;
                    Vector2? chainEnd=chain ? path[^1] : null;
                    if (Construction==Works.Trench)
                    {
                        Game.PlanLine(Game.Own,Construction,path,out var route,out _,out _,trenchPreview,shape:Shape);
                        submittedAt=route[0];
                        if (chain) chainEnd=route[^1];
                    }
                    Mark(submittedAt);
                    AwaitPlacement(receipt.Reply,repeat,chainEnd,submittedAt);
                    return;
                }
                if (!receipt.Ok)
                {
                    Result(receipt.Error,null,priority:true);
                    TrackShortfall(receipt.Check);
                    keys.Offer(KeySound.Blocked);
                    return;
                }
                var placed=Newest(receipt);
                Mark(placed.Start);
                Result(null,Told(receipt));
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

        void AwaitPlacement(OrderBatch request,bool repeat,Vector2? end,Vector2 placed)
        {
            buildRequest=request;
            request.Resolved+=answer=>
            {
                if (buildRequest!=request) return;
                buildRequest=null;
                if (answer.Ok) FinishPlacement(repeat,end,placed);
                else keys.Offer(KeySound.Blocked);
            };
        }

        void FinishPlacement(bool repeat,Vector2? end,Vector2 placed)
        {
            NotifyPlacementCommit(placed);
            Learned("BuildUses",ref buildUses);
            if (!repeat) { Cancel(); return; }
            corners.Clear();
            if (end.HasValue) corners.Add(end.Value);
        }

        void PreviewSite()
        {
            AccessLength=0;
            Invalid=Game.CheckWork(Construction,BuildPoint,BuildPoint,yaw:BuildYaw);
            if (Invalid==null && !OverHud && (Plan.Gun || Plan.Hub && !FreePlacement && !From.Attached))
            {
                int metres=Game.PreviewAccess(Construction,BuildPoint,BuildYaw,AccessRoute,out var from,out var to);
                if (metres>0) (AccessLength,From,To)=(metres,from,to);
            }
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
                // On taken ground it goes to a free place under the pointer's reach, no further off than its own radius, and
                // stays there until the pointer has left it. The key takes one further away.
                if (NearbyPlot is Vector2 plot && ((raw-plot).sqrMagnitude<=Plan.Radius*Plan.Radius ||
                    !CommandHeld && Prefs.Keys.Held(Keyboard.current,Action.FitNearby) && (raw-searchCenter).sqrMagnitude<=4) && Mathf.Abs(Mathf.DeltaAngle(searchYaw,BuildYaw))<.1f &&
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
                Invalid==null || Game.BuildError(Construction)!=null)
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
                settledAt=FreePlacement ? point : Game.DefencePoint(Construction,point,out _);
                defenceLocked=settledAt!=point;
                From=Game.DefenceJoin(Construction,settledAt);
                LiveMetres=0;
                Invalid=Game.BuildError(Construction) ?? Game.GroundAt(Construction,settledAt);
                return;
            }
            var problem=Game.PlanLine(Game.Own,Construction,Drawn(),out var route,out From,out To,trenchPreview,shape:Shape);
            if (Construction!=Works.Trench)
            {
                settledAt=route[^1];
                From=Game.DefenceJoin(Construction,route[0]);
                To=Game.DefenceJoin(Construction,settledAt);
            }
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
            LiveMetres=PreviewMetres;
            for (int i=1;Construction!=Works.Trench && i<corners.Count && i<route.Count;i++) LiveMetres-=(route[i]-route[i-1]).magnitude;
            Invalid=Linking && PreviewLength==0 ? null : Game.BuildError(Construction) ?? problem;
        }

        // Pinned corners survive a rejected stroke. Only an accepted order advances the start.
        public List<Vector2> Drawn(bool releasing=false)
        {
            bool trace=Dragging || releasing;
            if (DiggingIn && (!trace || Path.Count<=1 && (WorldMouse-DigFrom).sqrMagnitude<SampleStep*SampleStep))
            {
                if (!Linking) return DigPath();
                drawing.Clear();
                drawing.Add(corners[0]);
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

        // Where a click digs: the preview shows this line and the order is exactly it.
        List<Vector2> DigPath()
        {
            // Fitting tries many lines. Under a still pointer the ground is asked again once a second, and at once after an order, also while paused.
            var asked=(Game.Ticks/Production.TicksPerSecond,Game.Own.Works.Count,WorldMouse,Rig.Right,Shape);
            if (!asked.Equals(dugFor)) { dugFor=asked; Game.DigLine(Game.Own,WorldMouse,Rig.Right,Shape,dug); }
            drawing.Clear();
            drawing.AddRange(dug);
            return drawing;
        }

        void SendWorkers(Assignment work)
        {
            var response=Order(new(Request.Help){Teams=Selection,Ticket=work.Ticket});
            Result(response,"Work ordered · "+work.Name);
        }

        void ValidateOrderTool()
        {
            if (Arrival!=null && !TargetPending && !Game.Own.Queue.Contains(Arrival) &&
                Game.ArrivalByTicket(Game.Own,Arrival.Ticket)==null)
            {
                Cancel();
                Notify(BattleOrder.Stale);
                return;
            }
            if (Mode==Tool.FieldPoint && (fieldUnit!=null ? !CanFieldOrder || First!=fieldUnit : FieldCrew==null) || (Mode==Tool.Land || NextFlight!=FlightStep.None) && !Flying ||
                Mode==Tool.ForceTarget && !CanAim() || Mode==Tool.OuterStreets && !InfantryOnFoot || Mode==Tool.Point && !Lan.CanPoint ||
                Mode==Tool.AimMission && !CanPickTarget || Mode==Tool.Patrol && !CanPatrol || Mode==Tool.DroneStrike && !CanDive)
                Cancel();
        }

        void Cancel()
        {
            DropTool();
            hud.Fold();
        }

        void DropTool()
        {
            fieldUnit=null;
            Arrival=null;
            TargetRequest=null;
            House=null;
            ResetBuild();
            ReleasePointer();
            Mode = Tool.Select;
            NextFlight=FlightStep.None;
            queueing=false;
        }

        void ResetBuild()
        {
            corners.Clear();
            buildRequest=null;
            RepeatBuild=DiggingIn=false;
            defenceLocked=placementLocked=UsingPlot=false;
            Sappers=null;
            Craft=null;
            Shape=TrenchShape.Drawn;
            AccessLength=0;
            NearbyPlot=null;
            searchIndex=0;
            Conversion=null;
        }

        // What a friend points at and orders stands on this screen for a few seconds. It is never part of the battle.
        const float PointSeconds=6, OrderSeconds=4;
        internal readonly (Vector2 at,float until)[] Points=new (Vector2,float)[LanSession.MaxPlayers];
        internal readonly List<(Group unit,int seat,float until)> FriendOrders=new();

        // With the pointer on the field or a map that place is shown, and a sign there means what it stands for.
        // From a button the next click says where.
        void PointHere()
        {
            if (now.OverPanel && !hud.OverChart(Pointer)) { BeginTool(Tool.Point); return; }
            Lan.PointAt(MissionShortcut(now.Hit,now.FieldLabel) ?? MissionPoint);
            if (Mode==Tool.Point) Cancel();
        }

        void ShowPoint(int seat,Vector2 at)
        {
            Points[seat]=(Game.Map.Size.Clamp(at),FilmTime.Now+PointSeconds);
            keys.Offer(KeySound.Step);
        }

        void ShowFriendOrder(int seat,BattleOrder order)
        {
            if (order.Unit!=null) Follows(order.Unit,seat);
            if (order.Teams!=null) foreach (var team in order.Teams) Follows(team,seat);
        }

        void Follows(Group unit,int seat)
        {
            var mark=(unit,seat,FilmTime.Now+OrderSeconds);
            for (int i=0;i<FriendOrders.Count;i++)
                if (FriendOrders[i].unit==unit) { FriendOrders[i]=mark; return; }
            FriendOrders.Add(mark);
        }

        void BeginTool(Tool tool,bool smoke=false)
        {
            bool close=Mode==tool && aimsSmoke==smoke;
            Cancel();
            aimsSmoke=smoke;
            if (!close) Mode=tool;
        }

        void SendDrone(bool hover)
        {
            if (!hover) { BeginTool(Tool.Patrol); return; }
            if (!Game.DronePose(First,1,out var drone,drift:false)) return;
            Cancel();
            var point=drone.Ground();
            // Each drone stops where it is. A team whose drone is down holds.
            Drones(point,"hovers",g=>g.NeedsLaunch ? new BattleOrder(Request.Hold,g) :
                Patrols(g) && Game.DronePose(g,1,out var own,drift:false) ?
                    new BattleOrder(Request.Patrol,g,flag:true){Point=own.Ground(),Ticket=g.Issued} : (BattleOrder?)null);
        }

        void PatrolDrones(Vector2 point) => Drones(point,"circles",
            g=>Patrols(g) ? new BattleOrder(Request.Patrol,g){Point=point,Ticket=g.Issued} : (BattleOrder?)null);

        void Drones(Vector2 point,string does,System.Func<Group,BattleOrder?> order)
        {
            var (given,refused,reply)=Each(order,"order");
            string text=(given>1 ? $"{given} drone teams · " : "Drone "+does+" · ")+Game.Location(point);
            if (reply!=null)
            {
                AwaitTarget(reply,point);
                if (refused==null) WhenTaken(reply,text,false);
                return;
            }
            if (given>0) Placed(point);
            Result(given==0 ? refused : null,refused==null ? text : text+" · "+refused);
        }

        // Pick a blueprint from the sidebar or a hotkey: check it can start at all,
        // then follow the cursor with its footprint until the player places it.
        void BeginBuild(Works type,Group digging=null,Profile craft=null)
        {
            if (Mode == Tool.Build && Construction == type && Craft==craft) { Cancel(); return; }
            digging??=HandCrew(type);
            var quote=craft!=null ? Game.CheckPadFor(Game.Own,craft,out _) : Game.CheckBuild(Game.Own,type);
            if (craft!=null) hud.Answer(Action.Buy,craft.OrderId,quote.Success);
            if (!quote.Success && !Blueprint.Of(type).CanRefit)
            {
                if (craft==null) hud.Answer(Action.Blueprint,(int)type,false);
                Result(quote,null);
                return;
            }
            if (following) BeginNavigation();
            bool repeat=RepeatBuild && FieldHud.HasWorkTool(Construction) && FieldHud.HasWorkTool(type);
            Cancel();
            RepeatBuild=repeat;
            Sappers=digging;
            DiggingIn=type==Works.Trench && digging!=null;
            if (craft==null) hud.ShowBlueprint(type);
            Craft=craft;
            Construction = type;
            Watch=PostRoster.Empty;
            Mode = Tool.Build;
            keys.Offer(KeySound.Open);
            held = null;
            Message=null;
        }

        void Train(int id)
        {
            if (!Training.Available) { Notify(Training.SoloOnly); return; }
            switch (id)
            {
                case Training.Skip: Training.Pass(); return;
                case Training.Leave: Training.Stop(); return;
                case Training.Hurry: Training.Rush(); return;
                case Training.Dismiss: Training.DropCue(); return;
                case Training.Show:
                    if (hud.LessonPlace is not (Vector2 at,float span)) return;
                    Jump();
                    Rig.Locate(at,hud.CommandView,zoom:span);
                    return;
            }
            // The lessons have a battle of their own. Any other one goes on as it is.
            if (!AtTitle && !Training.Guided) return;
            if (id!=Training.Resume) Training.Go(id==Training.Replay ? Training.Step.Look : (Training.Step)(id-Training.First));
            if (Training.Lesson==Training.Step.Done) return;
            if (AtTitle || id==Training.Replay) { Load(Training.Rules(Setup.AlderFaction),Panel.Field,train:true); return; }
            SetRoot(Panel.Field);
            Minimal=false;
            Training.Start();
        }

        internal void Act(Action action, int id = 0)
        {
            if (Renaming && Menu==Panel.Lan && action!=Action.FriendName) EndName(action==Action.Back);
            var row=OrderRow.Of(action);
            if (Watching && !Modal && !row.Has(OrderTrait.Watching)) return;
            if (action==Action.Training) { Train(id); return; }
            if (action==Action.Fleet && hud.Station!=Game.Sites[0]) { Notify(BattleOrder.Stale); return; }
            if (row.Has(OrderTrait.AtStation) && hud.Station!=null)
            {
                if (hud.StationPending) { Notify(FieldHud.WaitingForHost); return; }
                if (!hud.StationAvailable || (action is Action.Buy or Action.BuyMounted) && Game.Own.Depot!=hud.Station)
                { Notify(BattleOrder.Stale); return; }
            }
            if (row.Page is Panel page && Menu!=page || row.When?.Invoke(this,id)==false) return;
            if (row.Blocked?.Invoke(this,id) is string reason) { Result(reason,null); return; }
            if (row.Lights) hud.LightKey(action,id);
            keys.Press(action);
            if (action!=Action.MapOptions) hud.LayersOpen=false;
            if (Aiming && action!=Action.Speed && action!=Action.Pause) ReleasePointer();
            row.Does?.Invoke(this,action,id);
        }

        void ToggleInterface()
        {
            ReleasePointer();
            if (Menu==Panel.Pause) Back();
            Minimal=!Minimal;
            if (Minimal) hud.Fold();
        }

        void LookThere()
        {
            StopAirMotion();
            AirFollowing=false;
            airOffset=hud.ScopeOffset(Pointer);
            airGoal=Mathf.Min(StationSpan,AirSpan);
        }

        void OrderAirStrike(Action action)
        {
            if (!InAir || AirPending || Game.Own.Air.Strike!=AirStrike.Ready ||
                AirSelection<0 || !hud.HasPanelControl(action,AirSelection)) return;
            // Keys run before clicks. A new pick or cancellation must win over Enter.
            if (Mouse.current is Mouse mouse && (mouse.rightButton.wasPressedThisFrame ||
                mouse.leftButton.wasPressedThisFrame && hud.Hit(Pointer,out _) != (action,AirSelection))) return;
            SendAir(Request.Strike);
        }

        void PickFieldOrder(FieldOp op)
        {
            if (AtControls && op==FieldOp.Smoke) { ScreenAhead(); return; }
            if (Mode==Tool.FieldPoint && FieldChoice==op) { Cancel(); return; }
            Cancel();
            Mode=Tool.FieldPoint;
            FieldChoice=op;
            fieldUnit=CanFieldOrder && Game.OffersField(First,op) ? First : null;
        }

        void ShowReports()
        {
            if (!hud.DistrictOpen || Mode!=Tool.Select) { TogglePanel(Action.Traffic); return; }
            hud.DistrictRadio=!hud.DistrictRadio;
            hud.DistrictDetails=false;
            hud.ShowLayer(MapLayer.Field);
            hud.FilterReports(0);
        }

        void TogglePanel(Action action)
        {
            bool close=hud.OpenPanel==action;
            if (action==Action.Chart && (PickingPoint || Mode==Tool.ForceTarget)) hud.Fold();
            else Cancel();
            Minimal=false;
            if (close) return;
            if (action==Action.Support) hud.ShowOrders(FieldHud.SupportTab);
            else hud.ShowPanel(action);
        }

        void ShowOrders(int first,int last)
        {
            // A repeated key steps through this family, then returns to the field.
            int next=hud.Keys && hud.Tab>=first && hud.Tab<=last ? hud.Tab+1 : first;
            Cancel();
            Minimal=false;
            if (next<=last) hud.ShowOrders(next);
        }

        void ShowStation(Action action,int id)
        {
            if ((uint)id>=Game.Sites.Count) return;
            var site=Game.Sites[id];
            var type=action==Action.Base ? Works.ForwardBase : action==Action.Depot ? Works.Depot : Works.Outpost;
            if (site.Type!=type || !Game.CanSupplyTo(site)) return;
            // The corner map is for looking. The sign on the field and the large map open the panel.
            bool glance=action!=Action.Outpost && !hud.ExpandedMap && hud.OverChart(Pointer);
            bool locate=glance || action!=Action.Outpost && hud.ExpandedMap;
            Minimal=false;
            Cancel();
            if (locate) { Jump(); Rig.Frame(site.Position); }
            else BeginNavigation();
            if (!glance) hud.Station=site;
        }

        void DeployFrom(int id)
        {
            if (hud.StationPending) { Notify(FieldHud.WaitingForHost); return; }
            if ((uint)id>=Game.Sites.Count) return;
            var destination=Game.Sites[id];
            if (!hud.OrdersOpen && destination!=hud.Station || !destination.Plan.Base ||
                destination.Side!=Game.Viewer || !Game.CanSupplyTo(destination) || Game.Own.Depot==destination) return;
            var receipt=Order(new(Request.Base,value:id));
            if (!receipt.Pending) Notify(receipt.Error ?? "New units come out at "+destination.Name);
        }

        void ShowTab(int id)
        {
            Cancel();
            Minimal=false;
            hud.ShowOrders(id);
        }

        void BuildFromStation(int id)
        {
            if (hud.StationPending || !hud.StationAvailable) return;
            var stationPoint=hud.Station.Position;
            BeginBuild((Works)id);
            if (Mode==Tool.Build && Construction==Works.Trench) corners.Add(stationPoint);
        }

        void ShowWork(Action action,int id)
        {
            var job=Game.Own.WorkByTicket(id);
            if (job==null || (job.Plan.Ring)!=(action==Action.PlanWatch)) { Notify(BattleOrder.Stale); return; }
            bool locate=hud.InspectedJob!=null;
            Minimal=false;
            Cancel();
            hud.InspectedJob=job;
            if (locate) { Jump(); Rig.Frame(job.Focus); }
        }

        void ChangeWork(Action action,int id)
        {
            var job=Game.Own.WorkByTicket(id);
            if (job==null || job!=hud.InspectedJob) { Notify(BattleOrder.Stale); return; }
            if (action==Action.SendWorkers) SendWorkers(job);
            else if (Order(new(Request.CancelWork){Ticket=id}).Error is string error) Notify(error);
        }

        void ShowMedbay(int id)
        {
            if ((uint)id>=Game.Sites.Count) return;
            var medbay=Game.Sites[id];
            if (medbay.Lost || !medbay.Plan.Medical && !FieldHud.PlainService(medbay)) return;
            Minimal=false;
            Cancel();
            hud.Clinic=medbay;
            hud.CarePage=0;
            BeginNavigation();
        }

        void SendMedic()
        {
            if (hud.Clinic is Site bay)
            {
                bool order=!hud.DisplayedMedic;
                Result(Order(new(Request.Medic,flag:order){Site=bay}),order?"Medic team requested":"Medic team released");
            }
        }

        void SendToCare(int id)
        {
            // The drawer of a radio station or bunkhouse takes no patients.
            var open=hud.Clinic is { Plan: { Medical:true } } medbay ? medbay : null;
            var hospital=open ?? hud.DisplayedCare;
            if (hospital==null || (uint)id>=Game.OwnGroups.Count) return;
            var patient=Game.OwnGroups[id];
            if (open==null && (patient!=First || Selection.Count!=1 || SelectedPerson>=0 || patient.Wounded==0))
            { Notify(BattleOrder.Stale); return; }
            Result(Order(new(Request.Care,patient){Site=hospital}),patient.Call+" ordered to "+hospital.Name);
        }

        void LocateTeam(int id)
        {
            var team=Game.OwnGroups[id];
            if (team.ReportedAt<0 || team.LostAt>=0 || team.Safe) return;
            Jump();
            Rig.Locate(team.Position,hud.CommandView,up:UnitRise(team));
            Mark(team.Position);
        }

        void FindGround()
        {
            if (Mode!=Tool.Build || Plan.Line) return;
            var ground=Game.FindSite(Game.Own,Construction,Rig.Focus,BuildYaw)
                ?? Game.FindSite(Game.Own,Construction,Game.Own.Depot.Position,BuildYaw);
            if (ground.HasValue)
            {
                Rig.Inspect(ground.Value,false);
                Mark(ground.Value);
                Notify("Open ground found · Click to build there");
            }
            else Result("No clear ground nearby. Look somewhere else.",null,priority:true);
        }

        void ShowDistrictDetails()
        {
            hud.DistrictDetails=hud.Survey;
            hud.DistrictRadio=false;
            hud.ShowLayer(MapLayer.Field);
        }

        void ShowMapLayer(int id)
        {
            hud.DistrictRadio=hud.DistrictDetails=false;
            var selectedSite=hud.Station;
            if (PickingPoint && (MapLayer)id!=MapLayer.Field) Cancel();
            if (!hud.ExpandedMap) Act(Action.Chart);
            hud.ShowLayer((MapLayer)id);
            if (hud.SupplyOpen && Game.CanSupplyTo(selectedSite))
                hud.RouteAction(Action.SupplySite,Game.Sites.IndexOf(selectedSite));
        }

        void VisitSpeaker(int id)
        {
            if (Visiting(Action.Speaker,id)) { ReturnToView(); return; }
            if ((uint)id<Game.OwnGroups.Count && Game.OwnGroups[id] is { ReportedAt:>=0 } voice)
                Visit(Action.Speaker,id,UnitPoint(voice),voice.Call,"Last reported position",voice.Riding ?? voice);
        }

        void ReturnToView()
        {
            var origin=beforeReports.Value;
            BeginNavigation(SelectedPerson);
            if (hud.Dispatches) hud.Fold();
            Rig.Glide(origin.focus,origin.span,origin.rise,origin.bearing);
            Pulse=0;
            Notify("Previous view");
        }

        void SelectRiders(int id)
        {
            if (Selection.Count!=1 || First.Id!=id || First.Seats<=0 || Game.SeatsUsed(First)<=0) return;
            var carrier=First;
            BeginSelection(false);
            foreach (var squad in Game.OwnGroups)
                if (squad.Riding==carrier) Selection.Add(squad);
            SelectSound();
            if (Mode!=Tool.Select) Cancel();
        }

        void FindWaiting()
        {
            var unit=hud.NextWaiting(First);
            if (unit==null) { Notify("No units waiting"); return; }
            Jump();
            if (hud.OpenPanel is not (Action.Ground or Action.ToggleRoster)) hud.Fold();
            Choose(unit,false);
            Rig.Locate(UnitPoint(unit),hud.CommandView,up:UnitRise(unit));
        }

        void SelectGroup(int id)
        {
            var picked=Game.OwnGroups[id];
            if (picked.ReportedAt<0 || picked.Safe) return;
            if (!ShiftHeld && (Gone(picked) || First==picked && Selection.Count==1 && !LocateDrone()))
            {
                bool frame=Rig.Wide || SelectedPerson>=0;
                Jump();
                Rig.Locate(UnitPoint(picked),hud.CommandView,immediate:!frame,up:UnitRise(picked));
            }
            Choose(picked,ShiftHeld);
            if (Mode!=Tool.Select) Cancel();
        }

        void ShowPerson(Action action,int id)
        {
            if (First==null || (uint)id>=First.Reports.Length) return;
            var person=First.Reports[id];
            // Following already, one who rides can be switched to.
            if (action==Action.Inspect && !person.CanFollow && (!Following || person.Condition==Condition.Dead || person.Recovered)) return;
            if (Mode!=Tool.Select) Cancel();
            BeginNavigation(id);
            selectedPersonKey=person.Key;
            if (action==Action.Person) Rig.Look(View.LocateMember(First,id),UnitRise(First));
            else following=true;
        }

        void LocateBase(Action action,int id)
        {
            Jump();
            FrameBase(Game.BasePosition(id));
            if (action==Action.Delivery && Game.CanSupplyTo(0))
            {
                Cancel();
                hud.Station=Game.Sites[0];
            }
        }

        // A tied flag alone says nothing about where people are fighting.
        internal Vector2? TownFight(Town town,Town.Observation streets)
        {
            Group latest=null;
            foreach (var g in Game.OwnDesk.Units)
                if (g.UnderFire && g.RecentFire(Game.Ticks) && g.LostAt<0 && !g.Safe &&
                    (latest==null || g.LastFireReport>latest.LastFireReport) && town.BlockAt(g.Position)>=0)
                    latest=g;
            if (latest!=null) return latest.Position;
            for (int i=0;i<Town.BlockCount;i++)
                if (streets.Block(i) is { Contested:true }) return town.BlockCenter(i);
            return null;
        }

        internal static Vector2? ReportedThreat(Skirmish game,Town town)
        {
            var desk=game.OwnDesk;
            Sighting? latest=null;
            foreach (var seen in desk.Contacts.Values)
                if (!seen.ByEar && !seen.Evacuating && !seen.Airborne && desk.IsContact(seen,game.Ticks) &&
                    (!latest.HasValue || seen.At>latest.Value.At) && town.Contains(seen.Position)) latest=seen;
            return latest?.Position;
        }

        void VisitTown(Action action,int id)
        {
            if (Visiting(action,id)) { ReturnToView(); return; }
            var town=Game.Towns[id];
            var at=TownFight(town,town.Watched(Game.Viewer,Game.Ticks)) ?? ReportedThreat(Game,town) ?? town.Center;
            Visit(action,id,at,town.Name,null,fight:town);
        }

        void LocateTown(int id)
        {
            var town=Game.Towns[id];
            Jump();
            if (town.Contested && TownFight(town,View.Observe(town)) is Vector2 at)
            {
                Rig.Locate(at,hud.CommandView);
                Mark(at);
            }
            else Rig.FrameTown(town,hud.WideView);
        }

        void TakeDown(int id)
        {
            var gun=House?.HasFixedGun==true ? House : null;
            var site=House?.Service ?? (hud.Clinic is { } open && Game.Sites.IndexOf(open)==id ? open : hud.Station);
            if (gun!=null ? ~gun.Id!=id : site==null || Game.Sites.IndexOf(site)!=id)
            { Notify(BattleOrder.Stale); return; }
            var receipt=Order(new(Request.TakeDown){ House=gun,Site=site });
            Result(receipt,(gun?.Name ?? site.Name)+" taken down");
            if (House!=null && (receipt.Ok || receipt.Pending)) House=null;
        }

        void ManWeapon(int id)
        {
            if (House?.Id!=id) return;
            var gun=House;
            House=null;
            Result(Order(new(Request.Man){House=gun}),"Crew ordered to "+gun.Name);
        }

        void SendCrew(int id)
        {
            if (hud.CrewTarget(id) is not { } target) { Result("Post no longer empty",null); return; }
            var (house,post)=target;
            if (house!=null) Result(Order(new(Request.Man){House=house}),"Crew ordered to "+(house.Service?.Name ?? house.Name));
            else if (Game.CrewFor(post,Game.Viewer) is { } squad)
                Result(Order(new(Request.Man,squad){Point=post.At}),squad.Call+" to the lookout");
            else Result("No squad is free",null);
        }

        void PauseRoad(int id)
        {
            if (id<=0 || id>=Game.Sites.Count) return;
            House=null;
            var road=Game.Sites[id];
            bool pauseRoad=road.Priority!=Urgency.Paused;
            Result(Order(new(Request.Priority,value:id,flag:pauseRoad)),
                $"Supply road to {road.Name} {(pauseRoad ? "paused" : "resumed")}");
        }

        void LocateSupport()
        {
            if (First!=null && hud.SupportPoint(First) is Vector2 reportPoint)
            {
                Jump();
                Rig.Locate(reportPoint,hud.CommandView);
            }
        }

        // While its drone flies, a crew is found where the drone is. From there the next press goes to the crew.
        bool LocateDrone()
        {
            if (Selection.Count!=1 || SelectedPerson>=0 || !First.Stats.PilotsDrone || !Game.DronePose(First,1,out var drone) ||
                Vector2.Distance(drone.Ground(),Rig.Focus)<VehicleLibrary.DroneRadius*.25f) return false;
            Jump();
            Rig.Glide(drone.Ground(),hud.SupportSpan(VehicleLibrary.DroneRadius));
            return true;
        }

        void DigIn(Action action,int id)
        {
            var stationPost=hud.Outpost;
            var crew=SelectedSappers;
            if (action==Action.SapPost)
            {
                if (stationPost==null || hud.StationPending || !hud.StationAvailable || (uint)id>=Game.OwnGroups.Count) return;
                crew=Game.OwnGroups[id];
                if (!Game.BuildsByHand(Works.Trench,crew) || crew.Garrison!=stationPost.Host.Id) { Notify(BattleOrder.Stale); return; }
            }
            if (action==Action.DigIn && Mode==Tool.Build && Construction==Works.Trench && Sappers!=null) { DiggingIn=!DiggingIn; return; }
            BeginBuild(Works.Trench,crew);
            if (DiggingIn && action==Action.SapPost) corners.Add(stationPost.Position);
            if (DiggingIn) Notify(Linking ? "Drag a trench from here or click where it ends" : "Click to dig in or drag a trench");
        }

        void PickEnemy()
        {
            BeginTool(Tool.ForceTarget);
            PriorityMessage=false;
        }

        void ToggleWeapon(int id)
        {
            if (Selection.Count!=1 || Mode!=Tool.Select || Rig.LowView || (uint)id>byte.MaxValue) return;
            var receipt=Order(BattleOrder.ToggleWeapon(First,(VehicleMount)id));
            Result(receipt,Receipt.WeaponState(receipt.HoldingFire));
        }

        void Suppress()
        {
            if (Mode!=Tool.Select) Cancel();
            var suppression=Order(new(Request.Suppress){Teams=Selection});
            if (!suppression.Ok) Result(suppression.Error,null);
            else if (suppression.Suppressing is bool suppressing)
                Notify(Receipt.FireRate(suppressing));
        }

        void SetPosture(int id)
        {
            if (Mode!=Tool.Select) Cancel();
            var (changed,refused,reply)=Each(g=>new(Request.Posture,g,id),"order",Selection.Count);
            if (Selection.Count==0 || reply!=null) return;
            Result(changed==0 ? refused : null,
                $"{changed} {(changed==1?"squad":"squads")} · {(id<0 ? "Automatic stance" : ((Stance)id).ToString())}");
        }

        void ShowLevel(int id)
        {
            if (id<0) { if (FloorAtPointer is Structure currentFloor) View.SwitchFloor(currentFloor); }
            else if (House!=null) View.InspectLevel(House,id);
        }

        void AdaptHouse(int id)
        {
            if (House==null) return;
            var subject=House;
            var issue=Order(new(Request.Convert,value:id){House=subject,Teams=SelectedExcavator});
            Result(issue,$"{House.Name} · {Blueprint.Of((Works)id).Name} planned");
            if (issue.Pending)
                issue.Reply.Resolved+=answer=> { if (answer.Ok && House==subject) House=null; };
            else if (issue.Ok) House=null;
        }

        void LeaveHouse()
        {
            if (House is not { Holdable:true } left || HeldSelection(left)==0) return;
            bool besieged=left.Besieged(Game.Viewer);
            var back=left.BackWay(Game.Viewer);
            var exit=back ?? left.Door;
            var (sent,refused,reply)=Each(g=>g.Stats.Human ? new BattleOrder(Request.Move,g){Point=exit} : null,"move");
            if (sent>0) Mark(exit);
            if (reply!=null)
            {
                reply.Resolved+=_=>{ if (reply.Accepted>0 && House==left) House=null; };
                return;
            }
            if (sent>0) House=null;
            Result(sent>0 ? null : refused,back!=null ? "Out by a back window" : besieged ? "They leave when the fight is over" : "Moving outside");
        }

        void EnterHouse(Action action,int id)
        {
            var house=House;
            if (house==null && action==Action.Fortify)
            {
                var site=hud.Clinic ?? hud.Outpost;
                if (site==null || site.Lost || site.Host?.Id!=id) return;
                house=site.Host;
            }
            if (house is not { Holdable:true }) return;
            House=null;
            Occupy(house,action==Action.Fortify);
        }

        void ShowStructure(int id)
        {
            var house=Game.Structures[id];
            if (ClickInside(house,ShiftHeld)) return;
            if (house.Holdable && !ShiftHeld)
            {
                OpenHouse(house);
                return;
            }
            Jump();
            Rig.Frame(house.Center);
        }

        void ShowWholeMap()
        {
            if (hud.ExpandedMap)
            {
                ReleasePointer();
                if (hud.SupplyOpen) hud.RouteAction(Action.SupplyZoom,0);
                else hud.FitDistrict();
                return;
            }
            Jump();
            Rig.Overview();
        }

        void LocateEnemy(int id)
        {
            Jump();
            Rig.Frame(hud.EnemySite(id).Position);
            NextRival=hud.EnemySlot(id+1);
        }

        void TogglePause()
        {
            if (OnCourse) ToggleReplay();
            else if (Reviewing) Review.Toggle();
            else if (Lan.Active) Lan.TogglePause();
            else
            {
                // Go gives him the field, Pause the units to put on it.
                if (Mode==Tool.Stage || CanStage && hud.OrdersOpen) Cancel();
                soloPaused=!soloPaused;
                if (CanStage && Mode==Tool.Select && hud.OpenPanel==Action.Ground) hud.ShowOrders(Mathf.Max(hud.Tab,FieldHud.InfantryTab));
            }
        }

        void EditKeys(Action action,int id)
        {
            if (hud.EditBinding(action,id))
                keys.Offer(action switch {
                    Action.CancelKey=>KeySound.Close,
                    Action.EditKeys when !hud.EditingKeys=>KeySound.Close,
                    Action.SwapKeys or Action.ResetKeys=>KeySound.Bind,
                    _=>KeySound.Open
                });
        }

        void ShowSettings(int id)
        {
            hud.CloseKeys();
            if (Menu is Panel.Main or Panel.Guide) Push(Panel.Options);
            hud.PointerMenu();
            Prefs.Page=id;
        }

        void ApplyPreset(int id)
        {
            Prefs.SetPreset(id);
            SavedOptions.Save();
            ApplyOptions();
            video.Apply(false);
        }

        void ChangeSpeed(int id)
        {
            // The shortcut uses the local preference to choose a rate for this match.
            float speed=id==HalfSpeed ? .5f : id==0 ? (MatchSpeed==1 ? Prefs.Fast.Value : 1) : Mathf.Clamp(id,1,MaxSpeed);
            if (Lan.Active) Lan.ChangeSpeed(speed);
            else soloSpeed=speed;
        }

        void ShowGuide()
        {
            GuidePage=0;
            Push(Panel.Guide);
        }

        void ShowGuidePage(int id)
        {
            hud.PointerMenu();
            GuidePage=id;
        }

        void ShowUpdates(Panel side)
        {
            // Two sides of one page. Turning it over keeps the way back to the title.
            if (Menu==side || Installer.Busy || Menu is not (Panel.Main or Panel.WhatsNew or Panel.Updates)) return;
            if (Menu!=Panel.Main) Back();
            Push(side);
        }

        void GetUpdate(int id)
        {
            // A displayed Cancel must never become Install when a download finishes.
            if (Installer.Busy || id!=(int)Updates.State) return;
            Installer.Abort();
            switch (Updates.State)
            {
                case DesktopUpdate.Phase.Ready: Installer.Begin(Updates); break;
                case DesktopUpdate.Phase.Available: Updates.Download(); break;
                case DesktopUpdate.Phase.Downloading: Installer.CancelDownload(Updates); break;
                case DesktopUpdate.Phase.Current:
                case DesktopUpdate.Phase.Failed: Updates.Check(); break;
            }
        }

        void BrowseLan()
        {
            soloRules=Setup;
            soloDistrict=district;
            hud.ResetInvite();
            Lan.Browse();
            Push(Panel.Lan);
        }

        void HostGame(bool invite)
        {
            hud.ResetInvite();
            Lan.Host(district,Setup.Contest.Sandbox ? Setup.With(mode:BattleMode.TownControl) : Setup);
#if !UNITY_WEBGL
            if (invite && Lan.Lobby) Lan.OpenInvite();
#endif
        }

        void RetryLan()
        {
            if (Lan.CanRetry) Lan.Retry();
            else Lan.Browse();
        }

        void ScanLan()
        {
            if (Lan.Stage==LanStage.Failed) Lan.Browse();
            else if (Lan.Stage==LanStage.Browse) Lan.Rescan();
        }

        void EditLanAddress(Action action)
        {
            if (action==Action.LanPaste) Lan.PasteAddress();
            if (action==Action.LanClear) Lan.ClearAddress();
            hud.FocusLanAddress();
        }

        void SetLanFaction(int id)
        {
            if (hud.ChoosingSeat && hud.SeatMenu>1)
                Lan.SetFaction(MatchRules.SideAt(hud.SeatMenu-2),(Faction)id);
            hud.EditSeats(0);
        }

        void SetLanSide(int id)
        {
            if (Lan.Hosting) Lan.SetSide(hud.ChoosingSeat && hud.SeatMenu<0?-hud.SeatMenu:Lan.LocalSeat,id);
            else if (Lan.LocalSide!=id) Lan.RequestSide(id);
            hud.EditSeats(0);
        }

        void KickPlayer(int id)
        {
            if (Lan.Hosting && hud.ChoosingSeat && hud.SeatMenu==-id) Lan.Kick(id);
            hud.EditSeats(0);
        }

        // Keep the duel's original flag ids, including -1 for Any.
        internal static int ComputerFlag(int seat,int choice) => (seat-1)*(MatchRules.FactionCount+1)+choice;

        void ChooseOpponent(int id)
        {
            if (Lan.Lobby || id<AnyOpponent || id>=ComputerFlag(Setup.TeamCount,AnyOpponent)) return;
            int seat=1+(id-AnyOpponent)/(MatchRules.FactionCount+1);
            int choice=id-ComputerFlag(seat,0);
            computerChoice[seat]=choice;
            if (choice!=AnyOpponent) Setup=Setup.WithFaction(MatchRules.SideAt(seat),(Faction)choice);
        }

        void SoloArmies(int id)
        {
            int count=id==TwoPairs ? 4 : id;
            if (Lan.Lobby || count is <2 or >4 || !MatchRules.Supports(Setup.Mode,count)) return;
            // Seat zero is the player. The save reader requires all remaining seats to be computers.
            Setup=Setup.Armies(count,(1<<count)-2,id==TwoPairs);
        }

        void ChangeRules(Action action,int id)
        {
            if (Menu!=Panel.Setup && !(Menu==Panel.Lan && Lan.Lobby && Lan.Hosting)) return;
            var mapChoice=SelectedDistrict;
            var settings=Lan.Lobby?Lan.Rules:Setup;
            switch (action)
            {
                case Action.District: mapChoice=Vale.Normalize((District)id); break;
                case Action.ChangeMode: settings=settings.With(mode:(BattleMode)id); break;
                case Action.Duration: settings=settings.With(minutes:id); break;
                case Action.TownGoal: settings=settings.With(townTarget:id); break;
                case Action.Stock: settings=settings.With(supplies:id); break;
                case Action.Weather: settings=settings.With(sky:(Sky)id); break;
                case Action.Rival: if (ValidDifficulty(id)) settings=settings.With(rival:(Difficulty)id); break;
            }
            if (Lan.Lobby) Lan.ApplySettings(mapChoice,settings);
            else { district=mapChoice; Setup=settings; }
        }

        void Deploy()
        {
            var kept=Setup.Contest.Sandbox ? KeptPlayground() : null;
            SaveSetup();
            if (kept!=null) Resume(kept);
            else Load(SoloMatch(Setup),Panel.Field);
        }

        // The setup page as it stands, for the next start of the game.
        void SaveSetup()
        {
            SavedOptions.Write("BattleDistrict",(int)district);
            SavedOptions.Write("BattleMode",(int)Setup.Mode);
            SavedOptions.Write("BattleMinutes",Setup.Minutes);
            SavedOptions.Write("TownTarget",Setup.TownPreset);
            SavedOptions.Write("BattleSupplies",Setup.Supplies);
            SavedOptions.Write("BattleSky",(int)Setup.Sky);
            SavedOptions.Write("RivalCommand",(int)Setup.Rival);
            for (int seat=1;seat<computerKeys.Length;seat++)
                if (computerChoice[seat] is int opponent) SavedOptions.Write(computerKeys[seat],opponent);
            SavedOptions.Write("AlderFaction",(int)Setup.AlderFaction);
            SavedOptions.Write("BattleArmies",Setup.TeamCount);
            SavedOptions.Write("BattlePairs",Setup.Pairs ? 1 : 0);
            SavedOptions.Write("BattleStart",(int)StartChoice);
            SavedOptions.Save();
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void UpgradeConvoy()
        {
            var fleet=Order(new(Request.Fleet));
            Result(fleet,hud.Keys ? null : $"Convoy upgrade queued at {Game.Sites[0].Name} · {TimeLabel.Seconds(Production.ConvoySeconds)}");
        }

        void AddSupplyTruck(int id)
        {
            if (hud.Station is not { Plan: { Base:true } } receiving || (uint)id>=Game.Sites.Count ||
                Game.Sites[id]!=receiving || receiving==Game.Sites[0]) { Notify(BattleOrder.Stale); return; }
            Result(Order(BattleOrder.AddSupplyTruck(receiving)),$"Truck ordered to keep {receiving.Name} supplied"+
                (receiving.Priority==Urgency.Paused ? " · It waits until the road is resumed" : ""));
        }

        void HireRunner()
        {
            if (hud.Outpost is Site runnerPost)
                Result(Order(new(Request.HireRunner){Site=runnerPost}),$"Runner hired at {runnerPost.Name}");
        }

        void PostTeam(Action action,int id)
        {
            var request=(Role)id;
            var ring=hud.Outpost;
            if (ring==null)
            {
                if (hud.WatchJob==null && (Mode!=Tool.Build || !Plan.Ring)) return;
                var shown=hud.DisplayedWatch;
                var teams=action==Action.WatchPreset ? shown : PostRoster.Empty.With(request,true);
                bool add=action==Action.PostTeam && !shown.Has(request);
                Receipt watchOrder;
                var after=hud.WatchJob?.Watch.With(teams,add);
                if (hud.WatchJob!=null)
                    watchOrder=Order(new(Request.Watch,flag:add){Ticket=hud.WatchJob.Ticket,Watch=teams});
                else
                {
                    var chosen=Watch.With(teams,add);
                    watchOrder=new Receipt { Error=Game.WatchError(chosen) };
                    if (watchOrder.Ok) Watch=chosen;
                }
                Result(watchOrder,Skirmish.WatchSummary(after ?? Watch,Game.Own.Faction));
                return;
            }
            if (!Game.Own.Offers(request)) return;
            bool enable=!hud.DisplayedWatch.Has(request);
            Result(Order(new(Request.PostTeam,value:(int)request,flag:enable){Site=ring}),enable ?
                $"{Profile.Roster[id].NameFor(Game.Own.Faction)} requested for {ring.Name}" : $"{Profile.Roster[id].NameFor(Game.Own.Faction)} request cancelled at {ring.Name}");
        }

        void Recruit(int id,bool mounted=false)
        {
            var model=Profile.Orders[id];
            var role=model.Family;
            if (!Game.Own.Offers(model)) return;
            var (pad,coming)=model.Helicopter ? Game.PadFor(Game.Own) : default;
            // Nowhere to land yet: one more click, on the ground, orders both.
            if (model.Helicopter && pad==null && coming==null) { BeginBuild(Works.Helipad,craft:model); return; }
            var muster=model.Helicopter ? pad :
                hud.Station ?? (hud.Keys ? hud.DisplayedMuster : null) ?? Game.Own.Depot;
            var buy=BattleOrder.Recruit(model,muster,mounted:mounted);
            var post=buy.Site;
            string route=post?.Plan.Pad==true ? post.Name : post!=null ? $"{post.Parent?.Name} to {post.Name}" : Game.DepotName;
            var recruit=Order(buy);
            hud.Answer(mounted?Action.BuyMounted:Action.Buy,id,recruit.Ok);
            Result(recruit,hud.Keys ? null : coming!=null ? $"{model.OrderName(Game.Own.Faction)} ordered · {Production.WaitsForPad}" :
                $"{model.OrderName(Game.Own.Faction,mounted)} queued at {route} · {TimeLabel.Seconds(Skirmish.Duration(role))}");
        }

        void UndoPoint()
        {
            if (Mode!=Tool.Build || BuildPending || !UndoCorner(corners,Dragging)) return;
            ReleasePointer();
            keys.Offer(KeySound.Close);
            Message=null;
        }

        void ChooseShape(int id)
        {
            Shape=(TrenchShape)id;
            DiggingIn=false;
            Message=null;
        }

        void ToggleRally()
        {
            if (Game.HasRally)
            {
                var clear=Order(new(Request.ClearRally));
                if (clear.Ok) Cancel();
                Result(clear,"Rally point cleared. New units will wait at "+Game.DepotName);
            }
            else BeginTool(Tool.Rally);
        }

        void Hold(int id)
        {
            if (hud.SupplyOpen) { hud.RouteAction(Action.Halt,id); return; }
            OrderBatch holds=null;
            Vector2? point=null;
            string failure=null;
            foreach (var g in Selection)
            {
                var answer=Order(new(Request.Hold,g),ref holds);
                if (answer.Error!=null) failure??=answer.Error;
                else if ((answer.Pending || answer.Ok) && g.ReportedAt>=0) point??=UnitPoint(g);
            }
            if (point.HasValue) Mark(point.Value);
            if (holds!=null) AwaitBatch(holds,Selection.Count,null,"order");
            Cancel();
            if (holds==null && !point.HasValue && failure!=null) Notify(failure);
        }

        void SelectAll()
        {
            Cancel();
            ++selectionRevision;
            Selection.Clear();
            SelectedPerson = -1;
            foreach (var g in Game.OwnDesk.Units)
                if (Game.CanOrder(g) && !g.Busy && !g.Posted && !g.Reserved) Selection.Add(g);
            if (First==null) Notify("No mobile units free · Select one to change its orders");
        }

        void FrameSelection()
        {
            if (LocateDrone()) return;
            Jump();
            if (First!=null) Rig.FrameSelection(Selection,Selection.Count>1 || SelectedAssault!=null ? hud.WideView : hud.CommandView,SelectedAssault?.Entry);
            else if (openingRoute is { } route) Rig.FrameRoute(route.start,route.end,hud.WideView,Town.SearchRadius*.75f);
            else Rig.FrameRoute(Game.Own.Yard,Game.Foe.Yard,hud.WideView,ControlHistory.YardReach);
        }

        // A solo battle that still runs and has something to lose. LAN players vote or leave.
        internal bool CanGiveUp => Game!=null && Game.Winner==0 && !Lan.Active && !Training.Active &&
            !Game.Rules.Contest.Sandbox && !Game.Own.Beaten;

        // Asked once, like leaving. The order lies in the recording, and the battle ends through the usual report.
        void GiveUp()
        {
            if (Menu!=Panel.GiveUp) { Push(Panel.GiveUp); return; }
            SetRoot(Panel.Field);
            Order(new BattleOrder(Request.Concede) { Side=Game.Viewer });
        }

        void StartAgain()
        {
            if (Lan.Active) { EndLan(); return; }
            if (WarBattle && Game.Winner==0) { Load(War.PrepareNextRules(),Panel.Field,opening:warOpening); return; }
            Load(Menu==Panel.Report && !Training.Active ? SoloMatch(Game.Rules) : Game.Rules,Panel.Field,train:Training.Active,
                opening:warOpening is { Solo:true } ? warOpening : null);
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
            if (!bind && hud.Keys && k[Key.Digit0].wasPressedThisFrame) hud.Press(9);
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
                if (!LeftField(g) && Game.CanDirect(g) && !members.Contains(g)) members.Add(g);
            string label=$"Group {slot+1}";
            if (members.Count==0)
            {
                controlGroups[slot]=null;
                Notify(append ? $"{label} empty" : $"{label} cleared");
            }
            else
            {
                Notify(members.Count==1 ? $"{label} · {members[0].Call}" : $"{label} · {members.Count} units");
                int count=members.Count;
                messageValid=()=>controlGroups[slot]==members && members.Count==count && !members.Exists(static g=>LeftField(g));
                keys.Offer(KeySound.Bind);
            }
        }

        internal int GroupSize(int slot)
        {
            int size=0;
            if (controlGroups[slot] is { } members)
                foreach (var g in members) if (!LeftField(g)) ++size;
            return size;
        }

        // The group that is selected, nobody missing and nobody besides, or -1.
        internal int SelectedGroup
        {
            get
            {
                for (int i=0;i<controlGroups.Length;i++)
                    if (GroupSize(i) is >0 and var size && size==Selection.Count && Selection.TrueForAll(controlGroups[i].Contains)) return i;
                return -1;
            }
        }

        internal int FreeGroup
        {
            get
            {
                for (int i=0;i<controlGroups.Length;i++) if (GroupSize(i)==0) return i;
                return -1;
            }
        }

        // One button for both: several units become the next free group, and a group that is selected is dissolved.
        internal void KeepGroup()
        {
            int slot=SelectedGroup;
            lastGroup=-1;
            if (slot<0) { if (FreeGroup is >=0 and var free) BindGroup(free,append:false); return; }
            controlGroups[slot]=null;
            Notify($"Group {slot+1} cleared");
        }

        bool RecallGroup(int slot,bool twice)
        {
            var members=controlGroups[slot];
            // A lost group must not silently redirect the next order to the numbered squad.
            if (members==null) return false;
            members.RemoveAll(LeftField);
            recalled.Clear();
            foreach (var g in members) if (Game.CanDirect(g)) recalled.Add(g);
            if (recalled.Count==0)
            {
                BeginSelection(false);
                Notify($"Group {slot+1} · No units ready");
                return true;
            }
            if (twice && Selection.SequenceEqual(recalled)) Act(Action.Frame);
            else
            {
                BeginSelection(false);
                Selection.AddRange(recalled);
                keys.Offer(KeySound.Recall);
                lastGroup=slot;
                lastGroupAt=FilmTime.Now;
            }
            Debug.Assert(!Following && Selection.SequenceEqual(recalled));
            return true;
        }

        internal bool NumberSelects(Group g) => !Watching && !InAir && !hud.SupplyOpen && !hud.Keys &&
            g.Number is { Length:1 } && g.Number[0] is >= '1' and <= '9' &&
            controlGroups[g.Number[0]-'1']==null && g.Party<0 && !g.Archived(Game.Ticks);

        internal void SelectNumber(int slot)
        {
            bool twice=lastGroup==slot && FilmTime.Now-lastGroupAt<Prefs.DoubleClick.Value*.001f;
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

        // Nobody is left who could take an order. Its picture stays in the list a while longer.
        bool Gone(Group g) => g.Safe || g.Archived(Game.Ticks) || g.LostAt>=0 && !g.Commandable;

        void RefreshSelection()
        {
            int revision=selectionRevision;
            for (int i=Selection.Count-1;i>=0;i--)
            {
                var group=Selection[i];
                if (!Gone(group)) continue;
                ++selectionRevision;
                if (Aiming) ReleasePointer();
                if (i==0) SelectedPerson=-1;
                Selection.RemoveAt(i);
            }
            if (revision!=selectionRevision) ValidateOrderTool();
        }

        void BeginSelection(bool additive)
        {
            ++selectionRevision;
            if (Aiming) ReleasePointer();
            House=null;
            firstInside=null;
            if (following) BeginNavigation(keepMap:true);
            SelectedPerson = -1;
            if (!additive) Selection.Clear();
        }

        void Choose(Group g, bool additive)
        {
            BeginSelection(additive);
            if (g == null || g.ReportedAt < 0 || Gone(g)) return;
            if (!Selection.Remove(g)) Selection.Add(g);
            SelectSound();
        }

        // A click on a unit in the field picks it, Shift toggles it, and a
        // second click soon after picks everyone in the same house, or every unit of that kind in view.
        void Click(Group g, bool shift)
        {
            float now = FilmTime.Now;
            // The first click opens the roof and moves the signs, so the second can meet another squad of the same house.
            bool twice = !shift && g.Riding==null && (g == lastClicked || g.Garrison>=0 && g.Garrison==lastClicked?.Garrison) &&
                now-lastClickAt < Prefs.DoubleClick.Value*.001f;
            if (twice) ChooseMore(g);
            else Choose(g, shift);
            // Ending Follow releases the old gesture during Choose. Only a fresh plain tap starts a pair.
            lastClicked = !shift && !twice && First==g ? g : null;
            lastClickAt = now;
        }

        void ChooseMore(Group picked)
        {
            if (picked.Garrison>=0) FindInside(picked.Garrison);
            if (picked.Garrison<0 || inside.Count<2) { SelectKind(picked); return; }
            BeginSelection(additive:false);
            Selection.AddRange(inside);
            SelectSound();
        }

        // A click on a house is for the men in it: the squad that was hit or the first, then one after the other. Behind the
        // last of them comes the house itself.
        readonly List<Group> inside=new();
        Group firstInside;
        internal int SquadsInside => inside.Count;
        // The man at the window, or the outline of one behind the wall.
        internal Group PointedInside => Hovered ?? now.Pick.behind;

        void FindInside(int house)
        {
            inside.Clear();
            foreach (var g in Game.OwnDesk.Units) if (g.Garrison==house && Game.CanOrder(g)) inside.Add(g);
        }

        internal Group NextInside(Structure house,Group hit=null)
        {
            FindInside(house.Id);
            if (inside.Count==0) return null;
            int at=Selection.Count==1 ? inside.IndexOf(First) : -1;
            // The man under the pointer is meant, unless the round of clicks began with his squad. Then it goes on.
            if (inside.Contains(hit) && (at<0 || hit!=First && hit!=firstInside)) return hit;
            if (at<0) return Selection.Count==inside.Count && inside.TrueForAll(Selection.Contains) ? null : inside[0];
            var next=inside[(at+1)%inside.Count];
            return next==(inside.Contains(firstInside) ? firstInside : First) ? null : next;
        }

        bool ClickInside(Structure house,bool shift,Group hit=null)
        {
            float now=FilmTime.Now;
            var next=NextInside(house,hit);
            if (inside.Count==0) return false;
            if (shift)
            {
                // Each click adds one more, the man under the pointer first. With everyone taken it lets his squad go again.
                bool his=inside.Contains(hit);
                next=his && !Selection.Contains(hit) ? hit : inside.Find(g=>!Selection.Contains(g)) ?? (his ? hit : null);
                if (next!=null) Choose(next,additive:true);
                return true;
            }
            if (lastClicked?.Garrison==house.Id && now-lastClickAt<Prefs.DoubleClick.Value*.001f)
            {
                if (hit!=null || inside.Count>1) ChooseMore(lastClicked);
                lastClicked=null;
                return true;
            }
            if (next==null) return false;
            var first=inside.Contains(firstInside) ? firstInside : Selection.Count==1 && inside.Contains(First) ? First : next;
            Choose(next,additive:false);
            (firstInside,lastClicked,lastClickAt)=(first,next,now);
            return true;
        }

        void SelectKind(Group picked)
        {
            ++selectionRevision;
            SelectedPerson = -1;
            Selection.Clear();
            if (picked.ReportedAt >= 0 && !picked.Safe) Selection.Add(picked);
            for (int i = 0; i < View.VisibleGroups; ++i)
            {
                var g = Game.OwnGroups[i];
                if (g == picked || g.Role != picked.Role || g.Stats.Unarmed != picked.Stats.Unarmed || !Game.CanOrder(g)) continue;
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

        // Guns shell the place where the enemy stands. Everyone else aims at the enemy.
        void ForceTarget(VisibleEnemy enemy,bool advance=false)
        {
            var at=enemy.Motion.Position;
            var guns=Selection.FindAll(g=>Shells(g,at));
            var others=guns.Count==0 ? Selection : Selection.FindAll(g=>!guns.Contains(g));
            // A right click means the enemy. Shelling our own people beside them takes the button.
            bool tooNear=advance && MissionDanger(at);
            if (others.Count==0)
            {
                if (tooNear) Result($"Friendlies nearby. Press {BattleKeys.Caption(Action.AimMission)} to fire anyway",null,priority:true);
                else FireMission(at,false);
                return;
            }
            if (!tooNear) foreach (var g in guns) Order(new(Request.Mission,g){Point=at});
            var order=Order(new(Request.ForceTarget,value:enemy.Key,flag:advance){Teams=others});
            Given(order,at,"Target · "+hud.TargetName(enemy)+order.Detail,priority:true);
        }

        // Everyone who can keeps firing at a spot or a house, and goes closer first where it is out of reach.
        void FireAt(Vector2 point)
        {
            bool danger=MissionDanger(point);
            var (sent,refused,reply)=Each(g=>Shells(g,point) ? new(Request.Mission,g){Point=point} : Covers(g) ? new(Request.Field,g,(int)FieldOp.SuppressArea)
                { Point=point, Ticket=Game.FieldTicket(g,FieldOp.SuppressArea,point) } : null,"order",Selection.Count);
            if (reply==null && sent==0) { Result(refused ?? "Select infantry, gunners or an armed vehicle",null); return; }
            Cancel();
            Mark(point);
            if (reply==null) Result(null,(refused==null ? "" : $"{sent} of {Selection.Count} units · ")+"Firing at "+Game.Location(point)+
                (refused==null ? "" : " · "+refused)+(danger ? " · Friendlies nearby" : ""),priority:danger || refused!=null);
        }

        bool Covers(Group g) => Game.OffersField(g,FieldOp.SuppressArea);
        bool Shells(Group g,Vector2 at) => MissionCrew(g) && Game.MissionError(g,at)==null;

        // Why nobody in the selection would take that order.
        internal string FireRefusal(Vector2 point)
        {
            string refused="Click an enemy to fire at";
            foreach (var g in Selection)
            {
                if (Shells(g,point)) return null;
                if (!Covers(g)) continue;
                if (Game.FieldOrder(g,FieldOp.SuppressArea,point,false) is not string error) return null;
                refused=error;
            }
            return refused;
        }

        void FireDiscipline(bool toggle)
        {
            if (!Selection.Exists(Game.CanControlFire)) { Result("Select an armed unit",null); return; }
            if (Mode!=Tool.Select || Aiming || Dragging) Cancel();
            var order=Order(new(toggle ? Request.HoldFire : Request.FireAtWill,flag:toggle){Teams=Selection});
            if (order.Pending) return;
            Result(order.Error,Receipt.FireState(order.HoldingFire)+order.Detail);
        }

        void SelectBox(bool additive)
        {
            ++selectionRevision;
            SelectedPerson = -1;
            if (!additive) Selection.Clear();
            Rect rect = Rect.MinMaxRect(Mathf.Min(Pointer.x, DragStart.x), Mathf.Min(Pointer.y, DragStart.y),
                Mathf.Max(Pointer.x, DragStart.x), Mathf.Max(Pointer.y, DragStart.y));
            Frame.Each((play:this,rect,additive),View.VisibleGroups,static (x,i) =>
            {
                var (play,rect,additive)=x;
                var g = play.Game.OwnGroups[i];
                if (!play.Game.CanOrder(g) || additive && play.Selection.Contains(g)) return;
                if (play.hud.CounterOverlaps(g.Id,rect) || play.hud.CoversInside(g,rect))
                {
                    play.Selection.Add(g);
                    return;
                }
                for (int m = 0; m < g.Reports.Length; ++m)
                {
                    if (!g.Reports[m].OnField || !play.View.InBox(play,g,m,rect)) continue;
                    play.Selection.Add(g);
                    break;
                }
            },static (x,i) => Frame.Of(x.play.Game.OwnGroups[i]));
            if (First != null) SelectSound();
        }

        void Mark(Vector2 point)
        {
            keys.Offer(KeySound.Mark);
            Marker = point;
            Pulse = .84f;
        }

        internal Structure StructureUnder(Vector2 screen) => View.Pick(this,screen,actors:false).house;

        internal static Structure StructureUnder(Battlefield map,Ray ray,Vector3 end,out float depth)
        {
            var hit=ShotPath.Pick(map,ray.origin,end);
            depth=hit.Blocked ? Vector3.Dot(hit.Point-ray.origin,ray.direction) : float.PositiveInfinity;
            return hit.Wall is { Holdable:true } ? hit.Wall : null;
        }

        bool AnyInfantry(bool combat)
        {
            foreach (var g in Selection)
                if (combat ? g.Stats.CanCapture && Game.CanOrder(g) : g.Stats.Human && Game.CanDirect(g)) return true;
            return false;
        }

        internal Assignment HouseWork(Structure house)
        {
            foreach (var job in Game.WorksInProgress) if (job.Building==house) return job;
            return null;
        }

        bool ShowHouse(Structure house)
        {
            if (!house.Holdable) return false;
            if (house.Service is { Type:Works.Clinic or Works.Outpost, Lost:false } site && site.Side==Game.Viewer)
                Act(site.Plan.Medical ? Action.Care : Action.Outpost,Game.Sites.IndexOf(site));
            else OpenHouse(house);
            return true;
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
            // A held drag already chose ordinary trench positions at the press.
            if (!aimTrench && House==null && HasInfantry)
            {
                var terrain=Game.Map.RefugeTerrain;
                if (trenchProbe.point!=point || trenchProbe.terrain!=terrain)
                    trenchProbe=(point,terrain,Game.TrenchAt(point));
                if (PreviewAssault(trenchProbe.target) is { } plan)
                {
                    TrenchAttack=plan;
                    TrenchNeeded=0;
                    TrenchPlaces.Clear();
                    trenchSelection.Clear();
                    return;
                }
            }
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
            if (TrenchAttack!=null) { Attack(TrenchAttack); return; }
            if (!TrenchFits)
            {
                Result(TrenchPlaces.Count==0 ? "No free positions within reach" :
                    $"Only {TrenchPlaces.Count} of {TrenchNeeded} places free · Make the trench longer or send fewer soldiers",null);
                return;
            }
            int reserve=Game.InfantryCount(Selection)-TrenchNeeded;
            Given(Order(new(Request.Occupy,flag:run){Teams=Selection,Path=TrenchPlaces,Heading=heading}),TrenchPlaces[0],
                $"Occupy trench · {TrenchNeeded} infantry"+(reserve>0 ? $", {reserve} in reserve" : "")+(run ? " · Run" : ""));
        }

        // A mixed selection keeps its entry order. Only offer exit for troops already inside.
        internal int HeldSelection(Structure house)
        {
            int count=0;
            foreach (var g in Selection)
            {
                if (!g.Stats.Human || !Game.CanDirect(g)) continue;
                if (g.Garrison!=house.Id) return 0;
                int before=count;
                foreach (ref readonly var report in g.Reports)
                    if (report.Building==house.Id) count++;
                if (before==count) return 0;
            }
            return count;
        }

        readonly AssaultPlan attackPreview=new();
        int attackRevision;
        bool canAttack;

        // Each supporting unit can change its report without the first squad changing.
        internal AssaultPlan PreviewAssault(IStrongpoint target)
        {
            if (target==null || target is Structure { Holdable:false } || First==null || !HasInfantry) return null;
            int revision=System.HashCode.Combine(selectionRevision,Game.OwnDesk.Contacts.Count);
            foreach (var unit in Selection) revision=System.HashCode.Combine(revision,Game.PlacesRevision(unit));
            if (attackPreview.Target?.Center!=target.Center || attackPreview.House!=(target as Structure) || attackRevision!=revision)
            {
                canAttack=Game.PlanAssault(Selection,target,attackPreview);
                attackRevision=revision;
                Debug.Assert(!canAttack || attackPreview.Runners!=null && attackPreview.Target==target);
            }
            return canAttack ? attackPreview : null;
        }

        void Attack(AssaultPlan plan) => Given(Order(BattleOrder.Attack(Selection,plan.Target)),plan.Entry,
            plan.House==null ? "Attack trench" : "Attack "+plan.House.Name);

        internal AssaultPlan SelectedAssault
        {
            get
            {
                foreach (var unit in Selection)
                    if (unit.Assault is { } plan && plan.Runners.Issued==plan.Serial) return plan;
                return null;
            }
        }

        void StopAssault(AssaultPlan plan)
        {
            OrderBatch stops=null;
            // A new order can take a support out between simulation reviews.
            // Send the runners last, since their Hold ends the whole plan.
            string error=null;
            foreach (var support in plan.Supports.ToArray())
                if (support.Unit.Assault==plan && support.Unit.Issued==support.Serial)
                {
                    var result=Order(new(Request.Hold,support.Unit),ref stops);
                    error??=result.Error;
                }
            var runners=Order(new(Request.Hold,plan.Runners),ref stops);
            Cancel();
            if (stops!=null) { AwaitBatch(stops,stops.Remaining,runners.Error ?? error,"order"); return; }
            Result(runners.Error ?? error,"Attack stopped");
        }

        (Structure house,int selection,int tick) garrisonKey;
        List<BattleOrder> garrisonPlan;
        int outsideHouse;

        internal IReadOnlyList<BattleOrder> GarrisonOrders(Structure house,out int outside)
        {
            var key=(house,selectionRevision,Game.Ticks);
            if (garrisonKey!=key)
            {
                garrisonPlan=Game.PlanGarrison(Selection,house,out outsideHouse);
                garrisonKey=key;
            }
            outside=outsideHouse;
            return garrisonPlan;
        }

        // Only an explicit fortify order spends supplies.
        public void Occupy(Structure b, bool fortify = false, Vector2 toward = default)
        {
            if (fortify)
            {
                bool roof=b.Nest && b.Integrity>=1;
                var request=roof ? new BattleOrder(Request.Convert,value:(int)Works.Bunker) : new BattleOrder(Request.Fortify);
                request.House=b;
                request.Teams=!roof && HandCrew(Works.Fortify) is Group crew ? new List<Group>{crew} : SelectedExcavator;
                Given(Order(request),b.Door,roof ? $"Upgrade to bunker · {Blueprint.Of(Works.Bunker).ConversionCost} supplies" :
                    $"{(b.Nest ? "Repair" : b.Damaged ? "Repair and fortify" : "Fortify")} {b.Name} · {Structure.Price} supplies");
                return;
            }
            if (First == null) { Notify(b.Name+" · Select infantry to hold it"); return; }
            if (PreviewAssault(b) is { } plan) { Attack(plan); return; }
            OrderBatch garrison=null;
            var orders=GarrisonOrders(b,out int outside);
            garrisonKey=default;
            int sent=0;
            string failure=orders.Count<Selection.Count ? "No available position" : null;
            bool spread=false;
            foreach (var order in orders)
            {
                var one=order;
                if (one.Kind==Request.Garrison) one.Heading=toward;
                var receipt=Order(one,ref garrison);
                if (!receipt.Ok) { failure??=receipt.Error; continue; }
                spread|=order.House!=null && order.House!=b;
                ++sent;
            }
            if (sent>0) Mark(b.Door);
            if (garrison!=null) { AwaitBatch(garrison,Selection.Count,failure,"order"); return; }
            if (failure!=null) { Result($"{sent} of {Selection.Count} orders · {failure}",null); return; }
            Result(null,(sent==1 ? First.Call : sent+" units")+(HasInfantry ? " to hold " : " to the door of ")+b.Name+
                (spread ? " and nearby houses" : "")+(outside>0 ? $" · {outside} in cover outside" : ""));
        }

        static Vector2 UnitPoint(Group unit) => (unit.Riding ?? unit).Position;

        // How high over the ground the machine flies that the camera goes to.
        internal static float UnitRise(Group unit) => (unit.Riding ?? unit) is { HasReports:true, Stats:{ Helicopter:true } } craft ? craft.Reports[0].FlightHeight : 0;

        // Buttons in the panels carry the same orders as the signs on the field. Those of the own side are no targets.
        Vector2? MissionShortcut((Action action,int value) hit,bool fieldLabel) => OrderRow.Of(hit.action).Sign?.Invoke(this,hit.value) switch
        {
            Town town=>town.Center,
            Structure house=>house.Center,
            Site site when hit.action==Action.Enemy || fieldLabel || hud.OverChart(Pointer)=>site.Position,
            Group unit when fieldLabel || hud.OverChart(Pointer)=>UnitPoint(unit),
            Assignment work when fieldLabel=>work.Focus,
            _=>hit.action is Action.Ground or Action.Map ? MissionPoint : null
        };

        void FireMission(Vector2 at,bool smoke)
        {
            OrderBatch missions=null;
            bool danger=false;
            int selected=0, sent=0;
            string error=null, unit=null;
            foreach (var g in Selection)
            {
                if (!MissionCrew(g)) continue;
                ++selected;
                // A mixed selection must never substitute explosives for smoke.
                if (smoke && !g.Stats.CanScreen) { error??=NoSmoke; continue; }
                var receipt=Order(new(Request.Mission,g,flag:smoke){Point=at},ref missions);
                if (!receipt.Ok) { error=receipt.Error; continue; }
                if (!smoke && !danger) danger=Game.MissionDanger(g,at);
                ++sent;
                unit??=g.Call;
            }
            if (sent==0) { Result(error,null); return; }
            if (missions!=null)
            {
                AwaitBatch(missions,selected,error,"fire mission");
                if (Mode==Tool.AimMission) AwaitTarget(missions,at);
                else Mark(at);
                return;
            }
            Mark(at);
            if (Mode==Tool.AimMission) Cancel();
            string who=sent<selected ? $"{sent} of {selected} units" : sent==1 ? unit : sent+" units";
            Result(null,who+(smoke ? " · Smoke · " : " · Fire mission · ")+Game.Location(at)+
                (danger ? " · Friendlies nearby" : ""),priority:danger);
        }

        bool SameMove(Vector2 at)
        {
            if (movePreview.Count!=Selection.Count || MovePreviewAt!=at) return false;
            for (int i=0;i<Selection.Count;i++) if (movePreview[i].Unit!=Selection[i]) return false;
            return true;
        }

        // Where the first of the selection would go by letting go, or by a click here. Null where that isn't one move to one place.
        internal Vector2? MoveSlot
        {
            get
            {
                if (Mode!=Tool.Select || CallsOff || Aiming && (aimTrench || dropCarrier!=null || HeldHouse!=null || townPlans.Count>0)) return null;
                if (Aiming)
                    foreach (var place in movePreview)
                        if (place.Unit==First) return place.Refusal==null && place.Ride==null ? place.Point : null;
                if (Selection.Count!=1 || Aiming && townSign) return null;
                var at=Game.MoveGoal(Aiming ? AimPoint : WorldMouse);
                return Game.MoveError(First.Stats,at)==null ? at : null;
            }
        }

        // Some of the rides in the preview still wait for a road to be worked out.
        bool ridesOpen;
        bool ChangedAim => (AimHeading==default)!=(sampledHeading==default) ||
            AimHeading!=default && (WorldMouse-sampledPointer).sqrMagnitude>=.25f;

        readonly Dictionary<Group,Vector2> arrivalPosts=new();
        int assignedBlocks;

        void PreviewMove(Vector2 point,Vector2 arrival,Town town=null,Site site=null,bool outer=false,bool run=false,int roads=int.MaxValue)
        {
            arrivalPosts.Clear();
            bool divide=town!=null && Game.Rules.Mode!=BattleMode.Holdout;
            assignedBlocks=divide ? town.AssignedBlocks(Game.OwnGroups,Game.Ticks,Selection) : 0;
            if (divide || site!=null)
            {
                var intel=divide ? View.Observe(town) : default;
                foreach (var unit in Selection)
                {
                    if (!unit.Ready || unit.Disabled || unit.Party>=0) continue;
                    int block=divide && (unit.Stats.Human || Town.Holds(unit,Game.Ticks)) ? town.Approach(unit,assignedBlocks,intel) : -1;
                    if (block>=0)
                    {
                        arrivalPosts[unit]=Game.StreetPost(unit,town,block,outer);
                        assignedBlocks=town.Reservations(assignedBlocks) | (1<<block);
                    }
                    else if (site!=null && (unit.Stats.Human || Game.Evacuating(unit)))
                        arrivalPosts[unit]=Game.YardApproach(unit,site);
                }
            }
            MovePreviewAt=point;
            float wing=Aiming && arrival!=default && !townSign && HasCombatInfantry ? (WorldMouse-aimGround).magnitude : 0;
            MoveFront=Game.MovePlaces(Selection,point,arrival,movePreview,wing:wing,posts:arrivalPosts);
            lentRides.Clear();
            ridesOpen=!run && site==null && HasInfantry && !Game.PlanRides(movePreview,roads,Lending);
            MoveSentAt=float.NegativeInfinity;
            sampledPointer=WorldMouse;
            sampledHeading=arrival;
        }


        internal Town TownAt(Vector2 at)
        {
            foreach (var town in Game.Towns) if (town.Contains(at)) return town;
            return null;
        }

        // How many units a town takes, when the selection and those already there or on their way are fewer. Otherwise zero.
        internal int UnitsShort(Town town)
        {
            if (!Game.Rules.Towns || town==null || town.Owner==ViewerAlliance) return 0;
            var intel=View.Observe(town);
            int need=intel.Required(ViewerAlliance), sent=0, blocks=0, manned=0;
            foreach (var g in Game.OwnGroups)
            {
                if (g.Riding!=null || !Town.Holds(g,Game.Ticks)) continue;
                if (Selection.Contains(g)) ++sent;
                else if (Training.Street(g,town) is >=0 and var block) blocks|=1<<block;
            }
            for (int i=0;i<Town.BlockCount;i++)
                if ((blocks & (1<<i))!=0 || Game.Rules.Pairs && intel.Block(i)?.Scoring==ViewerAlliance) ++manned;
            return sent>0 && sent+manned<need ? need : 0;
        }

        internal string GuardHint => Selection.Exists(g=>g.Seats>0 && Game.SeatsUsed(g)>0)
            ? "Unload the infantry first. They take the ground." : "Send armed units to take ground.";

        public void Issue(Vector2 destination,bool run=false,Vector2 arrival=default,Town town=null,Site site=null,bool outer=false)
        {
            if (First == null) { Notify("Select a unit first"); return; }
            destination = Game.Map.Size.Clamp(destination);
            int runners=0;
            bool guardSent=false;
            bool pickup=town!=null && Game.Rules.Mode==BattleMode.Holdout;
            bool seize=site!=null && (site.Side==Game.Viewer ? site.Lost : Game.Relative(site.Side)<0 && !Game.Protected(site));
            bool grouped=Selection.Count>1, foot=Selection.Exists(static g=>g.Stats.Human);
            if (!grouped && town==null && First.Stats.Helicopter)
            {
                destination=Game.Helicopters.FlightGoal(First,Game.MoveGoal(destination),out var pad);
                site=pad ?? site;
            }
            bool ground=grouped && town==null && site==null;
            bool planned=grouped || town!=null || site!=null && (First.Stats.Human || Game.Evacuating(First));
            // A squad on its own is planned too, in case a truck standing idle would get it there sooner.
            bool lone=!planned && !run && First.Stats.Human && site==null && Lending!=null;
            if ((planned || lone) && (!Aiming || !SameMove(destination) || ChangedAim))
                PreviewMove(destination,arrival,town,site,outer,run);
            else if ((planned || lone) && ridesOpen) ridesOpen=!Game.PlanRides(movePreview,int.MaxValue,Lending);
            if (lone && !(planned=movePreview.Count==1 && movePreview[0].Ride!=null)) movePreview.Clear();
            OrderBatch moves=null;
            string failure=null;
            // Book every seat before any driver leaves, even if the carrier was selected first.
            int riding=0;
            if (planned)
                foreach (var post in movePreview)
                {
                    if (post.Ride==null) continue;
                    if (!Order(post.TravelOrder(movePreview,MoveFront,false),ref moves).Ok)
                    {
                        post.Ride=null; // Seats changed while aiming. Walk to the same post instead.
                        continue;
                    }
                    ++riding;
                    guardSent|=Town.Holds(post.Unit,Game.Ticks);
                }
            // A carrier nobody picked is told where to let them out.
            if (planned && riding>0)
                foreach (var carrier in lentRides)
                {
                    var drop=carrier.TravelOrder(movePreview,MoveFront,false);
                    if (drop.Kind!=Request.DropOff) continue;
                    drop.Value=1;
                    if (Order(drop,ref moves).Ok) continue;
                    foreach (var post in movePreview)
                        if (post.Ride==carrier) { post.Ride=null; --riding; }
                }
            int sent=riding;
            for (int i = 0; i < Selection.Count; ++i)
            {
                var unit=Selection[i];
                var place=planned ? movePreview[i] : null;
                if (place?.Refusal!=null) { failure??=place.Refusal; continue; }
                if (place?.Ride!=null) continue;
                bool fast=run && (unit.Stats.Human || !foot);
                var order=planned ? place.TravelOrder(movePreview,MoveFront,fast) :
                    new BattleOrder(Request.Move,unit,flag:fast) { Point=destination, Heading=arrival };
                var receipt=Order(order,ref moves);
                if (!receipt.Ok) { failure??=receipt.Error; continue; }
                ++sent;
                guardSent|=Town.Holds(unit,Game.Ticks);
                if (run && unit.Stats.Human) ++runners;
            }
            if ((ground || lone && planned) && sent>0) MoveSentAt=FilmTime.Now;
            else if (planned) movePreview.Clear();
            if (sent>0) Mark(destination);
            bool needsGuard=(town!=null && !pickup && !Game.IsGate(town) && Game.Relative(town.Owner)!=1 || seize) && !guardSent;
            string done=null;
            if (sent==Selection.Count)
            {
                string detail=needsGuard ? " · "+GuardHint :
                    seize ? " · Takes the base" :
                    site!=null && Game.Evacuating(First) && site==Game.Company.Sites[0] ? " · Brings the group home" :
                    site!=null && Game.Relative(site.Side)<0 ? " · HQ can't be taken in this mode" :
                    pickup && Game.Viewer==1 ? " · The truck and infantry have to stop inside" :
                    Game.IsGate(town) ? guardSent ? " · Holds the exit" : " · Send armed units" :
                    UnitsShort(town ?? TownAt(destination)) is >0 and var need ? $" · Needs {need} units" :
                    outer ? " · Along the outer streets" :
                    runners==0 ? run && !foot && !First.Stats.Helicopter ? " · In reverse" : "" : runners==sent ? " · Run" : " · Infantry runs";
                // One unit's place is named as in its own order, which can lie a few metres from the click.
                // A squad told to board has for its place where it waits, not where it was sent.
                string goal=town?.Name ?? site?.Name ?? (sent==1 && riding==0 && moves==null ? First.Place : null) ?? Game.Location(destination);
                if (riding>0) detail+=(riding==1 ? " · 1 squad rides" : $" · {riding} squads ride");
                done=(sent==1?First.Call:sent+" units")+" to "+goal+detail;
            }
            if (moves!=null)
            {
                AwaitBatch(moves,Selection.Count,failure,"move",done,needsGuard);
                Notify(needsGuard ? "Order sent to host · "+GuardHint : "Order sent to host",needsGuard);
                return;
            }
            if (done==null) Notify(sent==0 ?
                failure :
                $"{sent} of {Selection.Count} moves confirmed · "+(failure ?? "Send armed units to take ground"),needsGuard);
            else
            {
                Notify(done,needsGuard);
                if (!grouped && !needsGuard)
                {
                    var unit=First;
                    bool fighting=unit.UnderFire;
                    messageValid=()=>Selection.Count==1 && First==unit && (fighting || !unit.UnderFire);
                }
            }
            OrderSound(sent==Selection.Count);
        }
    }
}
