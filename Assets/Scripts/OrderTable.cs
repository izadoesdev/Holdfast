using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    [Flags] internal enum OrderTrait
    {
        None,
        Watching=1,       // also for somebody who only watches the battle
        AtStation=2,      // belongs to the open base or post, and waits for the host's answer about it
        ClosesHouse=8,    // one click closes the building's menu and gives the order
        InHouse=16,       // stands in the building's menu
        AnyTime=32,       // its key works whenever the field is open
        OnStrip=64,       // stands among the selection's orders and lights up there with its key
        KeepsHouse=128,   // can be clicked while the building's menu stays open
        LeftOnly=256,     // a right click on it gives the selection no order
        TakesLoad=512,    // a right click on it sends the selected supply truck there
        Holdable=1024,    // a right click on it moves the selection into the building
        FromAir=2048      // a click counts while looking through the aircraft's lens
    }

    public sealed partial class FieldGame
    {
        internal delegate void Rule(FieldGame play,Action action,int id);

        // One row for everything the player can press. The settings list the ones with a key in this order.
        internal sealed class OrderRow
        {
            internal readonly Action Action;
            internal readonly int Id;
            internal string Name,Short;
            // Its picture and the hover help, as far as they don't depend on the selection.
            internal string Icon,Help;
            internal int Group=-1;
            internal Key Key,Fixed; // Fixed works beside the chosen key and cannot be changed
            internal Action? Shares; // tools that are never offered together share a key, also after it is changed
            internal OrderTrait Traits;
            internal KeySound Sound=KeySound.Press;
            internal Panel? Page; // only while this page is open
            internal Func<FieldGame,int,bool> When;
            internal Func<FieldGame,int,string> Blocked; // why an order that is offered can't be given now
            internal Rule Does;
            // A key can be stricter than the button, and mean another order depending on the selection.
            internal Func<FieldGame,bool> KeyWhen;
            internal Func<FieldGame,(Action,int)> KeyGives;
            // What on the field it stands for, so that a right click on it means that place, and what a right click takes back.
            internal Func<FieldGame,int,object> Sign;
            internal Func<FieldGame,int,int> Refund;

            OrderRow(Action action,string name=null,int id=0) { Action=action; Name=name; Id=id; }
            internal bool Has(OrderTrait trait) => (Traits&trait)!=0;
            internal bool ForSelection => Group is 0 or 1;
            internal bool ForUnit => Sign==unit;
            internal bool Lights => ForSelection || Has(OnStrip);

            const OrderTrait Watching=OrderTrait.Watching, AtStation=OrderTrait.AtStation,
                ClosesHouse=OrderTrait.ClosesHouse, InHouse=OrderTrait.InHouse, AnyTime=OrderTrait.AnyTime, OnStrip=OrderTrait.OnStrip,
                KeepsHouse=OrderTrait.KeepsHouse, LeftOnly=OrderTrait.LeftOnly, TakesLoad=OrderTrait.TakesLoad, Holdable=OrderTrait.Holdable, FromAir=OrderTrait.FromAir;
            internal static readonly string[] Groups={"Orders","Infantry","Map","Field","Camera","Support & time"};
            internal const int Camera=4;

            static readonly Func<FieldGame,bool> selecting=g=>g.Mode==Tool.Select;
            static readonly Func<FieldGame,int,string> onFoot=(g,_)=>g.InfantryOnFoot ? null : "Select infantry on foot";
            static readonly Func<FieldGame,int,bool> calm=(g,_)=>g.CanVisit; // nothing is being aimed or dragged
            static readonly Func<FieldGame,int,object> unit=(g,id)=>(uint)id<g.Game.OwnGroups.Count ? g.Game.OwnGroups[id] : null,
                site=(g,id)=>g.Game.Sites[id], town=(g,id)=>g.Game.Towns[id], work=(g,id)=>g.Game.Own.WorkByTicket(id);

            static OrderRow Job(FieldOp op,string icon) => new(Action.FieldPick,Skirmish.FieldJob.Of(op).Name,(int)op) { Icon=icon, Help=Skirmish.FieldJob.Of(op).Help };
            static readonly Rule locateTown=(g,a,id)=>
            {
                if (a==Action.OverheardTown) g.VisitTown(a,id);
                else g.LocateTown(id);
            };

            static readonly OrderRow[] rows={
                new(Action.Halt,"Hold") { Group=0, Key=Key.X, KeyGives=g=>g.DroneUp && !g.hud.SupplyOpen ? (Action.Patrol,1) : (Action.Halt,0), Does=(g,_,id)=>g.Hold(id),
                    Icon="idle", Help="Stop and hold this position." },
                new(Action.Withdraw,"Retreat") { Group=0, Key=Key.R, KeyWhen=g=>!g.Rig.SpinLocked, KeyGives=g=>(Action.Withdraw,g.Flying ? 1 : 0), Traits=ClosesHouse,
                    Does=(g,_,id)=>{ if (id==1) g.ReturnHome(); else g.Retreat(); },
                    Icon="withdraw", Help="Pull back from the nearest enemy. Soldiers run." },
                new(Action.Land,"Land") { Group=0, KeyWhen=g=>g.Flying, When=(g,_)=>g.Flying, Does=(g,_,_)=>g.LandHere(),
                    Icon="land", Help="Click where it should land and wait." },
                new(Action.Fly,"Pick up",(int)FlightStep.PickUp) { Group=0, KeyWhen=g=>g.Flying, When=(g,_)=>g.Flying, Does=(g,_,id)=>g.BeginFlight((FlightStep)id),
                    Icon="board", Help="Click the squad to fetch." },
                new(Action.Fly,"Set down",(int)FlightStep.SetDown) { Group=0,
                    Icon="boarded", Help="Click where they get out: open ground, a roof or a house." },
                new(Action.Fly,"Next",(int)FlightStep.Next) { Group=0,
                    Icon="plus", Help="Click what it does after that." },
                new(Action.Fly,"Circle",(int)FlightStep.Circle) { Group=0,
                    Icon="patrol", Help="Click a place. It circles there and fires at what it finds until you send it elsewhere." },
                new(Action.ForceTarget,"Attack") { Group=0, Key=Key.F, KeyGives=g=>(g.MainAttack,0),
                    Blocked=(g,_)=>g.CanAim() ? null : "Select an armed unit", Does=(g,_,_)=>g.PickEnemy(),
                    Icon="aim", Help="Click an enemy, a house or the ground, and they keep firing at it." },
                new(Action.HoldFire,"Hold fire") { Group=0, Key=Key.C, KeyWhen=g=>g.Mode!=Tool.Build, Does=(g,_,_)=>g.FireDiscipline(true),
                    Icon="holdfire", Help="Don't fire. Orders to move still count." },
                new(Action.ClearFire,"Clear fire order") { Short="Clear", Group=0, Does=(g,_,_)=>g.FireDiscipline(false),
                    Icon="aim" },
                new(Action.FieldPick,Skirmish.FieldJob.Of(FieldOp.Smoke).Name,(int)FieldOp.Smoke) { Group=0, Key=Key.G, KeyGives=g=>g.SmokeKey, Traits=ClosesHouse,
                    Blocked=(g,id)=>g.FieldOrderBlock(id), Does=(g,_,id)=>g.PickFieldOrder((FieldOp)id),
                    Icon="smoke" },
                new(Action.FieldOffer) { Traits=ClosesHouse|LeftOnly, Does=(g,_,id)=>g.AcceptFieldOffer(id) },
                new(Action.Suppress,"Fast fire") { Group=0,
                    KeyWhen=g=>g.Game.SuppressionOrdered(g.Selection).HasValue, Traits=ClosesHouse, Does=(g,_,_)=>g.Suppress(),
                    Icon="spray" },
                Job(FieldOp.Jam,"radio"),
                Job(FieldOp.Illuminate,"flare"),
                Job(FieldOp.Recon,"eye"),
                Job(FieldOp.Phone,"phone"),
                Job(FieldOp.Capture,"capture"),
                Job(FieldOp.Recover,"tow"),
                Job(FieldOp.Repair,"wrench"),
                Job(FieldOp.Salvage,"salvage"),
                Job(FieldOp.Reinforce,"reinforce"),
                Job(FieldOp.ClearWorks,"passage"),
                Job(FieldOp.Bridge,"bridge"),
                Job(FieldOp.Demolish,"charge"),
                Job(FieldOp.Observation,"tower"),
                Job(FieldOp.Camouflage,"net"),
                Job(FieldOp.Roadblock,"roadblock"),
                Job(FieldOp.Alarm,"alarm"),
                Job(FieldOp.AP,"mine"),
                Job(FieldOp.AT,"tankmine"),
                Job(FieldOp.IED,"ied"),
                Job(FieldOp.Decoy,"decoy"),
                Job(FieldOp.Clear,"sweep"),
                Job(FieldOp.Trigger,"trigger"),
                new(Action.FieldOrders,"More") { Group=0, Key=Key.K, KeyWhen=g=>g.CanOpenFieldOrders, Traits=ClosesHouse,
                    When=(g,_)=>g.CanOpenFieldOrders, Does=(g,a,_)=>g.TogglePanel(a),
                    Icon="more", Help="More orders and what they cost." },

                new(Action.CyclePosture,"Change stance") { Group=1, Key=Key.V,
                    KeyWhen=g=>g.Mode==Tool.Select && !g.Dragging && g.PostureKey()!=(Action.Ground,0), KeyGives=g=>g.PostureKey(),
                    Icon="auto" },
                new(Action.Posture,"Auto",-1) { Group=1, Blocked=onFoot, Does=(g,_,id)=>g.SetPosture(id),
                    Icon="auto", Help="Each soldier chooses for themselves." },
                new(Action.Posture,"Stand",(int)Stance.Stand) { Group=1, Blocked=onFoot,
                    Icon="stand", Help="Walk upright. They are fastest that way, and easiest to see." },
                new(Action.Posture,"Crouch",(int)Stance.Crouch) { Group=1, Blocked=onFoot,
                    Icon="crouch", Help="Keep low and move slowly." },
                new(Action.Posture,"Prone",(int)Stance.Prone) { Group=1, Blocked=onFoot,
                    Icon="prone", Help="Lie flat and crawl. Slowest, and hardest to hit." },
                new(Action.Tempo,"Auto") { Group=1, Blocked=onFoot, Does=(g,_,id)=>g.SetTempo((Tempo)id),
                    Icon="auto", Help="They walk, and run where it is dangerous. Double or Shift right-click runs one move." },
                new(Action.Tempo,"Fast",(int)Tempo.Fast) { Group=1, Key=Key.P,
                    Icon="run", Help="They run wherever you send them. It tires them." },
                new(Action.Tempo,"Quiet",(int)Tempo.Quiet) { Group=1,
                    Icon="quiet", Help="They walk quietly and don't fire unless they have to." },
                new(Action.DigIn,"Dig in") { Group=1, Blocked=onFoot, Does=(g,a,id)=>g.DigIn(a,id),
                    Icon="hammer", Help="Click to dig a short trench or drag to draw one." },
                new(Action.OuterStreets,"Town edge") { Group=1, Blocked=onFoot, When=(g,_)=>g.Game.Rules.Towns, Does=(g,_,_)=>g.BeginTool(Tool.OuterStreets),
                    Icon="town", Help="Click a town. They hold its outer streets and stay out of the middle." },

                new(Action.Chart,"Map") { Group=2, Key=Key.M, Traits=Watching|ClosesHouse|AnyTime, Does=(g,a,_)=>g.TogglePanel(a) },
                new(Action.Traffic,"Log") { Group=2, Key=Key.L, Traits=ClosesHouse|AnyTime, Does=(g,_,_)=>g.ShowReports() },
                new(Action.Overview,"Whole map") { Group=2, Key=Key.Backquote, Traits=Watching|AnyTime, Does=(g,_,_)=>g.ShowWholeMap() },
                new(Action.LocateBase,"Go to HQ") { Group=2, Key=Key.H, Fixed=Key.Home, Traits=ClosesHouse|AnyTime|TakesLoad, Sign=site, Does=(g,a,id)=>g.LocateBase(a,id) },
                new(Action.Enemy,"Next enemy base") { Group=2, Key=Key.O, KeyGives=g=>(Action.Enemy,g.NextRival), Sign=(g,id)=>g.hud.EnemySite(id), Traits=Watching|AnyTime,
                    Does=(g,_,id)=>g.LocateEnemy(id) },
                new(Action.Frame,"Locate") { Group=2, Key=Key.J, Traits=AnyTime|OnStrip, Does=(g,_,_)=>g.FrameSelection(),
                    Icon="locate", Help="Move the camera to the selected units." },
                new(Action.Inspect,"Follow") { Group=2, Key=Key.I, Traits=ClosesHouse, Does=(g,a,id)=>g.ShowPerson(a,id),
                    Icon="follow", Help="The camera follows this vehicle." },
                new(Action.AirView,"Air support") { Group=2, Key=Key.Y, Traits=FromAir, Does=(g,_,_)=>g.ToggleAir() },
                new(Action.NextAlert,"Go to the last report") { Group=2, Key=Key.N, KeyWhen=g=>g.CanVisit, When=calm, Does=(g,_,_)=>g.VisitReport(0) },
                new(Action.NextWaiting,"Next waiting unit") { Group=2, Key=Key.Comma, KeyWhen=g=>g.CanVisit, When=calm, Does=(g,_,_)=>g.FindWaiting() },
                new(Action.ReturnView,"Back to where you were") { Group=2, Key=Key.Semicolon, KeyWhen=g=>g.CanVisit,
                    When=(g,_)=>g.CanVisit && g.CanReturn, Does=(g,_,_)=>g.ReturnToView() },
                new(Action.Point,"Point at a place") { Group=2, Key=Key.Quote, Traits=Watching|AnyTime, When=(g,_)=>g.Lan.CanPoint && !g.InAir, Does=(g,_,_)=>g.PointHere(),
                    Icon="locate", Help="Show your friends a place." },

                new(Action.Guide,"Field guide") { Group=3, Key=Key.Slash, Fixed=Key.F1, Traits=Watching, Does=(g,_,_)=>g.ShowGuide() },
                new(Action.TakeWheel,"Drive") { Group=3, Key=Key.U, KeyWhen=g=>g.CanDrive, When=(g,_)=>g.CanDrive || g.AtControls, Does=(g,a,_)=>g.TakeWheel(a),
                    Icon="wheel", Help="Drive and shoot yourself. The mouse aims. In an attack helicopter you fire and the pilot flies." },
                new(Action.Recruit,"Recruit") { Group=3, Key=Key.B, Traits=ClosesHouse, Does=(g,_,_)=>g.ShowOrders(2,FieldHud.SupportTab) },
                new(Action.Build,"Build") { Group=3, Key=Key.Z, Traits=ClosesHouse|AnyTime, Does=(g,_,_)=>g.ShowOrders(0,1) },
                new(Action.Blueprint,Siltline.Blueprint.Of(Works.ForwardBase).Name,(int)Works.ForwardBase) { Group=3, Traits=AnyTime|LeftOnly, Does=(g,_,id)=>g.BeginBuild((Works)id) },
                new(Action.Blueprint,Siltline.Blueprint.Of(Works.Clinic).Name,(int)Works.Clinic) { Group=3, Traits=AnyTime },
                new(Action.Rally,"Rally point") { Group=3, KeyWhen=g=>!g.hud.SupplyOpen, Traits=AnyTime, Does=(g,_,_)=>g.ToggleRally() },
                new(Action.All,"Select all mobile units") { Group=3, Key=Key.Tab, Does=(g,_,_)=>g.SelectAll() },
                new(Action.Trench,"Trench") { Group=3, Key=Key.T, Traits=AnyTime, Does=(g,_,_)=>g.BeginBuild(Works.Trench) },
                new(Action.ToggleHud,"Show or hide interface") { Group=3, Key=Key.F2, Traits=Watching, Does=(g,_,_)=>g.ToggleInterface() },

                new(Action.PanUp,"Pan up") { Group=Camera, Key=Key.W },
                new(Action.PanLeft,"Pan left") { Group=Camera, Key=Key.A },
                new(Action.PanDown,"Pan down") { Group=Camera, Key=Key.S },
                new(Action.PanRight,"Pan right") { Group=Camera, Key=Key.D },
                new(Action.TurnLeft,"Turn left") { Group=Camera, Key=Key.Q },
                new(Action.TurnRight,"Turn right") { Group=Camera, Key=Key.E },
                new(Action.ZoomIn,"Zoom in") { Group=Camera, Key=Key.Equals },
                new(Action.ZoomOut,"Zoom out") { Group=Camera, Key=Key.Minus },

                new(Action.CheckSight,"Show sight and weapon reach") { Group=5, Key=Key.LeftCtrl },
                new(Action.FindReport,"Show range or target") { Group=5, Traits=OnStrip,
                    KeyWhen=g=>!g.hud.SupplyOpen && g.Selection.Count==1 && g.SelectedPerson<0 && g.hud.SupportsRange(g.First),
                    KeyGives=g=>(g.hud.SupportPoint(g.First)!=null ? Action.FindReport : Action.MapLayer,0), Does=(g,_,_)=>g.LocateSupport() },
                new(Action.Pause,"Pause") { Group=5, Key=Key.Space, Traits=Watching|KeepsHouse, Does=(g,_,_)=>g.TogglePause() },
                new(Action.Speed,"Fast forward") { Group=5, Key=Key.Period, Traits=FromAir|Watching|KeepsHouse, Does=(g,_,id)=>g.ChangeSpeed(id) },
                new(Action.Speed,"Slow down",-1) { Group=5, Key=Key.LeftBracket },
                new(Action.Speed,"Speed up",1) { Group=5, Key=Key.RightBracket },

                new(Action.AimMission,"Shell") { Shares=Action.ForceTarget, When=(g,_)=>g.CanPickTarget, Blocked=(g,_)=>g.NoRounds, Does=(g,_,id)=>g.BeginTool(Tool.AimMission,id==1),
                    Icon="target" },
                new(Action.AimMission,"Smoke",1) { Shares=Action.FieldPick, Icon="smoke", Help="Click where the smoke should land." },
                new(Action.DroneStrike,"Dive") { Shares=Action.ForceTarget, When=(g,_)=>g.CanDive, Does=(g,_,_)=>g.BeginTool(Tool.DroneStrike),
                    Icon="strike" },
                new(Action.Patrol,"Patrol") { Shares=Action.FieldPick, Traits=OnStrip, When=(g,_)=>g.CanPatrol, Does=(g,_,id)=>g.SendDrone(id==1),
                    Icon="patrol", Help="Click a place to circle over." },
                new(Action.Patrol,"Hover",1) { Shares=Action.Halt, Icon="idle", Help="Stay above this spot and watch it." },
                new(Action.StayLow,"Stay low") { Shares=Action.FieldPick, When=(g,_)=>g.Flying, Does=(g,_,_)=>g.StayLow(),
                    Icon="shelter", Help="Fly just over the roofs. Harder to see and hit, and they see less." },
                new(Action.Withdraw,"Return",1) { Shares=Action.Withdraw, Icon="return", Help="Fly back to the nearest free helipad and land. Without one it lands at the base." },
                new(Action.FireAtWill,"Fire at will") { Shares=Action.HoldFire, Does=(g,_,_)=>g.FireDiscipline(false),
                    Icon="holdfire", Help="Fire by themselves again." },
                new(Action.Unload,"Unload") { Shares=Action.CyclePosture, Does=(g,_,_)=>g.Unload(),
                    Icon="boarded" },
                new(Action.HouseLevel) { Shares=Action.CyclePosture, Traits=InHouse, Does=(g,_,id)=>g.ShowLevel(id) },
                new(Action.SnapFree) { Shares=Action.CyclePosture },
                new(Action.RotateBuild) { Shares=Action.Withdraw },
                new(Action.FitNearby) { Shares=Action.HoldFire },
                new(Action.Blueprint,id:(int)Works.Trench) { Shares=Action.Trench },
                new(Action.AirTrack) { Shares=Action.ForceTarget, Traits=FromAir,
                    When=(g,_)=>g.InAir && g.AirSelection>=0 && !g.Game.Map.Size.TryStrikePoint(g.AirSelection,out Vector2 _), Does=(g,_,_)=>g.PickAirContact(g.AirSelection,!g.AirFollowing) },
                new(Action.AirCycle) { Shares=Action.All, Traits=FromAir, Does=(g,_,id)=>g.CycleAir(id,g.ShiftHeld) },
                new(Action.AirCenter) { Shares=Action.LocateBase, Fixed=Key.Home, Traits=FromAir, When=(g,_)=>g.InAir, Does=(g,_,_)=>{ g.ReturnToStation(); g.LensSound(); } },
                new(Action.Infrared) { Shares=Action.Inspect, Traits=FromAir, When=(g,_)=>g.InAir, Does=(g,_,_)=>{ g.Infrared=!g.Infrared; g.LensSound(); } },
                new(Action.DroneView,"Drone view") { Icon="eye", Does=(g,_,_)=>g.ToggleDroneView(),
                    Help="Look through the drone. Scroll to zoom. Escape or a pan closes it." },
                new(Action.WhatsNew) { Shares=Action.NextAlert, Does=(g,_,_)=>g.ShowUpdates(Panel.WhatsNew) },

                new(Action.Ground) { Sound=KeySound.None },
                new(Action.Block) { Sound=KeySound.None, Does=(g,_,_)=>g.hurry=true },
                new(Action.Map) { Sound=KeySound.None },
                new(Action.RefundOnly) { Sound=KeySound.None, Refund=(_,id)=>id },
                new(Action.PlaySample) { Sound=KeySound.None,
                    Page=Panel.Options, When=(g,_)=>!SavedOptions.Check && g.Prefs.Rows==g.Prefs.Audio && g.Prefs.CanPlaySample, Does=(g,_,_)=>g.SelectSound() },
                new(Action.SettingsPage) { Sound=KeySound.Open, Does=(g,_,id)=>g.ShowSettings(id) },
                new(Action.GuidePage) { Sound=KeySound.Open, Does=(g,_,id)=>g.ShowGuidePage(id) },
                new(Action.NewsTopic) { Sound=KeySound.Open, Page=Panel.WhatsNew, Does=(g,_,id)=>g.hud.SelectNews(id) },
                new(Action.Tab) { Sound=KeySound.Open, Traits=ClosesHouse|LeftOnly, Does=(g,_,id)=>g.ShowTab(id) },
                new(Action.Menu) { Traits=FromAir|Watching|ClosesHouse, Does=(g,_,_)=>g.Push(Panel.Pause) },
                new(Action.Back) { Traits=Watching|ClosesHouse, Does=(g,_,_)=>g.Back() },
                // A report is only a camera link, even when choosing where a new unit should go.
                new(Action.OverheardTown) { Traits=Watching|ClosesHouse|LeftOnly, Sound=KeySound.None, Does=locateTown },
                new(Action.TownLabel) { Traits=Watching|ClosesHouse, Sign=town, Does=locateTown },
                new(Action.ToggleScore) { Traits=Watching|KeepsHouse, Does=(g,_,_)=>g.hud.ScoreOpen=!g.hud.ScoreOpen },
                new(Action.VoteYes) { Traits=Watching, Does=(g,_,id)=>g.Lan.Answer(id,true) },
                new(Action.VoteNo) { Traits=Watching, Does=(g,_,id)=>g.Lan.Answer(id,false) },
                new(Action.Kit) { Traits=LeftOnly, Does=(g,_,id)=>g.hud.SelectKit(id) },
                new(Action.Buy) { Traits=AtStation, Refund=(g,id)=>g.hud.RefundFor(id,false), Does=(g,_,id)=>g.Recruit(id) },
                new(Action.BuyMounted) { Traits=AtStation, Refund=(g,id)=>g.hud.RefundFor(id,false,mounted:true), Does=(g,_,id)=>g.Recruit(id,mounted:true) },
                new(Action.Fleet) { Traits=AtStation, Refund=(g,id)=>g.hud.RefundFor(id,true), Does=(g,_,_)=>g.UpgradeConvoy() },
                new(Action.AddSupplyTruck) { Traits=AtStation, Refund=(g,_)=>g.hud.SupplyRefund, Does=(g,_,id)=>g.AddSupplyTruck(id) },
                new(Action.CancelProduction) { Traits=AtStation,
                    Does=(g,_,id)=>g.Result(g.Order(new(Request.Refund) { Ticket=id }),"Order cancelled · You get everything back") },
                new(Action.SendArrival) { Does=(g,_,id)=>g.AimArrival(id) },
                new(Action.PostTeam) { Traits=AtStation, Does=(g,a,id)=>g.PostTeam(a,id) },
                new(Action.HireRunner) { Traits=AtStation, Does=(g,_,_)=>g.HireRunner() },
                new(Action.SupplyPost) { Traits=AtStation, Does=(g,_,id)=>g.OrderSupply(g.Game.Sites[id],null) },
                new(Action.Route) { Traits=AtStation|InHouse|TakesLoad, Does=(g,_,id)=>g.PauseRoad(id) },
                new(Action.VisitReport) { When=calm, Does=(g,_,id)=>g.VisitReport(id) },
                new(Action.Speaker) { When=calm, Does=(g,_,id)=>g.VisitSpeaker(id) },
                new(Action.ToggleRoster) { Traits=ClosesHouse, Does=(g,a,_)=>g.TogglePanel(a) },
                new(Action.ToggleUnit) { Traits=ClosesHouse, Does=(g,_,_)=>g.hud.ToggleUnit() },
                new(Action.MapLayer) { Traits=ClosesHouse, Does=(g,_,id)=>g.ShowMapLayer(id) },
                new(Action.MapOptions) { Traits=ClosesHouse, Does=(g,_,_)=>g.hud.LayersOpen=!g.hud.LayersOpen },
                new(Action.Support) { Traits=ClosesHouse, Does=(g,a,_)=>g.TogglePanel(a) },
                new(Action.Town) { Traits=ClosesHouse, Sign=town, Does=locateTown },
                new(Action.Delivery) { Traits=ClosesHouse|LeftOnly, Does=(g,a,id)=>g.LocateBase(a,id) },
                new(Action.KeepGroup) { Traits=KeepsHouse, Does=(g,_,_)=>g.KeepGroup() },
                new(Action.DropStop) { Traits=ClosesHouse|LeftOnly, When=(g,_)=>g.Flying, Does=(g,_,id)=>g.DropStop(id) },
                new(Action.RecallGroup) { Traits=ClosesHouse, Does=(g,_,id)=>g.SelectNumber(id) },
                new(Action.Group) { Traits=ClosesHouse, Sign=unit, Does=(g,_,id)=>g.SelectGroup(id) },
                new(Action.SelectRiders) { Traits=ClosesHouse, Does=(g,_,id)=>g.SelectRiders(id) },
                new(Action.Unit) { Traits=ClosesHouse, Sign=unit, Does=(g,_,id)=>g.Click(g.Game.OwnGroups[id],g.ShiftHeld) },
                new(Action.Person) { Traits=ClosesHouse, Does=(g,a,id)=>g.ShowPerson(a,id) },
                new(Action.Care) { Traits=ClosesHouse|TakesLoad|Holdable, Sign=site, Does=(g,_,id)=>g.ShowMedbay(id) },
                new(Action.Outpost) { Traits=ClosesHouse|TakesLoad|Holdable, Sign=site, Does=(g,a,id)=>g.ShowStation(a,id) },
                new(Action.Base) { Traits=ClosesHouse|TakesLoad, Sign=site, Does=(g,a,id)=>g.ShowStation(a,id) },
                new(Action.Depot) { Traits=ClosesHouse|TakesLoad, Sign=site, Does=(g,a,id)=>g.ShowStation(a,id) },
                new(Action.TakeDown) { Traits=InHouse|AtStation|LeftOnly, Does=(g,_,id)=>g.TakeDown(id) },
                new(Action.Structure) { Traits=ClosesHouse, Sign=(g,id)=>g.Game.Structures[id], Does=(g,_,id)=>g.ShowStructure(id) },
                new(Action.HousePlan) { Traits=ClosesHouse, Sign=(g,id)=>g.Game.Structures[id], Does=(g,_,id)=>g.OpenHouse(g.Game.Structures[id]) },
                new(Action.Reinforce) { Traits=InHouse, Does=(g,a,id)=>g.EnterHouse(a,id) },
                new(Action.LeaveHouse) { Traits=InHouse, Does=(g,_,_)=>g.LeaveHouse() },
                new(Action.Fortify) { Traits=InHouse, Does=(g,a,id)=>g.EnterHouse(a,id) },
                new(Action.Man) { Traits=InHouse, Does=(g,_,id)=>g.ManWeapon(id) },
                new(Action.SendCrew) { Traits=ClosesHouse, Does=(g,_,id)=>g.SendCrew(id) },
                new(Action.Adapt) { Traits=InHouse, Does=(g,_,id)=>g.AdaptHouse(id) },
                new(Action.WorkSite) { Traits=InHouse, Sign=work, Does=(g,a,id)=>g.ShowWork(a,id) },
                new(Action.DismissHouse) { Traits=InHouse, Does=(g,_,_)=>g.House=null },

                // Orders on the field.
                new(Action.ToggleWeapon) { Does=(g,_,id)=>g.ToggleWeapon(id) },
                new(Action.StopAssault) { When=(g,id)=>g.SelectedAssault?.Runners.Id==id, Does=(g,_,_)=>g.StopAssault(g.SelectedAssault) },
                new(Action.SendWorkers) { Does=(g,a,id)=>g.ChangeWork(a,id) },
                new(Action.CancelWork) { Does=(g,a,id)=>g.ChangeWork(a,id) },
                new(Action.PlanWatch) { Sign=work, Does=(g,a,id)=>g.ShowWork(a,id) },
                new(Action.SapPost) { Traits=LeftOnly, Does=(g,a,id)=>g.DigIn(a,id) },
                new(Action.Extend) { Traits=LeftOnly, Does=(g,_,id)=>g.BuildFromStation(id) },
                new(Action.FindGround) { Does=(g,_,_)=>g.FindGround() },
                new(Action.RepeatBuild) { When=(g,_)=>g.Mode==Tool.Build && !g.BuildPending, Does=(g,_,_)=>g.RepeatBuild=!g.RepeatBuild },
                new(Action.TrenchShape) { When=(g,id)=>g.Mode==Tool.Build && !g.BuildPending && g.Construction==Works.Trench && !g.Dragging &&
                        (uint)id<=(uint)TrenchShape.Straight, Does=(g,_,id)=>g.ChooseShape(id) },
                new(Action.UndoPoint) { Does=(g,_,_)=>g.UndoPoint() },

                // Stations, care and supply.
                new(Action.Muster) { Does=(g,_,id)=>g.DeployFrom(id) },
                new(Action.WatchPreset) { Does=(g,a,id)=>g.PostTeam(a,id) },
                new(Action.RosterPage) { Does=(g,_,id)=>g.hud.PageRoster(id) },
                new(Action.CareTeam) { Does=(g,_,_)=>g.SendMedic() },
                new(Action.CarePage) { Does=(g,_,id)=>g.hud.CarePage=id },
                new(Action.SendToCare) { Does=(g,_,id)=>g.SendToCare(id) },
                new(Action.Relieve) { Does=(g,_,id)=>g.SendRelief(id) },
                new(Action.LocateTeam) { Does=(g,_,id)=>g.LocateTeam(id) },
                new(Action.RadioRange) { Does=(g,_,_)=>g.hud.RadioRange=!g.hud.RadioRange },
                new(Action.SupplyGroup) { Does=(g,_,id)=>g.OrderSupply(null,g.Game.OwnGroups[id]) },
                new(Action.QuickSupply) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.EditSupply) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.SendSupply) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.CancelSupply) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.SupplyOrder) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.SupplyUnit) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.SupplySite) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.SupplyStep) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.SupplyPage) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.SupplyZoom) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },
                new(Action.SupplyView) { Does=(g,a,id)=>g.hud.RouteAction(a,id) },

                // Map and reports.
                new(Action.PinLayer) { Does=(g,_,id)=>g.hud.PinLayer((MapLayer)id) },
                new(Action.FaceNorth) { Traits=LeftOnly, Does=(g,_,_)=>g.Rig.Face(0) },
                new(Action.MapInset) { Traits=LeftOnly, Does=(g,_,_)=>g.hud.CenterDistrict(g.Pointer) },
                new(Action.ChartInfo) { When=(g,_)=>g.hud.DistrictOpen, Does=(g,_,_)=>g.ShowDistrictDetails() },
                new(Action.ReportFilter) { When=(g,_)=>g.hud.Dispatches, Does=(g,_,id)=>g.hud.FilterReports(id) },
                new(Action.ReportScroll) { When=(g,_)=>g.hud.Dispatches, Does=(g,_,id)=>g.hud.SeekReports(id) },

                // Air support.
                new(Action.AirContact) { Traits=FromAir, Does=(g,_,id)=>g.PickAirContact(id,g.AirSelection==id) },
                new(Action.AirStrike) { Traits=FromAir, Does=(g,a,_)=>g.OrderAirStrike(a) },
                new(Action.RecallAir) { Traits=FromAir, When=(g,id)=>g.InAir || g.Game.Own.Air.Active && id==g.Game.Own.Air.Ticket, Does=(g,_,_)=>g.SendAir(Request.RecallAir) },
                new(Action.AirZoom) { Traits=FromAir, When=(g,_)=>g.InAir, Does=(g,_,id)=>g.ZoomAir(id/100f,default) },
                new(Action.AirScope) { Traits=FromAir, When=(g,_)=>g.InAir, Does=(g,_,_)=>g.LookThere() },

                // Menus and settings.
                new(Action.Options) { Does=(g,_,_)=>g.Push(Panel.Options) },
                new(Action.Setup) { Does=(g,_,_)=>g.Push(Panel.Setup) },
                new(Action.Leave) { Does=(g,_,_)=>g.Push(Panel.Leave) },
                new(Action.Continue) { Does=(g,_,_)=>g.ContinueBattle() },
                new(Action.Deploy) { When=(g,_)=>g.Menu!=Panel.Lan, Does=(g,_,_)=>g.Deploy() },
                new(Action.Restart) { When=(g,_)=>!g.Lan.Active, Does=(g,_,_)=>g.Push(Panel.Confirm) },
                new(Action.Confirm) { Does=(g,_,_)=>g.StartAgain() },
                new(Action.GiveUp) { When=(g,_)=>g.CanGiveUp, Does=(g,_,_)=>g.GiveUp() },
                new(Action.Main) { Does=(g,_,_)=>{ if (g.Lan.Stage!=LanStage.Idle) g.EndLan(); else g.Load(g.Setup,Panel.Main); } },
                new(Action.Quit) { Does=(g,_,_)=>g.Quit() },
                new(Action.OpenArmy) { Does=(g,_,id)=>g.OpenArmy((YardVisit)id) },
                new(Action.ArmyName) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.ArmyPreset) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.ArmyTab) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.ArmyKit) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.ArmyAdd) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.ArmyRemove) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.ArmyPage) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.ArmyStart) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.ArmyRoll) { Page=Panel.Army, Does=(g,a,id)=>g.ArmyOrder(a,id) },
                new(Action.War) { Does=(g,_,id)=>g.WarOrder((WarStep)id) },
                new(Action.ReportPage) { Page=Panel.Report, Does=(g,_,id)=>g.hud.ShowReport(id) },
                new(Action.Review) { Does=(g,_,id)=>g.LookBack(id) },
                new(Action.Moment) { Does=(g,_,id)=>g.SeekCourse(id) },
                new(Action.WatchBattle) { Does=(g,_,_)=>g.WatchBattle() },
                new(Action.WatchFilm) { Does=(g,_,_)=>g.WatchFilm() },
                new(Action.FilmClip) { Does=(g,_,id)=>g.OpenClip(id) },
                new(Action.ReplayView) { Does=(g,_,_)=>g.SwitchView() },
                new(Action.FightFromHere) { Does=(g,_,_)=>g.FightFromHere() },
                new(Action.ReplayTurn) { Does=(g,_,id)=>g.WatchTurn(id) },
                new(Action.ReplayMark) { Does=(g,_,id)=>g.WatchMark(id) },
                new(Action.ReplayList) { Does=(g,_,id)=>g.ReplayPage=id },
                new(Action.Updates) { Does=(g,_,_)=>g.ShowUpdates(Panel.Updates) },
                new(Action.GetUpdate) { Page=Panel.Updates, Does=(g,_,id)=>g.GetUpdate(id) },
                new(Action.AutoDownload) { Page=Panel.Updates, When=(g,_)=>!g.Installer.Busy, Does=(g,_,_)=>g.Installer.Toggle() },
                new(Action.ReleasePage) { Page=Panel.Updates, When=(g,_)=>!Application.isBatchMode, Does=(_,_,_)=>Application.OpenURL(DesktopUpdate.ReleasePage) },
                new(Action.Summaries) { Page=Panel.Main,
                    Does=(g,_,_)=>g.ChangePreference(g.Prefs.Diagnostics,g.Prefs.Diagnostics.Value==Preferences.Share ? Preferences.Local : Preferences.Share) },
                new(Action.SetPreference) { Does=(g,_,id)=>g.ChangePreference(g.Prefs.Rows[id/10],id%10) },
                new(Action.Preset) { Does=(g,_,id)=>g.ApplyPreset(id) },
                new(Action.Defaults) { Does=(g,_,_)=>g.ChangePreference(null,-1) },
                new(Action.CycleResolution) { Does=(g,_,id)=>g.CycleMode(g.Prefs.Size,id) },
                new(Action.CycleRefresh) { Does=(g,_,id)=>g.CycleMode(g.Prefs.Refresh,id) },
                new(Action.EditKeys) { Does=(g,a,id)=>g.EditKeys(a,id) },
                new(Action.KeyGroup) { Does=(g,a,id)=>g.EditKeys(a,id) },
                new(Action.BindKey) { Does=(g,a,id)=>g.EditKeys(a,id) },
                new(Action.SwapKeys) { Does=(g,a,id)=>g.EditKeys(a,id) },
                new(Action.CancelKey) { Does=(g,a,id)=>g.EditKeys(a,id) },
                new(Action.ResetKeys) { Does=(g,a,id)=>g.EditKeys(a,id) },

                // Setting up a battle.
                new(Action.ChooseFaction) { Page=Panel.Setup,
                    When=(g,id)=>(uint)id<MatchRules.FactionCount, Does=(g,_,id)=>g.Setup=g.Setup.With(alderFaction:(Faction)id,
                        thornFaction:g.computerChoice[1]>=0 ? g.Setup.FactionFor(-1) : null) },
                new(Action.SoloArmies) { Page=Panel.Setup, Does=(g,_,id)=>g.SoloArmies(id) },
                new(Action.ChooseOpponent) { Page=Panel.Setup, Does=(g,_,id)=>g.ChooseOpponent(id) },
                new(Action.District) { Does=(g,a,id)=>g.ChangeRules(a,id) },
                new(Action.ChangeMode) { Does=(g,a,id)=>g.ChangeRules(a,id) },
                new(Action.Duration) { Does=(g,a,id)=>g.ChangeRules(a,id) },
                new(Action.TownGoal) { Does=(g,a,id)=>g.ChangeRules(a,id) },
                new(Action.Stock) { Does=(g,a,id)=>g.ChangeRules(a,id) },
                new(Action.Rival) { Does=(g,a,id)=>g.ChangeRules(a,id) },
                new(Action.Weather) { Does=(g,a,id)=>g.ChangeRules(a,id) },
                new(Action.BattleStart) { Page=Panel.Setup, Does=(g,_,id)=>g.StartChoice=(BattleStart)id },
                new(Action.StageUnit) { Traits=ClosesHouse, When=(g,_)=>g.CanStage, Does=(g,_,id)=>g.PickStageUnit(id) },
                new(Action.StageArmy) { Traits=ClosesHouse, When=(g,_)=>g.CanStage, Does=(g,_,id)=>g.PickStageArmy(id) },
                new(Action.StageMove) { Traits=ClosesHouse, When=(g,_)=>g.CanStage, Does=(g,_,_)=>g.Stage(StageJob.Move,g.Mode==Tool.Stage && g.Staging==StageJob.Move) },
                new(Action.StageRemove) { Traits=ClosesHouse, When=(g,_)=>g.CanStage, Does=(g,_,_)=>g.Stage(StageJob.Remove,g.Mode==Tool.Stage && g.Staging==StageJob.Remove) },
                new(Action.StageReset) { Traits=ClosesHouse, When=(g,_)=>g.CanReset, Does=(g,_,_)=>g.ResetStage() },

                // Playing on the network.
                new(Action.Lan) { Page=Panel.Main, When=(g,_)=>LanLink.Supported, Does=(g,_,_)=>g.BrowseLan() },
                new(Action.LanScan) { Page=Panel.Lan, Does=(g,_,_)=>g.ScanLan() },
                new(Action.LanRetry) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Failed, Does=(g,_,_)=>g.RetryLan() },
                new(Action.LanPage) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,_,id)=>g.hud.LanPage(id) },
                new(Action.LanHost) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,_,_)=>g.HostGame(false) },
                new(Action.FriendName) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,_,_)=>g.EditPlayerName() },
                new(Action.InviteFriend) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,_,_)=>g.HostGame(true) },
                new(Action.JoinFriend) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,_,_)=>g.hud.JoinFriend() },
                new(Action.CopyCode) { Does=(g,_,id)=>g.hud.CopyCode(id) },
                new(Action.NewCode) { Page=Panel.Lan, Does=(g,_,_)=>g.hud.NewCode() },
                new(Action.AnswerFriend) { Page=Panel.Lan, Does=(g,_,id)=>g.hud.AnswerFriend(id>0) },
                new(Action.RefreshInvite) { Does=(g,_,_)=>g.hud.RefreshInvite() },
                new(Action.LanChoose) { Page=Panel.Lan, Does=(g,_,id)=>g.Lan.JoinOffer(g.hud.DisplayedLanHost(id)) },
                new(Action.LanJoin) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,_,_)=>g.Lan.Join(g.Lan.Address) },
                new(Action.LanAddress) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,a,_)=>g.EditLanAddress(a) },
                new(Action.LanPaste) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,a,_)=>g.EditLanAddress(a) },
                new(Action.LanClear) { Page=Panel.Lan, When=(g,_)=>g.Lan.Stage==LanStage.Browse, Does=(g,a,_)=>g.EditLanAddress(a) },
                new(Action.LanCopy) { Page=Panel.Lan, Does=(g,_,_)=>g.hud.CopyLanAddress() },
                new(Action.LanStart) { Does=(g,_,_)=>g.Lan.Start() },
                new(Action.LanEdit) { When=(g,_)=>g.Lan.Lobby && g.Lan.Hosting, Does=(g,_,id)=>g.hud.EditSeats(id) },
                new(Action.LanPreset) { Does=(g,_,id)=>{ g.Lan.Arrange(g.Lan.Rules.TeamCount,id); g.hud.EditSeats(0); } },
                new(Action.LanTeams) { Does=(g,_,id)=>{ g.Lan.Arrange(id); g.hud.EditSeats(0); } },
                new(Action.LanFaction) { Does=(g,_,id)=>g.SetLanFaction(id) },
                new(Action.LanSide) { Does=(g,_,id)=>g.SetLanSide(id) },
                // The page's button carries the displayed revision. Direct commands use the current roster.
                new(Action.LanReady) { Page=Panel.Lan, When=(g,id)=>g.Lan.Guest && g.Lan.Stage==LanStage.Ready && (id==0 || id==g.hud.LanReadyId),
                    Does=(g,_,_)=>g.Lan.SetReady(!g.Lan.Seats[g.Lan.LocalSeat].Ready) },
                new(Action.LanKick) { Does=(g,_,id)=>g.KickPlayer(id) },
                new(Action.Training), // FieldGame.Train takes it before any row is asked.
            };

            static readonly OrderRow[] byAction=new OrderRow[Enum.GetValues(typeof(Action)).Length];
            static readonly Dictionary<(Action,int),OrderRow> byId=new();
            internal static readonly OrderRow[] Keys=Array.FindAll(rows,row=>row.Group>=0);
            // Backwards, so that of two keys in one frame the wider view stands at the end.
            internal static readonly OrderRow[] FieldKeys=rows.Where(row=>row.Has(AnyTime)).Reverse().ToArray();
            internal int Slot=-1; // place of its key in Keys

            static OrderRow()
            {
                for (int i=0;i<Keys.Length;i++) Keys[i].Slot=i;
                foreach (var row in rows)
                {
                    byId.Add((row.Action,row.Id),row);
                    byAction[(int)row.Action]??=row;
                    if (row.Shares is not Action other) continue;
                    row.Slot=Of(other).Slot;
                    row.Name??=Of(other).Name;
                }
                for (int i=0;i<byAction.Length;i++)
                    if (byAction[i]==null) throw new InvalidOperationException((Action)i+" has no row in the order table");
            }

            // What an order does, where and how it sounds stands in its first row and holds for every number. Name and key belong to one.
            internal static OrderRow Of(Action action) => byAction[(int)action];
            internal static OrderRow Of(Action action,int id) => byId.TryGetValue((action,id),out var row) ? row : Of(action);
            internal static bool HasKey(Action action,int id,out OrderRow row) => byId.TryGetValue((action,id),out row) && row.Slot>=0;
        }
    }
}
