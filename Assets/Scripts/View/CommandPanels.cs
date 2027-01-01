using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        internal bool UnitDetails => detailGroup!=null;
        internal void ToggleUnit()
        {
            detailGroup=detailGroup==null ? play.First : null;
        }

        // The HUD outlives a match. A single old station can retain its entire supply network.
        internal void ClearBattle(bool keepReport=false)
        {
            if (!keepReport) report=null;
            objective=default;
            ResetSupply();
            stops.Clear();
            fleet.Clear();
            shuttles.Clear();
            offers.Clear();
            markCount=0;
            stockLabels.Clear();
            System.Array.Clear(supplyMarks,0,supplyMarks.Length);
            truckOrder=null;
            Station=Clinic=truckBase=dockedStation=DisplayedCare=DisplayedMuster=null;
            InspectedJob=null;
            queued.Clear();
            supplyOrders=default;
            waitingOnStock.Clear();
            historyKey=default;
            activeAttack=plannedAttack=null;
            history.Clear();
            alerts.Clear();
            warnings.Clear();
            timedReport=0;
            timedAlerts=null;
            ForgetNews();
            subtitle=default;
            drawnPause=null;
            fieldHelpAt=null;
            drawnUnit=detailGroup=null;
            rosterPage.Reset();
            rosterUnits.Clear();
            StationRequest=null;
            momentsOf=null;
            moments.Clear();
            flightSurvey=default;
            flightPlaces.Clear();
            housesRead=default;
            houseSquads.Clear();
            houseRows.Clear();
            stormSquads.Clear();
            openHouses.Clear();
            crewTargets.Clear();
            ways.Clear();
            lastWays.Clear();
            wounded.Clear();
            stood.Clear();
            account=default;
            ClearTracking();
        }

        internal void ResetPanels()
        {
            foreach (var unit in Profile.Orders)
                if (unit.Seconds>0) Offered(Action.Buy,unit.OtherKit==null ? unit.OrderId : Profile.Find(unit.Family).OrderId,unit.Name);
            foreach (var plan in Blueprint.Catalog) if (plan.Placeable) Offered(Action.Blueprint,(int)plan.Type,plan.Name);
            foreach (var job in Skirmish.FieldJob.All) if (OnBuildPage(job.Op)) Offered(Action.FieldPick,(int)job.Op,job.Name);
            static void Offered(Action command,int id,string name)
            {
                if (!System.Array.Exists(tabs,t => System.Array.Exists(t.cards,c => c.Command==command && c.Id==id)))
                    throw new System.InvalidOperationException(name+" has no card in a tab");
            }
            ResetControl();
            RadioRange=false;
            DealCards();
        }

        // The army whose tiles lie in the pages: his own, or the one he sets up in the playground.
        Faction Dealer => play.CanStage ? play.StageArmy : Game.Own.Faction;
        Faction dealt;
        void DealCards()
        {
            dealt=Dealer;
            for (int tab=0;tab<tabs.Length;tab++)
            {
                var cards=tabs[tab].cards;
                recruitCards[tab]=cards[0].Command==Action.Blueprint ? cards :
                    System.Array.FindAll(cards,c=>Profile.Orders[c.Id].Serves(dealt));
            }
            ReadKits();
        }

        readonly struct Choice
        {
            public readonly Action Command;
            public readonly int Id;
            public Choice(Works type) => (Command,Id)=(Action.Blueprint,(int)type);
            public Choice(Role role) => (Command,Id)=(Action.Buy,(int)role);
            public Choice(FieldOp op) => (Command,Id)=(Action.FieldPick,(int)op);
            public Choice(Profile model) => (Command,Id)=(Action.Buy,model.OrderId);
        }
        static readonly (string title,string icon,string help,Choice[] cards)[] tabs =
        {
            ("Base","hq","Buildings",new Choice[] {
                new(Works.ForwardBase),new(Works.Outpost),new(Works.Bunkhouse),new(Works.Clinic),new(Works.Depot),new(Works.Relay),new(Works.Helipad) }),
            ("Defence","fort","Digging and defence",new Choice[] {
                new(Works.Trench),new(Works.Sandbags),new(Works.Wire),new(Works.TankTraps),new(Works.MGNest),new(Works.Bunker),
                new(Works.Barrier),new(FieldOp.Roadblock),new(FieldOp.Observation),new(FieldOp.Camouflage),new(FieldOp.AP),new(FieldOp.AT) }),
            ("Infantry","rifles","Infantry",new Choice[] {
                new(Role.Line),new(Role.Medic),new(Role.Guard),
                new(Role.AntiArmor),new(Role.Mortar),new(Role.Sniper),
                new(Role.Drone),new(Role.Engineer),new(Role.Scout),new(Role.Specialist),new(Role.AirDefense) }),
            ("Vehicles","tank","Vehicles",new Choice[] {
                new(Role.Tank),new(Role.IFV),new(Role.AFV),new(Role.Warden),new(Role.Mole),
                new(Role.Badger),new(Role.Sokol),new(Role.Branik),new(Role.Katyusha),new(Role.Himars),new(Role.TOS1A),
                new(Role.SPG9),new(Role.AFT10) }),
            ("Support","truck","Air and support",new Choice[] {
                new(Role.Hauler),new(Role.Ambulance),new(Profile.FieldBus),new(Role.Apache),new(Role.BlackHawk) })
        };
        readonly Choice[][] recruitCards=new Choice[tabs.Length][];
        Choice[] Cards => recruitCards[Tab];
        internal void ShowBlueprint(Works type)
        {
            for (int i=0;i<2;i++)
                foreach (var card in tabs[i].cards)
                    if (card.Command==Action.Blueprint && card.Id==(int)type) { Tab=i; return; }
        }

        static readonly string[] teamNames = { "ALPHA", "BRAVO" };
        internal Site Station,Clinic;
        bool SupplyDepot => Station?.Type==Works.Depot;
        internal Site Outpost => Station?.Plan.Ring==true ? Station : null;
        internal Assignment InspectedJob;
        internal Assignment WatchJob => InspectedJob?.Plan.Ring==true ? InspectedJob : null;
        internal bool DetailsOpen => Station!=null || InspectedJob!=null || Clinic!=null;
        bool PlanningWatch => play.Mode==Tool.Build && play.Plan.Ring;
        readonly Dictionary<string,string> compactBaseNames = new();
        readonly Dictionary<(Profile,bool,bool),(Production first,int count,Production last)> queued = new();
        (Production first,int count,Production last) supplyOrders;
        internal Rect roster, quickRoster, card, ticker, objectiveBounds;
        internal void PageRoster(int direction)
        {
            rosterPage.Turn(direction);
            SetVerticesDirty();
        }

        public void Press(int i)
        {
            if ((uint)i >= Cards.Length) return;
            var choice=Cards[i];
            play.Act(Staging ? Action.StageUnit : choice.Command,choice.Id);
        }

        static int Picture(Role role) => Profile.Find(role).Picture;
        internal static int Picture(Profile unit) => unit.Human ? unit.Bust : unit.Picture;
        static int Bust(Role role) => Profile.Find(role).Bust;

        Color32 UnitTint(Group g) => !g.Ready || g.Wounded>0 ? white :
            g.Party>=0 || g.Pending || g.Contact || g.Damaged ? white : g.ActiveOrder ? friendlyMark : friendlyMark;


        // Bind refunds to tickets and draw in site order so
        // promoting a waiting order doesn't swap the positions of two FOBs.
        internal (Production first,int count,Production last) ManualOrders(Profile unit,bool fleet=false,bool mounted=false) =>
            queued.TryGetValue((unit,fleet,mounted),out var entry)?entry:default;
        internal int RefundFor(int id,bool fleet,bool mounted=false) => ManualOrders(Profile.Orders[id],fleet,mounted).last?.Ticket ?? 0;
        internal int SupplyRefund => supplyOrders.last?.Ticket ?? 0;

        internal void ReadProduction()
        {
            var jobs=Game.Own.Queue;
            queued.Clear();
            supplyOrders=default;
            for (int i=0;i<jobs.Count;i++)
            {
                var job=jobs[i];
                // A supply order belongs on the receiving FOB, even while queued at home.
                if (Station?.Plan.Base==true && job.Destination==Station)
                {
                    supplyOrders.first??=job;
                    ++supplyOrders.count;
                    supplyOrders.last=job;
                }
                if (Station!=null && job.Source!=Station) continue;
                // Cancelling automatic staffing also ends the site's request.
                // Only the matching queue ticket should do that, never a unit card.
                if (job.Destination!=null || job.Request!=null) continue;
                var key=(job.Stats,job.Fleet,job.Mounted);
                queued.TryGetValue(key,out var entry);
                entry.first??=job;
                ++entry.count;
                entry.last=job;
                queued[key]=entry;
            }
        }

        string BaseLabel(Site source)
        {
            string prefix=source.MainYard?"HQ ":"Base ";
            if (!source.Name.StartsWith(prefix,System.StringComparison.Ordinal)) return source.Name;
            return compactBaseNames.TryGetValue(source.Name,out var name) ? name :
                Store(compactBaseNames,source.Name,source.Name.Substring(prefix.Length));
        }

        void TicketSign(Production job,Vector2 center,Signs size,Color32 tint) =>
            Sign(job.Fleet ? "box" : job.Stats.Sign,center,size,tint);

        void WaitingRefund(Production job,Rect r,int stack)
        {
            bool over=Hitbox(r,Action.CancelProduction,null,job.Ticket);
            if (over)
            {
                hint=Join(stack>0?Phrase("Last of {0} · ",stack):null,RefundHint(job),job.CanDirect ? " · Right-click for orders" : null);
                Sign("close",r.center,Signs.Small,white);
            }
            else if (stack>0)
            {
                string count=Phrase("+{0}",stack);
                if (Length(count,Letters.Body,Type.Heavy)<=r.width)
                    Text(count,r.center.x,r.center.y,Letters.Body,white,Type.Heavy,Align.Center);
                else Sign("slots",r.center,Signs.Middle,white);
            }
            else TicketSign(job,r.center,Signs.Small,muted);
        }

        // When the unit is here, with everything that is trained before it.
        string ProductionClock(Production job)
        {
            if (job.UnderAttack) return "Raid";
            if (job.Paid && job.Left<=0) return BlockClock(job);
            int seconds=Game.Own.DispatchEstimate(job).seconds;
            return job.Paid && seconds>=0 ? TimeLabel.Seconds(seconds) : Minutes(seconds);
        }

        float ProductionProgress(Production job) => job.Left<=0 ?
            Mathf.Clamp01(job.RefundIn(Game.Ticks)/(float)Production.RefundSeconds) : job.Progress;

        string JobRoute(Production job)
        {
            if (job.Pad!=null) return "the new helipad";
            if (job.Destination!=null) return Join(job.Source.Name," to ",job.Destination.Name);
            if (job.Request!=null)
                foreach (var site in Game.Sites)
                    if (site.Plan.Medical && Game.Wards.Of(site).Order==job)
                        return Join(job.Source.Name," to ",site.Name);
            return job.Source.Name;
        }

        string BlockClock(Production job)
        {
            int left=job.RefundIn(Game.Ticks);
            if (left<0) return "BLOCKED";
            return Join("EXIT ",TimeLabel.Seconds(left));
        }

        string BlockReason(Production job)
        {
            string reason=job.Stats.Helicopter ? "The helipad is taken" : "Units are standing in the way of the base exit";
            int left=job.RefundIn(Game.Ticks);
            return left<0 ? reason : Join(reason," · Refund in ",TimeLabel.Seconds(left)," if still blocked");
        }

        string RefundAmount(Production job)
        {
            // Later upgrades drop one price tier, so the total credit equals the last price.
            if (job.Fleet && queued.TryGetValue((job.Stats,true,false),out var upgrades)) job=upgrades.last;
            var (supplies,people)=Skirmish.Returned(Game.Own,job);
            return Refunds(job) ? Join(Phrase("{0} supplies, ",supplies),PeopleCount(people)) : "You have not paid yet";
        }

        // A helicopter gives back its helipad too while that isn't finished.
        bool Refunds(Production job) => job.Paid || Skirmish.TakesPad(Game.Own,job) && job.Pad.Funded;

        // The first helicopter that waits for this helipad.
        Production Awaiting(Assignment pad)
        {
            foreach (var job in Game.Own.Queue) if (job.Pad==pad) return job;
            return null;
        }

        string RefundHint(Production job)
        {
            var label=Skirmish.TakesPad(Game.Own,job) ? Join("Cancel ",job.Name," and its helipad") : Join("Cancel ",job.Name," at ",JobRoute(job));
            return Join(label,Refunds(job) ? " · Refund " : " · ",RefundAmount(job),job.Request!=null?" · No more replacements either":null);
        }

        string ArrivalHint(Production job)
        {
            string plan=job.Arrival switch {
                Request.Garrison=>Join("Enters ",job.Enter.Name),
                Request.Move or Request.DropOff=>Join(job.Arrival==Request.DropOff ? "Unloads at " : "Goes to ",Game.Location(job.MoveTo)),
                Request.Unload=>"Unloads on arrival", _=>Game.HasRally ? "Goes to the rally point" : null
            };
            return Join(job.Name,job.Pad!=null ? Join(" · ",Production.WaitsForPad," · ") : " · ",plan==null ? null : Join(plan,job.HoldFire ? " · Holding fire" : null," · "),
                plan==null ? "Click, then click where it goes" : "Click to send it elsewhere");
        }

        // Where it goes when it is ready: a town's letter, a house, a place, the rally point.
        bool ArrivalSign(Production job,Vector2 at)
        {
            if (job.Arrival is Request.Move or Request.DropOff && play.TownAt(job.MoveTo) is Town town) TownDiamond(town.Index,at,Signs.Small);
            else if (ArrivalIcon(job) is string icon) Sign(icon,at,Signs.Small,white);
            else return false;
            return true;
        }

        string ArrivalIcon(Production job) => job.Arrival switch
        {
            Request.Garrison=>"house", Request.Move or Request.DropOff=>"move", Request.Unload=>"off", _=>job.Pad!=null ? job.Pad.Plan.Icon : Game.HasRally ? "rally" : null
        };

        void NetworkLabel(int tier,float x,float y,Color32 tint)
        {
            for (int i=0;i<3;i++) Block(x+5*i,y+5-i*3,3,4+i*3,i<=tier?tint:steel);
            Text(Skirmish.RadioName(tier),x+20,y+1,Letters.Body,tint,Type.Heavy,max:77);
        }

        internal Rect fieldControls;
        // The middle of the screen, or as near to it as the numbers of the column leave room for.
        internal float ObjectiveCenter => TwoScores && !play.Watching && StoresPlate.width>0 ? Mathf.Min(w*.5f,StoresPlate.x-Gap-ScoreWidth*.5f) : w*.5f;

        float Hairline => 1/Scale;

        void TopPlate(Rect r,bool hot=false) => Plate(r,hot?smokeHot:smoke,rim);

        void LogIcon(Vector2 centre,Color32 tint) => Sign("radio",centre,Signs.Small,tint);

        void CommandState(Rect cell,bool hot,bool active)
        {
            if (hot) Paint(Grow(cell,-2),fieldHover);
            if (active) Underline(cell);
        }

        // Only these plates reserve field space. An order through the gaps
        // must still reach the ground, even in a narrow window.
        bool speedsOpen;
        float TopTall => Points(36,36);
        float RailTop => Edge+TopTall+Gap;
        float SpeedWidth => Points(32,28);
        float ClockWidth => TownClock ? Length("000:00",Letters.Body)+2*Gap : 0;
        internal Rect TimePlate => new(Edge,Edge,2*TopTall+SpeedWidth+ClockWidth+(play.Watching || LowView?0:TopTall)+(PointInBar?TopTall:0),TopTall);
        bool PointInBar => !LowView && play.Lan.CanPoint;
        // The word beside the clock, with its key. Nothing over the field says it again.
        string PauseShortcut => Dense ? null : PauseAction.key;
        Rect ReturnPlate
        {
            get
            {
                if (!play.CanReturn || ExpandedMap || LowView || Dispatches || play.Watching) return default;
                float x=TimePlate.xMax+Gap+(CornerMap ? 0 : TopTall+Gap);
                float width=Cell(Signs.Small)+Length("Back",Letters.Body)+3*Gap;
                return x+width+Gap<=objectiveBounds.x ? new Rect(x,Edge,width,TopTall) :
                    new Rect(Edge,Mathf.Max(TrainingVisible ? TrainingBounds.yMax+Gap : RailTop,speedsOpen ? SpeedChoices.yMax+Gap : 0),width,TopTall);
            }
        }
        Rect PausePlate => new(Mathf.Max(TimePlate.xMax,ReturnPlate.xMax)+4,Edge,Length("PAUSED",Letters.Small)+KeySpace(PauseShortcut)+2*Gap,TopTall);
        bool PauseInBar => play.Paused && !ExpandedMap && !TabsHigh && !LowView && PausePlate.xMax<=ObjectiveCenter-ScoreWidth*.5f;
        Rect SpeedChoices => new(TimePlate.x,TimePlate.yMax,Points(188,170),TopTall);
        internal Rect StoresPlate => column.Numbers;
        internal Rect unitsButton;

        bool BattleClock => play.Prefs.Clock.Enabled || play.Prefs.Lighting.Value==VideoSettings.Cycle;
        bool TownClock => Game.Rules.Towns && BattleClock;
        internal bool TwoScores => Game.Rules.Towns && (Game.Rules.Pairs || Game.Armies.Count==2);

        void FieldBar()
        {
            int before=ellipses;
            var clock=TimePlate;
            Hitbox(clock,Action.Block);
            TopPlate(clock);
            var menu=new Rect(clock.x,clock.y,TopTall,TopTall);
            CommandState(menu,Hitbox(menu,Action.Menu,play.Lan.Active?"Local menu":"Pause menu",shortcut:"Esc"),false);
            Sign("menu",menu.center,Signs.Small,white);
            void Parting(float x) => Block(x,clock.y+Gap,Hairline,clock.height-2*Gap,rim);
            Parting(menu.xMax);
            var rate=new Rect(menu.xMax,clock.y,TopTall+SpeedWidth,TopTall);
            Playback(rate);
            if (TownClock)
            {
                string time=play.Prefs.Clock.Enabled?TownTime(Game.Ticks/20):Clock(showSeconds:false);
                Text(time,rate.xMax+ClockWidth*.5f,clock.center.y,Letters.Body,white,align:Align.Center);
                if (clock.Contains(mouse) && mouse.x>=rate.xMax) hint=play.Prefs.Clock.Enabled?"Elapsed time":"Local time";
            }
            if (!play.Watching && !LowView)
            {
                var log=new Rect(clock.xMax-TopTall,clock.y,TopTall,TopTall);
                Parting(log.x);
                CommandState(log,Hitbox(log,Action.Traffic,"Radio log"),Dispatches);
                LogIcon(log.center,white);
            }
            if (PointInBar)
            {
                var point=new Rect(clock.xMax-(play.Watching?1:2)*TopTall,clock.y,TopTall,TopTall);
                Parting(point.x);
                CommandState(point,Hitbox(point,Action.Point,"Point at a place",shortcut:Shortcut(Action.Point)),play.Mode==Tool.Point);
                Sign("locate",point.center,Signs.Small,mateMark);
            }
            if (ReturnPlate is { width:>0 } back)
            {
                TopPlate(back,Hitbox(back,play.CanVisit ? Action.ReturnView : Action.Block,"Back to the previous view",shortcut:Shortcut(Action.ReturnView)));
                Sign("back",new Vector2(back.x+Gap+Cell(Signs.Small)*.5f,back.center.y),Signs.Small,friendlyMark);
                Text("Back",back.xMax-Gap,back.center.y,Letters.Body,white,align:Align.Right);
            }
            if (PauseInBar)
            {
                TopPlate(PausePlate,Hitbox(PausePlate,Action.Pause,PauseAction.label,shortcut:PauseAction.key));
                KeyCaption(PausePlate,"PAUSED",PauseShortcut,Letters.Small,white);
            }
            if (ExpandedMap) MapControls();
            else if (!CornerMap && !LowView && !(column.Folds && ColumnOpen))
            {
                var map=new Rect(clock.xMax+4,clock.y,TopTall,TopTall);
                TopPlate(map,Hitbox(map,Action.Chart,MapHelp,shortcut:Shortcut(Action.Chart)));
                Sign("chart",map.center,Signs.Small,white);
            }
            Debug.Assert(before==ellipses,"The clock or map controls lost text");
            if (!LowView) QuickRoster(quickRoster);
            before=ellipses;
            if (!LowView && ScoreOpen && !Game.Rules.Towns) Objective();
            else if (Game.Rules.Towns) ScoreRace();
            else if (!StageBar) ScoreSummary(ObjectiveCenter);
            InterceptLine();
            Debug.Assert(before==ellipses,"The objective or timer lost text");

            if (play.Watching) return;
            NumbersPlate(StoresPlate);
            if (!LowView && !(LayersOpen && LayerBox.Overlaps(TabRow))) PageTabs(TabRow);
        }

        void ScoreRace()
        {
            bool expanded=ScoreOpen && !LowView;
            float cx=ObjectiveCenter;
            var box=new Rect(objectiveBounds.x,Edge,ScoreWidth,ScoreTall);
            string help=expanded?"Hide objective details":Game.Rules.ObjectiveFor(Game.Viewer,Game.Map.Layout);
            bool hot=Hitbox(box,LowView?Action.Block:Action.ToggleScore,help) && !LowView;
            TopPlate(box,hot);
            bool guide=TwoScores && !play.Watching && Game.Towns.Count>0;
            if (guide && (objective.town==null || FilmTime.Double>=objective.until))
            {
                var (town,defend)=ScoreObjective(Game);
                objective=(town,defend,FilmTime.Double+Town.Seconds);
            }
            // Two armies have their numbers at the ends, the towns between them and the standing below.
            float line=TwoScores ? box.y+box.height*.37f : box.center.y;
            for (int i=0;TwoScores && i<2;i++)
                Text(Number(Game.Score(ScoreArmy(i).Side)),i==0?box.x+Points(16,10):box.xMax-Points(16,10),line,Letters.Head,
                    i==0?friendlyMark:enemyMark,align:i==0?Align.Left:Align.Right);
            float pitch=TownPitch;
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var p=new Vector2(cx+(i-(Game.Towns.Count-1)*.5f)*pitch,line);
                if (!LowView && Hitbox(TownPin(p),play.Mode==Tool.Select?Action.Town:Action.Block,null,i))
                    hint=TownHint(Game.Towns[i]);
                bool threatened=guide && objective.defend && objective.town==Game.Towns[i] && objective.town.Owner==play.ViewerAlliance;
                TownDiamond(i,p,Signs.Middle,threatened:threatened);
                if (expanded) TownProgress(Game.Towns[i],p.x-13,p.y+13,26);
            }
            if (!TwoScores)
            {
                if (!expanded) Game.TownForecast(townRates,play.View.RevealEnemies);
                ArmyScores(box,hot,townRates);
            }
            else if (guide) ScoreAdvice(box);
            else
            {
                int goal=Game.Rules.TownTarget;
                int lead=Game.OwnScore-Game.FoeScore;
                string standing=Mathf.Max(Game.OwnScore,Game.FoeScore)>=goal ? TownOutlook(0,0) :
                    Join(lead==0 ? "Tied" : lead>0 ? "Ahead" : "Behind"," · Goal ",Number(goal));
                Text(Upper(standing),cx,box.yMax-box.height*.22f,Letters.Small,plain,align:Align.Center,max:box.width-2*Gap);
            }
            if (expanded) TownStrip();
        }

        float TownPitch => Points(36,28);
        float ScoreTall => Points(56,40);

        (string label,string key) PauseAction => !play.Lan.Active ? (play.Paused ? "Resume" : "Pause",Shortcut(Action.Pause)) :
            play.Paused && play.Lan.Hosting ? ("Resume for everyone",Shortcut(Action.Pause)) :
            !play.Paused && play.Lan.OneSide ? ("Pause for everyone",Shortcut(Action.Pause)) :
            play.Lan.VotingOnPause ? (play.Lan.MyVote==0 ? ("Vote yes",Shortcut(Action.Pause)) : ("Vote recorded",null)) :
            play.Lan.VoteId!=0 ? ("Finish the speed vote first",null) :
            (play.Paused ? "Vote to resume" : "Vote to pause",Shortcut(Action.Pause));

        string SpeedLabel(int step) => step==0 ? "0.5×" : Phrase("{0}×",step);

        string SpeedHint(int step)
        {
            string rate=SpeedLabel(step);
            if (play.Lan.Guest)
            {
                if (step==play.SpeedStep) return Join("Current speed   ",rate);
                if (play.Lan.VoteId==0) return Join("Call a vote for ",rate,play.Paused ? " on resume" : "");
                if (play.Lan.VotingOnPause || (int)play.Lan.ProposedRate!=step) return "Finish the current vote first";
                return play.Lan.MyVote==0 ? Join("Vote yes for ",rate) : "Vote recorded";
            }
            return Join(play.Paused ? "Set resume speed to " : "Play at ",rate);
        }

        void Playback(Rect bar)
        {
            bool paused=play.Paused;
            var pause=new Rect(bar.x,bar.y,TopTall,TopTall);
            CommandState(pause,Hitbox(pause,Action.Pause,PauseAction.label,shortcut:PauseAction.key),paused);
            Sign(paused?"play":"pause",pause.center,Signs.Small,white);
            string steps=Join(Shortcut(Action.Speed,-1)," ",Shortcut(Action.Speed,1));
            var track=new Rect(pause.xMax,bar.y,bar.xMax-pause.xMax,bar.height);
            CommandState(track,Hitbox(track,Action.Block,Join("Change speed   ",steps)),false);
            Text(SpeedLabel(play.SpeedStep),track.center.x,track.center.y,Letters.Body,white,align:Align.Center);
        }

        void RateOptions() => RateOptions(SpeedChoices);

        void RateOptions(Rect track)
        {
            PanelPlate(track,smoke);
            string steps=Join(Shortcut(Action.Speed,-1)," ",Shortcut(Action.Speed,1));
            // The half-speed label has twice as many characters as the others.
            float pitch=(track.width-12)/(FieldGame.MaxSpeed+1);
            float x=track.x;
            for (int step=0;step<=FieldGame.MaxSpeed;step++)
            {
                var cell=new Rect(x,track.y,step==0?pitch+12:pitch,track.height);
                x=cell.xMax;
                string rate=SpeedLabel(step);
                bool active=step==play.SpeedStep;
                bool over=Hitbox(cell,Action.Speed,null,FieldGame.SpeedChoice(step));
                if (over)
                    hint=Join(SpeedHint(step),Join(" · ",steps,play.Lan.Guest ? " propose speed" : " change speed"),
                        Join(" · ",Shortcut(Action.Speed)),Phrase(play.Lan.Guest ? " proposes 1x or {0}x" : " toggles 1x and {0}x",play.Prefs.Fast.Value));
                CommandState(cell,over,active);
                Text(rate,cell.center.x,cell.center.y,Letters.Body,active || over?white:muted,align:Align.Center);
            }
        }

        const string MapHelp="Map · Towns, control and supply";
        Rect SurveyKeys => new(column.Tabs.x,h-Edge-ControlHeight,column.Tabs.width,ControlHeight);
        internal Rect LayerBox
        {
            get
            {
                float height=(Survey?4:5)*ControlHeight;
                if (Survey) return new Rect(TabRow.x,TabRow.y-Gap-height,TabRow.width,height);
                // It folds out under the corner map, over the tabs, and beside it where the window ends there.
                var under=new Rect(TabRow.x,InsetFrame.yMax+Gap,TabRow.width,height);
                if (under.yMax>h-Edge) under.position=new Vector2(under.x-Gap-under.width,InsetFrame.y);
                return under;
            }
        }

        void InsetControls()
        {
            var frame=Survey?SurveyKeys:Grow(chart,CornerPad);
            Plate(frame,smoke,rim);
            Hitbox(Survey?frame:InsetFrame,Action.Block);
            if (!Survey) return;
            float pitch=frame.width/3;
            Rect Key(int index) => new(frame.x+index*pitch,frame.y,pitch,frame.height);
            var depot=Game.Own.Depot;
            var baseHint=Join(depot.Name," · ",StockReport(depot),Join(" · ",Skirmish.RadioName(Game.NetworkTier)));
            MapKey(Key(0),"hq",Action.LocateBase,Game.Sites.IndexOf(depot),baseHint);
            MapKey(Key(1),"chart",Action.MapOptions,0,"Map layers",LayersOpen || Pinned!=MapLayer.Field);
            MapKey(Key(2),"radio",Action.RadioRange,0,RadioRange?"Hide radio range":"Show radio range",RadioRange);
        }

        // Drawn after the land, so they win over it.
        void CornerTools()
        {
            var plate=MapTools;
            Plate(plate,smoke,rim);
            var first=new Rect(plate.x,plate.y,MapTool,MapTool);
            var last=new Rect(plate.xMax-MapTool,plate.yMax-MapTool,MapTool,MapTool);
            if (!play.Watching)
            {
                MapKey(first,"chart",Action.MapOptions,0,"Map layers",LayersOpen || Pinned!=MapLayer.Field);
                var middle=plate.center;
                if (plate.width>plate.height) Block(middle.x,plate.y+Gap,Hairline,plate.height-2*Gap,rim);
                else Block(plate.x+Gap,middle.y,plate.width-2*Gap,Hairline,rim);
            }
            MapKey(last,"expand",Action.Chart,0,MapHelp);
        }

        void MapKey(Rect r,string icon,Action action,int id,string help,bool active=false)
        {
            Debug.Assert(Mathf.Min(r.width,r.height)*Scale>31.9f || r.height>=32,"Map control too small");
            bool hot=Hitbox(r,action,help,id);
            CommandState(r,hot,active);
            Sign(icon,r.center,Signs.Small,white);
        }

        void LayerOptions()
        {
            var box=LayerBox;
            PanelPlate(box,smoke);
            Row(0,"enemybase","Enemy base",Action.Enemy,play.NextRival,false,RivalBaseHint,Shortcut(Action.Enemy));
            for (int i=1;i<layers.Length;i++)
            {
                bool pinned=FieldLayer==(MapLayer)i;
                Row(i,i==1?"town":"box",pinned?Join("Unpin ",layers[i]):layers[i],pinned?Action.PinLayer:Action.MapLayer,
                    pinned?0:i,pinned,i==1?"Who holds which ground":"Check ammunition and send trucks");
            }
            Row(3,"radio","Radio range",Action.RadioRange,0,RadioRange,RadioRange?"Hide radio range":"Show radio range");

            if (!Survey)
            {
                var depot=Game.Own.Depot;
                Row(4,"hq","Headquarters",Action.LocateBase,Game.Sites.IndexOf(depot),false,Join(depot.Name," · ",StockReport(depot)));
            }

            void Row(int n,string sign,string label,Action action,int id,bool on,string help,string key=null)
            {
                var r=new Rect(box.x,box.y+n*ControlHeight,box.width,ControlHeight);
                bool hot=Hitbox(r,action,help,id,key);
                CommandState(r,hot,on);
                Sign(sign,new Vector2(r.x+Gap+Cell(Signs.Middle)*.5f,r.center.y),Signs.Middle,on?friendlyMark:paper);
                Text(label,r.x+2*Gap+Cell(Signs.Middle),r.center.y,Letters.Body,hot?white:paper);
                if (key!=null) KeyLabel(key,r.xMax-Edge,r.center.y);
            }
        }

        void DrawerMap(Rect body,float top,float width)
        {
            chart=new Rect(body.x,top,width,width*.8f);
            BaseReport(new Rect(chart.xMax+8,chart.y,body.xMax-chart.xMax-8,chart.height));
        }

        Color32 TabFace(Rect cell,Action action,int id,bool selected,string help)
        {
            bool hot=ChoiceFace(cell,action,id,selected,help);
            return hot ? white : selected ? white : paper;
        }

        void PanelTab(Rect r,string label,Action action,int id,bool selected) =>
            Text(label,r.center.x,r.center.y,Letters.Body,TabFace(r,action,id,selected,null),Type.Heavy,Align.Center,max:r.width-7);

        (string hold,string clock) DeliveryTiming => Game.Sites[0].Lost ? ("HQ lost","OFFLINE") :
            Game.Inbound.Blocked ? ("Convoy blocked","BLOCKED") : (null,Minutes(Game.Inbound.Remaining));

        void BaseReport(Rect r)
        {
            var depot=Game.Own.Depot;
            var (hold,time)=DeliveryTiming;
            var head=new Rect(r.x,r.y,r.width,r.height*.57f);
            if (Hitbox(head,Action.LocateBase,null,Game.Sites.IndexOf(depot)))
            {
                Paint(head,raised);
                hint=Join(Join(depot.Name," · ",StockReport(depot)),Phrase(" · {0} queued",Game.Own.QueueDepth(depot)),
                    depot==Game.Sites[0]?Join(" · ",hold??Join("Delivery in ",TimeLabel.Seconds(Game.Inbound.Remaining))):null);
            }
            Text(depot.Name,r.x+8,head.y+15,Letters.Body,white,Type.Heavy,max:r.width-16);
            NetworkLabel(Game.NetworkTier,r.x+8,head.center.y,paper);
            int stores=Game.ReportedStores(depot);
            AmmoLabel(stores<0?"No report":Phrase("{0} ammo",stores),r.x+8,head.yMax-14,r.width-16,muted);
            if (Game.OwnDesk.Fatalities>0)
                Code(Phrase("{0} KIA",Game.OwnDesk.Fatalities),r.xMax-6,head.yMax-14,white,Letters.Small,Align.Right);
            var inbound=Game.Inbound;
            var clock=new Rect(r.x,head.yMax+3,r.width,r.yMax-head.yMax-3);
            string fleetSize=Phrase(inbound.Fleet==1?"{0} truck":"{0} trucks",inbound.Fleet);
            if (Hitbox(clock,Action.Delivery))
            {
                Paint(clock,raised);
                hint=hold!=null ? Join(hold," · No deliveries until then") :
                    Join(fleetSize,Join(" · Next delivery in ",TimeLabel.Seconds(inbound.Remaining)),
                        Join(" · then another after ",TimeLabel.Seconds(inbound.FollowingGap)," · "),
                        Game.CheckRecruit(Game.Own,Role.Hauler,true,null,out _).Error ?? "Upgrade the convoy at HQ for faster deliveries");
            }
            string leg=hold!=null || !inbound.Visible ? fleetSize :
                inbound.State==Freight.Unloading ? "Unloading" : inbound.State==Freight.Homebound ? "Returning" : "Inbound";
            Text(leg,r.x+8,clock.center.y-10,Letters.Body,muted,max:r.width-16);
            Code(time,r.x+8,clock.center.y+9,hold!=null?white:white,Letters.Body);
            Block(r.x,r.yMax-3,r.width,3,steel);
            Block(r.x,r.yMax-3,r.width*inbound.CycleProgress,3,hold!=null?muted:paper);
        }

        // Ask the simulation for the wording only when its inputs change.
        readonly ((int supplies,int people,int sites,bool cutOff)? key,OrderCheck result,OrderCheck? conversion)[] buildChecks=
            new ((int,int,int,bool)?,OrderCheck,OrderCheck?)[Blueprint.Catalog.Length];
        readonly ((int supplies,int people,Site source,int depth,int fleet,bool ordered,bool paused,int second)? key,OrderCheck result)[] recruitChecks=
            new ((int,int,Site,int,int,bool,bool,int)?,OrderCheck)[Profile.Orders.Length+3];
        readonly ((Site source,int second)? key,bool watched)[] exitChecks=new ((Site,int)?,bool)[Profile.Orders.Length];

        internal (OrderCheck result,OrderCheck? conversion) BuildQuote(Blueprint plan)
        {
            var type=plan.Type;
            ref var check=ref buildChecks[(int)type];
            var key=((int)Game.Supplies,Game.Personnel,Game.Own.Works.Count,Game.Own.Sites[0].Lost);
            if (check.key!=key || Blueprint.Of(type).Base && Game.Supplies>=plan.Cost && Game.Personnel>=plan.Staff)
                check=(key,Game.CheckBuild(Game.Own,type),plan.CanRefit ? OrderCheck.Cost(Game.Own,plan.ConversionCost,plan.ConversionStaff) : null);
            return (check.result,check.conversion);
        }

        string ConversionPrice(Blueprint plan) => plan.UpgradeOf!=null ?
            Phrase("Upgrade an MG nest · {0} supplies",plan.ConversionCost) : Phrase("Click a house to convert · {0} supplies, 1 person",plan.ConversionCost);

        string BuildEstimate(Blueprint plan,float length=0,Vector2? site=null)
        {
            var crew=play.HandCrew(plan.Type) ?? play.Excavator;
            var time=Game.BuildTimes(plan.Type,length,crew,site??Vector2.positiveInfinity,
                site.HasValue?play.Conversion:null,site.HasValue?play.BuildYaw:0,play.Selection,site.HasValue?play.PreviewRoute:null);
            string Estimate(int seconds) => Join("~",ReportStamp(seconds),plan.Line && length==0?"/m":null);
            if (!site.HasValue) return Join(Estimate(time.squad)," on site");
            if (crew==null || !Game.BuildsByHand(plan.Type,crew)) return Estimate(time.alone);
            string choice=Join("Digger ",Estimate(time.alone)," · ",Join(crew.Call," ",Estimate(time.squad)));
            return time.squad<time.alone ? Join(choice," · Save ",Estimate(time.alone-time.squad)) : choice;
        }

        string MoreRecruits(Blueprint plan) =>
            Phrase(" · +{0} recruits per truck",Force.DraftFor(Game.Own.Beds+plan.Beds)-Game.Own.Draft);

        void BuildHelp(Blueprint plan,OrderCheck result,OrderCheck? conversion,int index)
        {
            var type=plan.Type;
            bool convertOnly=result.Shortage && conversion is { Success:true };
            bool blocked=!result.Success;
            string description=plan.Description;
            string detail=BuildEstimate(plan);
            if (plan.Beds>0) detail=Join(detail,MoreRecruits(plan));
            string action=play.HandCrew(type)!=null && type!=Works.Trench ?
                (plan.Line ? "Drag a line and the squad builds it by hand." : "Click the ground and the squad builds it by hand.") :
                plan.Line ? "Click here, then drag a line on the ground" :
                Blueprint.Of(type).Ring ? "Click the ground to build it. Send soldiers in when you like." :
                "You can build it anywhere your builders can get to";
            string extra=null;
            if (type is Works.Depot or Works.Outpost)
                description=Join(Phrase("{0} ammo. ",plan.StockGoal),description);
            if (conversion is OrderCheck fit)
            {
                extra=Blueprint.Of(type).UpgradeOf!=null || fit.Success && !blocked ? ConversionPrice(plan) :
                    Join("Or use a house · ",OrderCost(plan.ConversionCost,1),fit.Success?null:" · ",fit.Error);
                if (convertOnly) action=Join("In the open · ",result.Warning);
            }
            if (Game.Own.Faction==Faction.Union && type is Works.Outpost or Works.ForwardBase or Works.Depot)
            {
                string bonus=Join(Phrase("With supplies and no enemy near, crews build {0}% faster",Game.Own.WorkshopPercent),
                    Phrase(" within {0} m. Digging is not faster.",Game.Own.ResupplyReach));
                if (extra==null) extra=bonus;
                else description=Join(description," ",bonus);
            }
            if (Blueprint.Of(type).Base && Game.Own.NetworkTier<2)
                action=Game.Own.NetworkTier==0 ? Phrase("Units over {0} m apart share what they see",VoiceMetres) : "Orders and reports arrive faster";
            if (result.Shortage && !convertOnly)
            {
                action=Join(result.Warning," · Waits for the next trucks");
                extra??=OrderCost(plan.Cost,plan.Staff);
            }
            if (blocked) action=plan.CanRefit ? Join("Not yet · ",result.Error," to build") : result.Error;
            OrderHelp(plan.Name,detail,description,action,extra,blocked || convertOnly,key:OrderKey(index));
        }

        string SquadWeapons(Profile unit,Faction faction)
        {
            var kit=InfantryKit.For(faction);
            string gun=unit.Family==Role.Guard ? IssuedWeapon(unit,faction,0) : kit.SquadGun.Name;
            string second=unit.Family==Role.Guard ? IssuedWeapon(unit,faction,3) : gun;
            string guns=unit.Guns==1 ? gun : gun==second ? Join("2 × ",gun) : Join(gun," and ",second);
            return Join(Number(unit.Members-unit.Guns)," × ",kit.Rifle.Name,Join(" and ",guns));
        }

        internal string UnitDescription(Profile unit,Faction? equipment=null)
        {
            var faction=equipment ?? Game.Own.Faction;
            if (unit.Family is Role.Tank or Role.IFV)
            {
                var hull=unit.VehicleFor(faction);
                string gun=Phrase("{0} mm gun",hull.MainCaliber);
                int missiles=hull.MissileCapacity+hull.SpareMissiles;
                if (unit.Family==Role.Tank) return faction switch
                {
                    Faction.Union=>Join(gun," and three machine guns. It reloads faster than any other tank. ",
                        Phrase("Trophy stops up to {0} missiles in flight.",VehicleCrew.TrophyLoad)),
                    Faction.Frontier=>Join(gun,Phrase(", two machine guns and {0} missiles for targets past ",missiles),
                        Metres(VehicleLibrary.AutocannonRange),". It has to stop to fire and reload them, and it reverses slowly."),
                    Faction.China=>Join(gun," and two machine guns. It is the fastest tank. The roof gunner sits in the open."),
                    Faction.FreeTowns=>Join(gun," and two machine guns. It reloads slowly and has weaker armour, so hit tanks from the side.")
                };
                string reach=Join(Phrase("{0} anti-tank missiles that reach ",missiles),Metres(VehicleLibrary.ArmorRange));
                return faction switch
                {
                    Faction.Union=>Join(gun,", machine gun and ",reach,
                        ". It has to stop to fire them, and to reload after every two."),
                    Faction.Frontier=>Join(Phrase("{0} and 100 mm guns, machine gun and ",hull.MainCaliber),reach,
                        ". It has to stop to fire and reload them. Two passengers fire machine guns to the front."),
                    Faction.China=>Join(gun,", machine gun and ",reach," and carries no spares. It has to stop to fire them."),
                    Faction.FreeTowns=>Join("Twin ",Phrase("{0} mm anti-aircraft guns and a machine gun. ",hull.MainCaliber),
                        "Strong against infantry and light vehicles. The gunners sit in the open.")
                };
            }
            var kit=InfantryKit.For(faction);
            if (unit.Raid)
                return Join(InfantryKit.RaidTeam(faction).unit,". ",unit.Description," Includes a machine gun and a marksman.");
            if (unit.Family==Role.Sniper)
                return Join(PairRoles(unit),". ",Join(kit.Marksman.Name,Phrase(" · {0} rounds. ",kit.Marksman.Capacity)),unit.Description);
            if (unit.Family==Role.Line && !unit.Unarmed)
            {
                string weapons=SquadWeapons(unit,faction);
                return Join(weapons,". ",faction switch
                {
                    Faction.Union=>Join(kit.Sight," rangefinder · ",Phrase("{0}-round magazine.",kit.Rifle.Capacity)),
                    Faction.Frontier or Faction.FreeTowns=>Join(kit.Sight," · ",Phrase("{0}-round squad gun.",kit.SquadGun.Capacity)),
                    Faction.China=>Join(kit.Sight," sight · Squad gun takes rifle magazines.")
                });
            }
            if (unit.Family==Role.Guard)
                return Join(SquadWeapons(unit,faction),". ",unit.Description);
            if (unit.AntiTankLauncher)
            {
                string escort=faction==Faction.FreeTowns ? " town guard and a volunteer protect it." : " gunner and a rifleman protect it.";
                return Join(kit.Launcher.Name,faction switch
                {
                    Faction.Union=>". The missile steers itself, so the team can move once it has fired. It hits from above. ",
                    Faction.Frontier=>". The team has to stay still and see the target until the missile hits. ",
                    Faction.China=>". The rocket is not guided, so fire at vehicles that stand still. ",
                    Faction.FreeTowns=>". It has to get close and hit the side. "
                },IssuedWeapon(unit,faction,1),escort);
            }

            if (unit.Family==Role.Hauler && VehicleLibrary.For(unit,faction).FieldStation)
                return Join(Phrase("Parked off the road with ammunition on board, it gives first aid and radio within {0} m.",Game.Own.TruckReach),
                    Phrase(" Carries {0} ammo.",unit.Cargo));
            return unit.Description;
        }

        string ConvoyHint()
        {
            int fleet=Game.Own.PlannedFleet+1;
            int extra=DeliverySchedule.WaitingStores(fleet)-DeliverySchedule.WaitingStores(fleet-1);
            return Join(Join(ConvoyName(fleet)," · "),Join("Deliveries every ",TimeLabel.Seconds(Game.Inbound.IntervalFor(fleet))),
                extra>0 ? Phrase(" · +{0} supplies each time",extra) : null,". The truck already on its way is not faster.");
        }

        // The training card asks as well, before the drawer is drawn.
        internal (OrderCheck result,Site source,int depth,int price,int staff) RecruitQuote(
            Profile unit,bool fleet=false,bool ordered=false,Site supplyTo=null,bool mounted=false)
        {
            var role=unit.Family;
            var f=Game.Own;
            // A helicopter queues at the operational pad chosen by the rule.
            // A change of pad need not change the base, staff or supplies.
            if (unit.Helicopter)
            {
                if (NeedsPad(unit))
                {
                    var pair=Game.CheckPadFor(f,unit,out var both);
                    return (pair,null,0,both.craft.cost,both.craft.staff);
                }
                var result=Game.CheckRecruit(f,role,false,null,out var order);
                return (result,order.source,order.depth,order.cost,order.staff);
            }
            var source=f.ProductionSite(out int depth,fleet,supplyTo);
            var offer=f.RecruitOffer(unit,fleet,mounted);
            int planned=fleet ? f.PlannedFleet : role==Role.Specialist ? f.Built : offer.staff;
            var key=((int)Game.Supplies,Game.Personnel,
                source,depth,planned,ordered,supplyTo?.Priority==Urgency.Paused,Game.Ticks/Production.TicksPerSecond);
            int slot=mounted ? Profile.Orders.Length+2 : supplyTo!=null ? Profile.Orders.Length+1 : fleet ? Profile.Orders.Length : unit.OrderId;
            ref var check=ref recruitChecks[slot];
            if (check.key!=key) check=(key,Game.RecruitBill(f,unit,fleet,supplyTo,out _,mounted));
            return (!fleet && check.result.Success && ExitsWatched(unit,source) ? check.result.Watched : check.result,source,depth,offer.cost,offer.staff);
        }

        // No helipad stands and none is on order: this one is placed first.
        bool NeedsPad(Profile unit) => unit.Helicopter && Game.PadFor(Game.Own) is (null,null);

        // Asked once a second, each unit on a tick of its own so that no frame pays for the whole drawer.
        bool ExitsWatched(Profile unit,Site source)
        {
            ref var exit=ref exitChecks[unit.OrderId];
            var key=(source,(Game.Ticks+unit.OrderId)/Production.TicksPerSecond);
            if (exit.key!=key) exit=(key,Game.ExitsWatched(Game.Own,source,unit));
            return exit.watched;
        }

        string RecruitHint(OrderCheck check,string help) =>
            check.Warning==null ? help : Join(check.Warning," · ",help);

        void RecruitHelp(Profile unit,int index,bool mounted)
        {
            var role=unit.Family;
            var f=Game.Own;
            string name=unit.NameFor(f.Faction);
            var entry=ManualOrders(unit,mounted:mounted);
            var last=entry.last;
            int bases=f.Bases;
            var (check,source,depth,price,staff)=RecruitQuote(unit,mounted:mounted);
            bool blocked=!check.Success;
            bool watched=check.Warning!=null;
            string action=check.Error;
            if (watched) action=depth>0 ? Phrase("Queue #{0}",depth+1) : "Order";
            else if (!blocked) action=NeedsPad(unit) ? "Click, then click where its helipad goes" : unit.Helicopter && Game.PadFor(f).coming!=null ? "Click to order · Waits for the helipad" : depth>0 ? Phrase("Click to queue · #{0}",depth+1) : "Click to order";
            if (check.Success) action=RecruitHint(check,bases==1 || source==null ? action : Join(action," at ",source.Name));
            string extra=null;
            if (entry.first is Production first)
            {
                // The oldest purchase sets progress. A refund always removes the newest,
                // including when the player has switched deployment bases in between.
                var (seconds,hold)=f.DispatchEstimate(first);
                string state=first.Pad!=null ? Join(Production.WaitsForPad," · ",Minutes(seconds)) : first.Left<=0 ? BlockReason(first) :
                    hold ?? (first.Waiting ? Join("Waiting · ",Minutes(seconds)) : Percent(first.Progress));
                string queue=Phrase("{0} queued · ",entry.count);
                if (bases==1 || last.Pad!=null)
                    extra=Join(queue,state,entry.count==1?". Right-click cancels it":". Right-click cancels the last one");
                else
                    extra=Join(Join(queue,BaseLabel(first.Source)," · ",state),". Right-click to cancel the last one at ",
                        BaseLabel(last.Source),Join(" · ",RefundAmount(last)));
            }
            else if (NeedsPad(unit)) extra=Join("The helipad costs ",OrderCost(Blueprint.Of(Works.Helipad).Cost,Blueprint.Of(Works.Helipad).Staff)," on top");
            else if (check.Shortage) extra=Join(OrderCost(price,staff)," · You can pay in ",Minutes(f.PaidIn(price,staff)));
            OrderHelp(name,null,UnitDescription(unit),action,extra,blocked || watched,unit,mounted?null:OrderKey(index),mounted);
        }

        string OrderKey(int index) => Keys && index<10 ? Number((index+1)%10) : null;

        // Compare only alternatives offered by this army.
        Profile OrderPeer(Profile unit)
        {
            Role role=unit.Family;
            if (Profile.Battery(role))
            {
                foreach (var choice in Cards)
                {
                    var other=Profile.Orders[choice.Id];
                    if (other!=unit && Profile.Battery(other.Family)) return other;
                }
                return null;
            }
            Role peer=role switch
            {
                Role.Tank or Role.AFV or Role.Warden=>Role.IFV,
                Role.IFV=>Game.Own.LightTransport,
                Role.AFT10 or Role.SPG9=>Role.Tank,
                Role.Line or Role.Sniper=>Role.Guard,
                Role.Specialist=>Role.Line,
                Role.Guard=>Role.Line,
                Role.AntiArmor=>Role.Mortar,
                Role.Mortar=>Role.AntiArmor,
                _=>role
            };
            return peer==role || !Game.Own.Offers(peer)?null:Profile.Roster[(int)peer];
        }

        // The enemy a unit is meant for and the one to keep it away from: examples from
        // the public roster, independent of contacts and fog.
        static (Role target,Role danger)? Match(Role role,Force rival) => role switch
        {
            Role.Tank=>(Role.IFV,Role.AntiArmor),
            Role.IFV=>(rival.LightTransport,Role.Tank),
            Role.AFV or Role.Warden=>(Role.Line,Role.AntiArmor),
            Role.SPG9 or Role.AFT10 or Role.AntiArmor=>(Role.Tank,Role.Guard),
            Role.Line=>(Role.AntiArmor,Role.Guard),
            Role.Guard=>(Role.Line,Role.IFV),
            Role.Sniper=>(Role.Guard,Role.IFV),
            Role.Himars=>(Role.Hauler,Role.AntiArmor),
            Role.AirDefense=>(Role.Apache,Role.Line),
            Role.Apache=>(Role.Tank,Role.AirDefense),
            _=>Profile.Indirect(role) ? (Role.Guard,Role.Tank) : null
        };

        // Only what neither the card nor the unit's own sentence says. The range stands
        // first, so two units are compared in one column.
        (string first,string second) OrderFacts(Profile unit)
        {
            var faction=Game.Own.Faction;
            var role=unit.Family;
            if (unit.Gunship)
            {
                var craft=unit.VehicleFor(faction);
                Debug.Assert(craft.MainCaliber>0 || craft.MissilesOnly,"Attack helicopter has no listed weapon");
                string missiles=Phrase("{0} missiles",craft.MissileCapacity);
                if (craft.MissilesOnly) return (missiles,null);
                int rockets=0;
                foreach (var mount in craft.Secondary) if (mount.Weapon==Weapon.Cannon) rockets+=mount.Gun.Capacity;
                string gun=Phrase("{0} mm gun",craft.MainCaliber);
                return (rockets>0 ? Join(gun,Phrase(", {0} rockets",rockets)) : gun,missiles);
            }
            int seats=unit.SeatsFor(faction);
            string other=role switch
            {
                Role.Mortar or Role.Badger=>Phrase("{0} shells per salvo",unit.MissionRounds),
                Role.SPG9=>"Recoilless gun",
                Role.Mole=>unit.CardName(faction),
                _=>seats>0 ? Phrase("{0} seats",seats) : null
            };
            string reach=Profile.Indirect(role) || role==Role.AFT10 ? MissionReach(unit,faction) :
                Profile.IsLauncher(role) ? Metres(LauncherSpec.For(faction,role).Range) :
                role is Role.Drone or Role.Sniper || unit.DirectRange<=0 ? null : Metres(unit.DirectRange);
            return reach==null ? (other,null) : (Join("Range ",reach),other);
        }

        const float HelpRow=32;
        float HelpHeight(Profile unit) => 55+(OrderFacts(unit).first!=null ? HelpRow : 0)+
            (Match(unit.Family,Game.Own)!=null ? HelpRow : 0);

        void CompareOrder(Rect r,Profile unit,bool selected,string key=null,bool mounted=false)
        {
            var f=Game.Own;
            var role=unit.Family;
            float left=r.x+17,middle=r.center.x+14,y=r.y+27;
            UnitSign(unit,new Vector2(r.x+39,y),Signs.Large,selected?friendlyMark:muted);
            string duration=TimeLabel.Seconds(Skirmish.Duration(role));
            float right=r.xMax-17-KeySpace(key);
            Text(unit.OrderName(f.Faction,mounted),r.x+73,y-1,Letters.Head,selected?white:muted,Type.Heavy,
                max:right-r.x-83-Length(duration,Letters.Body));
            Code(duration,right,y,muted,Letters.Body,Align.Right);
            if (key!=null) KeyLabel(key,r.xMax-17,y);
            var (first,second)=OrderFacts(unit);
            if (first!=null)
            {
                y+=HelpRow;
                Text(first,left,y,Letters.Body,paper,max:middle-left-10);
                Text(second,middle,y,Letters.Body,paper,max:r.xMax-middle-12);
            }
            var rival=RivalAt(play.NextRival);
            if (Match(role,rival) is not (Role target,Role danger)) return;
            y+=HelpRow;
            Text("Against",left,y,Letters.Body,muted);
            UnitSign(Profile.Roster[(int)target],new Vector2(left+Length("Against",Letters.Body)+32,y),Signs.Large,friendlyMark);
            Text("Avoid",middle,y,Letters.Body,muted);
            UnitSign(Profile.Roster[(int)danger],new Vector2(middle+Length("Avoid",Letters.Body)+32,y),Signs.Large,enemyMark);
        }

        float LinePitch(Letters size) => Mathf.Max(19,Tall(size)+2);

        // Wrap against the actual atlas advances. Spans avoid allocating a substring
        // for every line when a shortage, refund or base changes. With parts, a line breaks at a dot if it
        // holds one, and the dot goes.
        float WrappedCopy(System.ReadOnlySpan<char> text,float width,float x=0,float y=0,Color32 color=default,Letters size=Letters.Body,float? pitch=null,Type type=Type.Book,bool parts=false)
        {
            if (text.IsEmpty) return 0;
            var face=widths[(int)type];
            float advance=0,height=0,em=Tall(size)/48;
            float line=pitch ?? LinePitch(size);
            int start=0,space=-1,part=-1;
            bool dot=false;
            for (int i=0;i<=text.Length;i++)
            {
                int end=i;
                if (i<text.Length)
                {
                    if (text[i]!=' ') dot=text[i]=='·';
                    else (space,part)=(i,dot && parts ? i : part);
                    advance+=face[Index(text[i])]*em;
                    if (advance<=width || space<=start || parts && text[i] is ' ' or '·') continue;
                    end=i=part>start ? part : space;
                    while (parts && text[end-1] is ' ' or '·') --end;
                }
                if (color.a!=0)
                    TextSpan(text.Slice(start,end-start),x,y+height+line*.5f,size,color,type,Align.Left,0,width);
                height+=line;
                start=i+1;
                advance=0;
            }
            return height;
        }

        (float x,float width) BesideOrders(float preferred)
        {
            float width=Mathf.Min(preferred,orderBounds.x-Edge-Gap);
            return (orderBounds.x-Gap-width,width);
        }

        void OrderHelp(string name,string detail,string description,string action,string extra,bool caution,Profile unit=null,string key=null,bool mounted=false)
        {
            var (x,width)=BesideOrders(Mathf.Max(OrderWidth,Tall(Letters.Body)*22));
            float inner=width-32;
            bool separate=detail!=null && Length(name,Letters.Head,Type.Heavy)+Length(detail,Letters.Body)+KeySpace(key)+Gap>inner;
            var peer=unit==null?null:OrderPeer(unit);
            float single=unit==null?40+(separate?WrappedCopy(detail,inner):0):HelpHeight(unit);
            float second=peer==null?0:HelpHeight(peer);
            float copy=WrappedCopy(description,inner)+WrappedCopy(action,inner)+WrappedCopy(extra,inner)+36;
            float bottom=FootTop-Gap;
            float ceiling=Mathf.Max(RailTop,objectiveBounds.yMax);
            bool paired=peer!=null && single+second+copy<=bottom-ceiling;
            float head=single+(paired?second:0);
            float height=head+copy;
            float top=orderBounds.y;
            if (TrainingVisible) top=Mathf.Max(top,TrainingBounds.yMax+Gap);
            float y=Mathf.Clamp(top,ceiling,Mathf.Max(ceiling,bottom-height));
            // Read-only help must never intercept a card or field click.
            HelpPlate(new Rect(x,y,width,height));
            if (unit!=null)
            {
                CompareOrder(new Rect(x,y,width,single),unit,true,key,mounted);
                if (paired)
                {
                    Block(x+16,y+single,inner,Hairline,fieldRule);
                    CompareOrder(new Rect(x,y+single,width,second),peer,false);
                }
            }
            else
            {
                Text(name,x+16,y+21,Letters.Head,white,Type.Heavy,max:inner-KeySpace(key));
                if (key!=null) KeyLabel(key,x+width-16,y+21);
                if (separate) WrappedCopy(detail,inner,x+16,y+36,muted);
                else Text(detail,x+width-16-KeySpace(key),y+21,Letters.Body,muted,align:Align.Right);
            }
            y+=head+4;
            x+=16;
            y+=WrappedCopy(description,inner,x,y,paper);
            Block(x,y+8,inner,Hairline,fieldRule);
            y+=WrappedCopy(action,inner,x,y+16,caution?white:friendlyMark);
            WrappedCopy(extra,inner,x,y+18,muted);
        }

        void OrderResource(string glyph,string value,float x,float y)
        {
            float sign=Cell(Signs.Small);
            Sign(glyph,new Vector2(x+sign*.5f,y),Signs.Small,muted);
            Text(value,x+sign+6,y,Letters.Body,plain);
        }

        void OrderPrice(float x,float y,string cost,int staff,MissingResource missing,float right=0)
        {
            const int gap=2;
            float sign=Cell(Signs.Small);
            bool low=missing==MissingResource.Supplies;
            if (cost!="Free" && cost!="Max")
            {
                Sign("box",new Vector2(x+sign*.5f,y),Signs.Small,low?shortfall:muted);
                x+=sign+gap;
            }
            Text(cost,x,y,Letters.Body,low?shortfall:white);
            if (staff==0) return;
            low=missing==MissingResource.Personnel;
            Sign("people",new Vector2(right-Length(Number(staff),Letters.Body)-gap-sign*.5f,y),Signs.Small,low?shortfall:muted);
            Text(Number(staff),right,y,Letters.Body,low?shortfall:white,align:Align.Right);
        }

        // An overhead miniature of the same earth bank, open entrances and
        // mast as the field model. The rectangular bunker art is retired here.
        void RingPortrait(Vector2 center,float size)
        {
            var edge=new Color32(191,168,124,255);
            var shade=new Color32(93,75,55,255);
            var floor=new Color32(48,41,35,255);
            Vector2 At(float angle,float distance) => center+
                new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)*.62f)*size*distance;
            for (int i=0;i<Skirmish.PostRingSides;i++)
            {
                float step=2*Mathf.PI/Skirmish.PostRingSides;
                float t=step*i+.15f;
                Stroke(At(t,.34f),At(t+step,.34f),size*.14f,floor);
                Stroke(At(t,.23f),At(t+step,.23f),size*.044f,shade);
                if (i%6==0) continue;
                var a=At(t,.42f);
                var b=At(t+.92f*step,.42f);
                Stroke(a,b,size*.077f,shade);
                var up=Vector2.up*size*.039f;
                Stroke(a-up,b-up,size*.057f,edge);
            }
            Stroke(center,center-Vector2.up*size*.34f,2,paper);
            Block(center.x,center.y-size*.34f,size*.2f,size*.1f,friendlyMark);
        }

        // Where the panels will be this frame, before anything is drawn.
        internal readonly List<Group> rosterUnits=new();
        // Everything of one kind stands together: what fights on wheels and tracks and in the air, the dearest first, then the soldiers, and
        // last who drives, digs and carries. A low window that can't show them all still shows the tanks.
        static readonly System.Comparison<Group> ByKind=static (a,b) =>
        {
            static int Class(Group g) => g.Stats.Human ? 1 : g.Role is Role.Mole or Role.Hauler or Role.Ambulance or Role.Workshop ? 2 : 0;
            int apart=Class(a)-Class(b);
            if (apart==0 && !a.Stats.Human) apart=b.Stats.CostFor(b.Equipment)-a.Stats.CostFor(a.Equipment);
            if (apart==0) apart=(int)a.Role-(int)b.Role;
            return apart!=0 ? apart : a.Id-b.Id;
        };
        // Keep the follow caption below the town progress bars and above incoming messages.
        float TrafficTop => objectiveBounds.yMax+VoteSpace;
        bool PersonCard => !play.Following && !ExpandedMap && !OrdersOpen && play.SelectedPerson>=0 && play.Selection.Count==1 && play.First.Stats.Human;
        void Measure()
        {
            rosterUnits.Clear();
            if (!play.Watching)
                foreach (var g in Units) if (g.Party<0 && !g.Stats.Attached && !g.Archived(Game.Ticks)) rosterUnits.Add(g);
            rosterUnits.Sort(ByKind);
            int count = rosterUnits.Count;
            var first = play.First;
            if (first!=detailGroup) detailGroup=null;
            card=panel=orderRow=offerCell=default;
            selectionInfo=default;
            DisplayedCare=null;
            if (Station!=null) MeasureStation();
            else if (first!=null && play.Mode!=Tool.Build) MeasureSelection(first);
            dockedStation=Station;
            rosterPage.Measure(this,first);
            if (Game.Rules.Towns && ScoreOpen) MeasureTownStrip();
            objectiveBounds=new Rect(ObjectiveCenter-ScoreWidth*.5f,0,ScoreWidth,HeaderBottom);
            speedsOpen=new Rect(TimePlate.x+2*TopTall,Edge,SpeedWidth,TopTall).Contains(mouse)
                || speedsOpen && SpeedChoices.Contains(mouse);
            if (ExpandedMap) MeasureChart();
            else if (CornerMap) chart=FieldInset;
            // Keep the gap between the unit count and the first row live during a hover.
            bool reach=unitsButton.Contains(mouse) || quickRoster.width>0 &&
                Rect.MinMaxRect(quickRoster.x,unitsButton.yMax,quickRoster.xMax,quickRoster.yMax).Contains(mouse);
            quickRoster=default;
            int places=count+StripTail;
            bool show=play.Prefs.Roster.Enabled && count>0 && !LowView && play.House==null && !play.Training.Active;
            var tile=ArmyPitch;
            if (show && !ExpandedMap && !UnitDetails)
            {
                float room=objectiveBounds.x-Edge-Gap, foot=h*.45f;
                // An open headquarters keeps its side. The units take what it leaves: rows above it, or columns beside it.
                if (Station!=null && stationLeft) foot=Mathf.Min(foot,stationPanel.y-Gap);
                else if (Station!=null) room=Mathf.Min(room,stationPanel.x-Edge-Gap);
                int columns=Mathf.Clamp((int)(room/tile.x),Station==null ? Mathf.Min(places,4) : 1,Mathf.Min(places,ArmyColumns));
                int rows=Mathf.Clamp((int)((foot-NewsTop)/tile.y),1,(places+columns-1)/columns);
                // Beside the panel it needs room for one unit, or the tile for the rest, behind the groups.
                if (Station==null || columns*rows>StripTail && columns*tile.x<=room && NewsTop+tile.y<=foot)
                    quickRoster=new Rect(Edge,NewsTop,columns*tile.x,rows*tile.y);
            }
            else if (show && Survey && reach && play.Mode==Tool.Select && !UnitDetails)
            {
                int columns=Mathf.Clamp((int)((StoresPlate.xMax-objectiveBounds.xMax-Gap)/tile.x),2,Mathf.Min(places,ArmyColumns));
                int lines=Mathf.Min(2,(places+columns-1)/columns);
                quickRoster=new Rect(StoresPlate.xMax-columns*tile.x,StoresPlate.yMax+Gap,columns*tile.x,lines*tile.y);
            }
            orderBounds=OrdersOpen?column.Page(Tiles,Tab==InfantryTab):default;
            if (panel.width>0 && OnArmyStrip())
            {
                selectionInfo.OnStrip=true;
                float removed=panel.height-OrderTall;
                panel.yMin+=removed;
                card.yMin+=removed;
            }
            MeasureMore(first);
            MeasureMessages();
            fieldControls=OrdersOpen?orderBounds:companyHidden?column.Numbers:Drawer;
        }

        void ToolIcon(Rect rect,string sign,Action action,string help)
        {
            bool hot=Hitbox(rect,action,help,shortcut:action==Action.Chart?Shortcut(Action.Chart):action==Action.Back?"Esc":null);
            if (hot) Paint(Grow(rect,-2),fieldHover);
            Sign(sign,rect.center,Signs.Middle,hot?white:plain);
        }

        const string TankPolicy="Auto fires Punch at vehicles and Blast at people. When one runs out, it uses the other.";

        static bool ReportsAmmo(Group g) => g!=null && g.Ready && !g.Pending && g.ReportedAt>=0 &&
            g.Reports is { Length:>0 } && g.Reports[0].At>=0 &&
            (Profile.IsLauncher(g.Role) || !g.Stats.Human && g.AmmoCapacity>0);

        string AmmoReadout(Group g)
        {
            if (!ReportsAmmo(g)) return null;
            ref readonly var lead=ref g.Reports[0];
            if (Profile.IsLauncher(g.Role) && (lead.Recovered || lead.Condition is Condition.Dead or Condition.Unable))
                return "Nobody can fire the launcher";
            if (g.Role==Role.SPG9) return Join("HEAT ",Number(lead.Ammo-lead.BlastAmmo),"   HE ",Number(lead.BlastAmmo));
            if (g.Role==Role.AFT10) return Join("Missiles ",Pair(lead.Ammo,g.Stats.StoresFor(g.Equipment)));
            if (g.Stats.Gunship || g.Stats.AirLauncher)
            {
                var (stock,capacity)=g.ReportedAmmo;
                return stock<0 ? null : Join(g.Stats.AirLauncher || g.Vehicle.MissilesOnly?"Missiles ":"Rounds ",Pair(stock,capacity));
            }
            if (g.Role==Role.Tank)
                return Join("Punch ",Number(lead.Ammo-lead.BlastAmmo),"   Blast ",Number(lead.BlastAmmo));
            var (rounds,full)=g.RoundsOf(0);
            return Join(g.Stats.AntiTankLauncher?"Launcher ":"Rounds ",Pair(rounds,full));
        }

        // The crew reports one total per weapon type, even for guns at different stations.
        static (int mounts,int stock,int capacity) SecondaryRounds(Group g,Weapon weapon)
        {
            int count=0,capacity=0;
            foreach (var gun in g.Vehicle.Secondary)
                if (gun.Weapon==weapon)
                {
                    count++;
                    capacity+=gun.Gun.Capacity;
                }
            if (count==0 || !CrewReported(g)) return (count,-1,capacity);
            ref readonly var report=ref g.Reports[0];
            return (count,StationStock(report,weapon),capacity);
        }

        static int StationStock(in PersonReport report,Weapon weapon) => weapon switch
        {
            Weapon.MountedGun=>report.MachineGunRounds,
            Weapon.Cannon=>report.AuxRounds,
            Weapon.Launcher=>report.Missiles,
            Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun or Weapon.Autocannon=>-1
        };

        string VehicleAmmoHint(Group g)
        {
            if (!CrewReported(g)) return "No report";
            if (g.Stats.Helicopter && g.AmmoCapacity==0)
                return Join("Flare bursts ",Pair(FlaresLeft(g),VehicleCrew.FlareLoad));
            string text=g.Role==Role.Tank ? TankPolicy : UnitStores(g);
            ref readonly var report=ref g.Reports[0];
            var vehicle=g.Vehicle;
            var belts=SecondaryRounds(g,Weapon.MountedGun);
            var aux=SecondaryRounds(g,Weapon.Cannon);
            if (g.Role==Role.Tank && Game.EquipmentFaction(g)==Faction.Union)
                text=Join(text," · Trophy ",Number(VehicleCrew.TrophyLoad-report.Crew.InterceptorsSpent));
            if (belts.mounts>0) text=Join(text," · MG ",Pair(belts.stock,belts.capacity));
            if (vehicle.MissileCapacity>0 && !vehicle.MissilesOnly)
            {
                text=Join(text," · Missiles ",Number(report.Missiles));
                if (vehicle.SpareMissiles>0) text=Join(text," ready + ",Number(report.SpareMissiles)," spare");
            }
            if (aux.mounts>0) text=Join(text,g.Stats.Helicopter?" · Rockets ":" · 100 mm ",Pair(aux.stock,aux.capacity));
            if (g.Stats.Helicopter) text=Join(text," · Flare bursts ",Pair(FlaresLeft(g),VehicleCrew.FlareLoad));
            if (vehicle.SmokeBanks>0) text=Join(text," · Smoke ",Pair(vehicle.SmokeBanks-report.Crew.SmokeSpent,vehicle.SmokeBanks));
            return text;
        }

        static string AmmoAlert(int stock,int capacity) => capacity>0 && stock==0 ? "Out of ammo" :
            Group.LowSupply(stock,capacity) ? "Low ammo" : null;

        static string StockAlert(Group g)
        {
            if (!g.Ready || g.Pending || g.ReportedAt<0) return null;
            if (ReportsAmmo(g))
            {
                var rounds=g.ReportedAmmo;
                if (AmmoAlert(rounds.stock,rounds.capacity) is string alert) return alert;
            }
            var (stock,capacity)=g.ReportedSupply;
            if (capacity==0 || stock<0) return null;
            if (stock==0) return g.Stats.Human?"Out of ammo":"Empty";
            return Group.LowSupply(stock,capacity)?"Low stock":null;
        }

        // The same report drives the card, the mixed strip, the field and the alert rail.
        (string text,string sign) UnitTrouble(Group g,bool fire)
        {
            if (g.ReportedAt<0 || g.Safe || g.LostAt>=0) return default;
            if (g.Present==0 && g.Wounded>0) return ("Need aid","litter");
            if (tracks[g.Id].Fault.drive is string drive) return (drive,"damage");
            if (g.PinnedDown) return ("Pinned","pinned");
            if (g.Ready && g.EmptyAmmo) return ("Out of ammo","ammo");
            if (fire) return ("Under fire","bearing");
            if (g.Stats.Helicopter && FlaresLeft(g)==0) return ("No flares","ammo");
            if (g.WorkBlocked || OrderProblem(g)) return (g.WorkBlocked ? "Held up" : MessageTime(g),"failed");
            if (StockAlert(g) is string stock && (g.Stats.Human || ReportsAmmo(g))) return (stock,"ammo");
            return default;
        }

        void UnitBadge(Group g,Rect badge,bool active)
        {
            bool key=play.NumberSelects(g);
            if (key) Border(badge,active?white:fieldRule,Hairline);
            Code(g.Number,badge.center.x,badge.center.y,active?white:key?white:muted,Letters.Body,Align.Center);
        }

        // A call like "Tank 01" still needs the model name on a Frontier card.
        string RoleLabel(Group g)
        {
            string name=g.Stats.CardName(Game.EquipmentFaction(g));
            return g.Call.StartsWith(name,System.StringComparison.Ordinal) &&
                (g.Call.Length==name.Length || g.Call[name.Length]==' ') ? null : name;
        }

        // The strip and the shortcut both follow the last report, including units beyond the visible tiles.
        internal (string reason,bool blocked) RosterWait(Group g)
        {
            if (!g.Ready || g.Pending || g.ReportedAt<0 || g.LostAt>=0 || g.Surrendered ||
                g.Party>=0 || g.Stats.Attached || g.Side!=Game.Viewer) return default;
            if (OrderProblem(g)) return (g.Feedback,true);
            if (g.Holding) return default;
            if (g.WorkBlocked || g.Busy && g.WorkPaused) return (g.Activity,true);
            g.DescribeActivity(out var detail,showCondition:false);
            if (detail==Group.ActivityDetail.TrenchBlocked || detail==Group.ActivityDetail.Trench && g.Trench.unassigned>0)
                return (Activity(g),true);
            // It has stood a while with something to do right here, whatever its order says. Told to hold fire, it leaves the
            // enemy alone because the player said so.
            if (play.Undone(g) is string job && !(job=="enemy" && Game.Sections(g.Side)[g.Id].HoldFire)) return (job switch
            {
                "enemy"=>"Standing with an enemy in reach", "open streets"=>"Standing in a town with streets to take",
                _=>"Standing while comrades nearby are under fire"
            },true);
            if (detail!=Group.ActivityDetail.Idle || g.Reserved || g.Posted || g.OnMission ||
                g.UnderFire || g.FireFrom!=0 || g.PinnedDown || g==play.EvacuationCarrier) return default;
            var team=Game.Sections(g.Side)[g.Id];
            if (team.SuppressArea.HasValue || team.ForcedTarget.HasValue || Game.WatchingDrone(team) ||
                Profile.Indirect(g.Role) && (team.PackUntil>Game.Ticks || team.LaidAt>Game.Ticks)) return default;
            // Whoever stands in a town and can hold it has a job.
            if (Game.Rules.Towns && Town.Holds(g,Game.Ticks) && play.TownAt(g.Position)!=null) return default;
            return ("No orders",false);
        }

        // Under the mouse itself, or among all who wait while the mouse is on their tile.
        bool Lit(Group g) => play.Hovered==g || hover.action==Action.NextWaiting && RosterWait(g).reason!=null;

        internal Group NextWaiting(Group current)
        {
            int start=current?.Id+1 ?? 0;
            for (int i=0;i<Units.Count;i++)
            {
                var unit=Units[(start+i)%Units.Count];
                if (RosterWait(unit).reason!=null) return unit;
            }
            return null;
        }

        bool RosterHit(Rect row,Group g)
        {
            if (!Hitbox(row,Action.Group,null,g.Id)) return false;
            string action=play.First==g && play.Selection.Count==1 ? g.Stats.PilotsDrone && g.Scouting ? "Click to go to the drone" : "Click to go there" :
                play.NumberSelects(g) ? Join("Select with ",g.Number) : "Click to select";
            hint=g.Riding!=null ? Join(g.Call," aboard ",g.Riding.Call," · Click, then tell them where to go once they are out") :
                Join(g.Call," · ",ReportLabel(g.ReportedAt),Join(" · ",action));
            if (RosterWait(g).reason is string reason) hint=Join(g.Call," · ",reason);
            if (VeteranLeader(g)) hint=Join(hint,VeteranRadio);
            return true;
        }

        // Age since observation, including transit time. Receipt does not
        // make an old roll call current again.
        internal int ReportAge(int at) => Mathf.Max(0,(Game.Ticks-at)/20);
        string ReportLabel(int at) => at<0 ? "NO REPORT" :
            ReportAge(at)==0 ? Join("REPORT <",TimeLabel.Seconds(1)) : Join("REPORT ",TimeLabel.Seconds(ReportAge(at))," AGO");

        static bool OrderProblem(Group g) => !g.Pending && g.Commandable && g.Issued>0 && g.Feedback!=null && g.Details.Pause!=OrderPause.Guiding &&
            g.Reply is OrderReply.Refused or OrderReply.Unreachable or OrderReply.Short or OrderReply.HeldUp;

        // A new order can be in transit while the last report still describes the old one.
        internal static string StopReason(Group g)
        {
            if (g.Pending || !g.Commandable || g.LostAt>=0 || g.Surrendered || g.ReportedAt<0) return null;
            if (OrderProblem(g)) return g.Feedback;
            return ReportedPause(g);
        }

        static string ReportedPause(Group g) => g.Details.Pause==OrderPause.Guiding ? null : g.PauseReason;

        // A missile hits before the radio has told of the halt for it. This one halt is read off the field, where everybody sees the missile fly.
        internal string MissileHalt(Group g)
        {
            var team=Game.Sections(g.Side)[g.Id];
            return team.PausedFor==OrderPause.Guiding && Game.SteeringMissile(team.Leader) ? OrderPause.Guiding.Reason() : null;
        }

        bool AwaitingReply(Group g) => g.Pending && Game.Desk(g.Side).Net?.Confirmed(g)!=true;

        // The selected unit's task as the player reads it everywhere: an order
        // still on the radio, or one the unit could not carry out, needs attention.
        // The reply note is dropped rather than shrinking the line where it does not fit.
        internal string TaskLine(Group g,float width,out bool waiting,Letters size=Letters.Body)
        {
            if (g.Riding!=null || g.Boarding!=null)
            {
                waiting=AwaitingReply(g);
                return Activity(g);
            }
            waiting=true;
            if (AwaitingReply(g))
            {
                string task=Activity(g);
                string line=Join(task," · Waiting for an answer");
                return Length(line,size)<=width ? line : task;
            }
            if (OrderProblem(g))
                return g.Reply==OrderReply.HeldUp && g.Trench.posted>0 ? Activity(g) : g.Feedback;
            waiting=false;
            return Activity(g);
        }

        // Compact cards share one line for the reply, supply warning and task.
        // The expanded card has its own supply readout.
        void TaskSummary(Group g,float x,float y,float width,Letters size,Align align=Align.Left)
        {
            string task=TaskLine(g,width,out bool waiting,size);
            bool passenger=g.Riding!=null || g.Boarding!=null;
            string alert=waiting || passenger || g.Wounded>0 ? null : StockAlert(g);
            var tint=OrderProblem(g) ? white : waiting || alert!=null ? white : g.ActiveOrder || g.Wounded>0 || g.Damaged ? UnitTint(g) : muted;
            Text(waiting || passenger ? task : alert??task,x,y,size,tint,align:align,max:width);
        }

        string OrderInfo(Group g)
        {
            string state=Activity(g);
            if (AwaitingReply(g))
            {
                int wait=ReportAge(g.OrderedAt);
                state=Join(state,wait==0 ? " · Waiting for an answer" : Join(" · No answer for ",TimeLabel.Seconds(wait)));
            }
            else
            {
                if (g.ToldToHold) state=Join(state," · Holds until you order something else");
                if (!g.Pending && g.Issued>0 && g.Feedback!=null && g.Reply!=OrderReply.Acknowledged)
                    state=Join(state," · Last answer: ",g.Feedback);
            }
            if (g==play.First && selectionInfo.HeldStreet is string street)
                state=Join(state," · Holds ",street);
            string age=ReportLabel(g.ReportedAt);
            if (g.ReportedAt>=0 && g.ReceivedAt-g.ReportedAt>=20)
                age=Join(age," (",TimeLabel.Seconds((g.ReceivedAt-g.ReportedAt)/20)," on the way)");
            string title=RoleLabel(g) is string name ? Join(g.Call," · ",name) : g.Call;
            if (Profile.Indirect(g.Role)) title=Join(title," · ",MissionReach(g.Stats,g.Equipment));
            else if (g.Role==Role.Drone) title=Join(title," · ",DroneReach);
            else if (g.Role==Role.Sniper && SpecialistStatus(g)==null)
                title=Join(title," · ",Metres(Game.Sections(Game.Viewer)[g.Id].People[0].Range));
            return Join(title," · ",state,Join(" · ",age));
        }

        string PersonName(in PersonReport p) => Join(p.Grade," ",p.Name);

        // A replacement takes the job of the slot, even when another member leads.
        internal string MemberJob(Profile member) => member.JobFor(Game.Own.Faction);

        string PairRoles(Profile unit) => Join(MemberJob(unit.Member(0))," + ",MemberJob(unit.Member(1)));

        // Covering fire includes both bursts and the pauses between them.
        const string Covering="Covering";
        static (string word,string sign) FireActivity(in PersonReport p) =>
            p.Suppressing ? (Covering,"spray") : p.Reloading ? ("Reloading","reload") :
            p.Firing ? ("Firing","burst") : default;

        internal static string Status(in PersonReport p,bool showReady=true) => p.Condition==Condition.Dead ? p.Recovered?"Returned":"KIA" :
            p.Duty==Duty.Evacuated ? p.Dragging?"Dragged":"Carried" : p.Condition==Condition.Unable ? "Down" :
            p.Transferring ? "Transfer" : p.HeldUp ? "Held up" :
            p.Pinned ? "Pinned" : FireActivity(p).word is string action ? action : p.FindingWay ? "Finding a way" : p.Smoking ? "On break" :
            p.Entry.Active && p.Building<0 ? "At door" :
            p.IndoorPosition!=null && p.Duty is Duty.Moving or Duty.Holding ? p.IndoorPosition :
            p.Duty switch
            {
                Duty.Carrying => p.Dragging?"Dragging":"Carrying", Duty.Assisting => p.Approaching?"To aid":"Helping",
                Duty.SeekingShelter => "To cover",
                Duty.Working => "Working", Duty.Holding => "At post", Duty.Resting => "Resting",
                Duty.Returning when p.Condition!=Condition.Injured => "Returning",
                Duty.Moving or Duty.Returning => p.Running ? "Running" : p.Stance==Stance.Prone ? "Crawling" :
                    p.Stance==Stance.Crouch ? "Low move" : p.Condition==Condition.Injured ? "Limping" : "Moving",
                Duty.Recovering => "Recovery",
                _ => p.Condition==Condition.Injured ? "Hurt" : p.Condition==Condition.Exhausted ? "Winded" :
                    p.InTrench ? p.Vigil switch { Vigil.Watching=>"On watch", Vigil.Alert=>"Alert", Vigil.Resting=>"Resting", _=>"In trench" } : p.Stance==Stance.Prone ? "Prone" : p.Stance==Stance.Crouch ? "Crouched" : p.Sheltered ? "In cover" : showReady ? "Ready" : null
            };

        Color32 StatusTint(in PersonReport p) => p.Recovered ? muted : p.Condition is Condition.Unable or Condition.Dead ? white :
            p.Condition is Condition.Injured or Condition.Exhausted || p.HeldUp || p.Pinned || p.Entry.Active ||
                p.Duty is Duty.SeekingShelter or Duty.Carrying or Duty.Assisting ? white : friendlyMark;

        static readonly string[] temperNames=System.Enum.GetNames(typeof(Disposition));

        string KitLine(in PersonReport p)
        {
            string gear=p.Kit.Load switch
            {
                FieldLoad.NoPack=>"No rucksack", FieldLoad.NoBelt=>"No belt",
                FieldLoad.NoVest=>Game.Own.FreeTowns ? "No jacket" : "No vest", _=>"Full kit"
            };
            string item=p.Kit.Issued switch
            {
                Special.Smoke=>p.Kit.Spent ? "Smoke grenade used" : "Smoke grenade",
                Special.Dressing=>p.Kit.Spent ? "Dressing used" : "Field dressing",
                Special.Thermos=>p.Kit.Spent ? "Empty thermos" : "Thermos",
                Special.MapCase=>"Map case", Special.Rope=>"Rope", _=>null
            };
            return item==null ? gear : Join(gear," · ",item);
        }

        string Posture(in PersonReport p)
        {
            if (p.Condition==Condition.Dead) return null;
            if (p.Condition==Condition.Unable) return p.AidSeconds>0 ?
                Join("Aid within ",TimeLabel.Seconds(p.AidSeconds)) : p.AidPercent>0 ? Phrase("Aid {0}%",p.AidPercent) : "Bleeding stopped";
            if (p.AidPercent>0) return Phrase("Recovery {0}%",p.AidPercent);
            string pose=p.Stance==Stance.Prone ? "Prone" : p.Stance==Stance.Crouch ? "Crouched" : "Upright";
            return p.Building>=0 ? Join(pose," · inside") : p.Sheltered ? Join(pose," · cover") : pose;
        }

        struct SelectionReadout
        {
            public bool Infantry, MixedFire, Support, Battery, Vehicle, OnStrip;
            public (bool hold,bool suppress,Sighting? target,bool area)? Fire;
            public int Orderable, Awaiting, Seats, Passengers, Boarding, Riding, PassengerGroups;
            public int? Stance, Tempo; // -1 means automatic, null means the orders differ.
            public Town HeldTown;
            public int HeldBlock;
            public string StreetMove, VehicleNote, VehicleRounds;
            public bool BothVehicleRows => VehicleNote!=null && VehicleRounds!=null;
            public string HeldStreet => HeldTown?.BlockName(HeldBlock);
            public int NextPosture => Stance is int stance && stance<(int)Siltline.Stance.Prone ? stance+1 : -1;
            public bool FireRow => Fire is { } order && (MixedFire || order.target.HasValue || order.suppress);
        }

        SelectionReadout selectionInfo;
        float VehicleNoteHeight => selectionInfo.BothVehicleRows ? Mathf.Max(MemberRow,Tall(Letters.Body)+Hairline) : 0;
        // A crew of two leaves a spare row under the ammunition.
        float DetailsHeight => play.Selection.Count>6 ? 184 : play.Selection.Count==1 && play.First.Stats.Human ? 178 :
            selectionInfo.BothVehicleRows ? 156+VehicleNoteHeight+(CrewRows(play.First)-2)*MemberRow : 156;

        void MeasureSelection(Group first)
        {
            if (PersonCard)
            {
                MeasurePanel(RowsAbove());
                return;
            }
            ref var info=ref selectionInfo;
            // A pair can reach the ordered block before the leader crosses.
            // Keep the sign with the men and credit the street from their roll call.
            if (play.Selection.Count==1 && (first.Stats.Human || Town.Holds(first,Game.Ticks)) && first.Ready && !Game.Rules.Contest.Pickup)
                foreach (var town in Game.Towns)
                {
                    int block=town.HeldBlock(first,Game.Ticks,out _);
                    if (town.IsGoal(block))
                    {
                        info.HeldTown=town;
                        info.HeldBlock=block;
                    }
                    if (first.EnRoute && !first.Pending && first.Order==Intent.Move &&
                        town.BlockAt(first.Destination) is >=0 and int destination && town.IsGoal(destination))
                    {
                        string name=town.BlockName(destination);
                        string move=Join(block==destination?"At ":"To ",name);
                        info.StreetMove=Length(move,Letters.Body,Type.Heavy)<=139?move:name;
                    }
                }
            if (UnitDetails && !SeveralSelected && !first.Stats.Human)
            {
                info.VehicleNote=VehicleNote(first);
                if (!Profile.Battery(first.Role)) info.VehicleRounds=AmmoReadout(first);
            }
            info.Support=ShowSupport(first);
            info.Battery=info.Support && Profile.Battery(first.Role);
            ReadOrders(ref info);
            info.Vehicle=!SeveralSelected && !first.Stats.Human && info.Orderable>0;
            if (info.Passengers>0 && play.Selection.Count==1)
                foreach (var group in Units) if (group.Riding==first) ++info.PassengerGroups;
            MeasurePanel(RowsAbove());
        }

        void ReadOrders(ref SelectionReadout info)
        {
            foreach (var unit in play.Selection)
            {
                if (!Game.CanDirect(unit)) continue;
                ++info.Orderable;
                if (AwaitingReply(unit)) ++info.Awaiting;
                if (unit.Riding!=null) { ++info.Riding; continue; }
                if (unit.Seats>0 && !Game.Evacuating(unit))
                {
                    info.Seats+=unit.Seats;
                    info.Passengers+=Game.SeatsUsed(unit);
                    info.Boarding+=Game.SeatsReserved(unit);
                }
                if (!info.MixedFire && Game.CanControlFire(unit))
                {
                    var team=Game.Sections(Game.Viewer)[unit.Id];
                    bool area=team.SuppressArea.HasValue, suppress=area || team.SuppressionOrdered;
                    if (info.Fire is { } firstOrder)
                        info.MixedFire=firstOrder.hold!=team.HoldFire || firstOrder.suppress!=suppress ||
                            firstOrder.target?.Key!=team.ForcedTarget?.Key || firstOrder.area!=area;
                    else info.Fire=(team.HoldFire,suppress,team.ForcedTarget,area);
                }
                if (!unit.Stats.Human) continue;
                int tempo=(int)Game.TempoOf(unit);
                if (!info.Infantry) info.Tempo=tempo;
                else if (info.Tempo!=tempo) info.Tempo=null;
                if (!info.Infantry || info.Stance.HasValue)
                {
                    int choice=Game.Posture(unit) is Stance stance ? (int)stance : -1;
                    if (!info.Infantry) info.Stance=choice;
                    else if (info.Stance!=choice) info.Stance=null;
                }
                info.Infantry=true;
            }
        }

        void SelectionDetails(Rect r,Group g)
        {
            PanelPlate(r,smoke);
            r=Grow(r,-8);
            var key=new Rect(r.xMax-85,r.y+4,77,32);
            ToolIcon(new Rect(key.xMax-36,key.y,36,key.height),"close",Action.ToggleUnit,"Hide unit details");
            if (play.Selection.Count>1) Several(r,key);
            else Unit(r,g,key);
        }

        string SeatLabel(int used,int capacity,int inbound) =>
            Join("Seats ",Pair(used,capacity),inbound>0 ? Phrase("  ·  {0} boarding",inbound) : null);

        string BoardHint(Group vehicle)
        {
            if (vehicle.Seats==0) return Join(vehicle.Call,"  ·  Crew only. Right-click to move here.");
            var (fit,total,error,_)=play.BoardSquads(vehicle,issue:false);
            if (vehicle==play.EvacuationCarrier) return Join(vehicle.Call," · ",error);
            string action=fit==0 ? error : fit==total ? "Right-click to board" :
                Join("Right-click to board ",Pair(fit,total)," squads");
            return Join(action,"  ·  ",vehicle.Call,
                Join("  ·  ",SeatLabel(Game.SeatsUsed(vehicle),vehicle.Seats,Game.SeatsReserved(vehicle))));
        }

        void Passengers(Rect box,Group vehicle)
        {
            int columns=PassengerColumns;
            float width=box.width/columns,height=box.height/PassengerRows;
            Debug.Assert(width>=32 && height>=32,"Passenger controls need separate click targets");
            var all=new Rect(box.x,box.y,width,height);
            bool over=Hitbox(all,Action.SelectRiders,"Select all squads aboard",vehicle.Id);
            CommandState(all,over,false);
            var tint=over?white:plain;
            if (Length("Aboard",Letters.Body,Type.Heavy)+Gap<=width)
                Text("Aboard",all.center.x,all.center.y,Letters.Body,tint,Type.Heavy,Align.Center);
            else Sign("people",all.center,Signs.Middle,tint);
            int i=1;
            foreach (var squad in Units)
            {
                if (squad.Riding!=vehicle) continue;
                var tile=new Rect(box.x+i%columns*width,box.y+i/columns*height,width,height);
                bool hot=RosterHit(tile,squad);
                CommandState(tile,hot,false);
                bool name=tile.width>=96;
                UnitSign(squad.Stats,new Vector2(name?tile.x+17:tile.center.x,tile.center.y),Signs.Middle,friendlyMark);
                if (name) Text(squad.Call,tile.x+34,tile.center.y,Letters.Body,hot?white:paper,Type.Heavy,max:tile.width-36);
                ++i;
            }
            Debug.Assert(i==selectionInfo.PassengerGroups+1 && i<=PassengerRows*columns,"Passenger tiles overflow the strip");
        }

        string UnloadHelp => play.Selection.Count==1 && play.First.Stats.Helicopter && play.First.Reports[0].FlightHeight>0
            ? "Hover and let the soldiers down on ropes" : "Stop and let all out";

        string VehicleLoad(Group g)
        {
            var (stock,capacity)=VisibleSupply(g);
            return stock<0 ? null : Join(g.Role==Role.Hauler?"Ammo ":"Cargo ",Pair(stock,capacity));
        }

        void FireOrders(Rect row,bool hold,bool suppress,Sighting? target)
        {
            bool picking=play.Mode==Tool.ForceTarget;
            bool shared=!selectionInfo.MixedFire && !picking;
            var key=new Rect(row.x,row.y,Points(96,80),row.height);
            var description=new Rect(key.xMax+4,row.y,row.xMax-key.xMax-12,row.height);
            float available=description.width;
            OrderButton(key,Action.ClearFire,0,"Forget the target and fire by themselves again",false,white,4);
            string state=picking ? "Pick an enemy" : selectionInfo.MixedFire ? "Mixed orders" : hold ? null :
                selectionInfo.Fire?.area==true ? "Keeping heads down" : suppress ? "Firing fast" : "Automatic";
            if (shared && target is Sighting seen)
            {
                string reason=seen.At<Game.Ticks || !play.View.InSight.Contains(seen.Key) ? "Last seen" : play.Selection.Count==1 ?
                    FireStatus(play.First,seen.Key,seen.Vehicle,seen.Position,seen.FlightHeight) : "Target set";
                string detail=Join(ContactName(seen),"  ·  ",reason);
                state=Length(detail,Letters.Body,Type.Heavy)<=available ? detail :
                    Length(reason,Letters.Body,Type.Heavy)<=available ? reason : "Target set";
                if (Hitbox(description,Action.Block,detail)) hint=detail;
            }
            Text(state,description.x,description.center.y,Letters.Body,picking || selectionInfo.MixedFire ? white : paper,Type.Heavy,max:available);
        }

        void OrderButton(Rect r,Action action,int id,string help,bool active,Color32 normal,float inset)
        {
            int key=action==Action.Inspect ? 0 : id;
            string shortcut=Shortcut(action,key);
            if (action==Action.Posture && shortcut==null && id==selectionInfo.NextPosture &&
                selectionInfo.Passengers==0 && play.FloorAtPointer==null) shortcut=Shortcut(Action.CyclePosture);
            bool hot=Hitbox(r,action,help,id,shortcut);
            CommandState(r,hot,active);
            FlashKey(r,action,id);
            string label=BattleKeys.Caption(action,key);
            if (Length(label,Letters.Body)>r.width-inset) label=BattleKeys.Caption(action,key,true);
            Text(label,r.center.x,r.center.y,Letters.Body,active?friendlyMark:hot?white:normal,align:Align.Center,max:r.width-inset);
        }

        internal bool SupportsRange(Group g) => ShowSupport(g) && (g.Role!=Role.Drone || g.Scouting || SupportPoint(g)!=null);
        bool ShowSupport(Group g) => play.Selection.Count==1 && play.SelectedPerson<0 &&
            Game.CanOrder(g) && (Profile.Indirect(g.Role) || g.Role is Role.Drone or Role.Sniper || Profile.IsLauncher(g.Role));

        string Activity(Group g,bool brief=false)
        {
            if (g==play.EvacuationCarrier)
            {
                if (!g.Disabled) return brief ? "To HQ" : Phrase("Group {0} aboard · Return to HQ",Game.EvacuationLoad);
                return Join(Phrase("Group {0} aboard",Game.EvacuationLoad),brief?" · ":" · Disabled at ",GridName(g.Position));
            }
            var label=DisplayFacts(g.DescribeActivity(out var detail,seen:Game.OwnGoing(g),stalks:Game.OwnStalk(g)));
            if (g.Riding!=null && g.Pending)
            {
                if (g.Order==Intent.Garrison && g.Target>=0) return Join("Taking ",Game.Structures[g.Target].Name," on exit");
                if (g.TrenchPosts!=null) return "Taking trench on exit";
                if (g.Order==Intent.Hold) return "Hold on exit";
                return Join("Sent to ",Game.Location(g.Destination));
            }
            if (g.Riding!=null || g.Boarding!=null) return label;
            if (g.Entry.Active && !g.Pending && g.Ready) return g.Entry.Status;
            var team=Game.Sections(Game.Viewer)[g.Id];
            if (detail==Group.ActivityDetail.HandWork)
                return team.Work?.Type switch
                {
                    Works.Trench => "Digging",
                    Works.ForwardBase => "Digging in",
                    _ => label
                };
            if (detail is Group.ActivityDetail.Idle or Group.ActivityDetail.Contact && Game.WatchingDrone(team))
                return "Engaging drone";
            if (detail is Group.ActivityDetail.Idle or Group.ActivityDetail.Contact && team.Watching)
                return brief ? "Watching" : "Watching · Can't hurt it";
            if (detail==Group.ActivityDetail.Idle && team.SuppressArea is { } area)
            {
                if (team.Vehicle!=null && Skirmish.RakeRange(team.Leader)==0)
                    return Skirmish.RakeRange(team.Leader,includeHeld:true)>0 ? "Guns switched off" : "No gun ready";
                foreach (ref readonly var p in g.Reports)
                    if (p.Suppressing && p.LastSuppression>=area.since) return "Firing";
                return "Watching the area";
            }
            if (detail==Group.ActivityDetail.TrenchBlocked)
                return brief ? "Held up" : Join(Pair(g.Trench.posted,g.Present)," at posts · Held up");
            if (detail==Group.ActivityDetail.Trench)
            {
                var (posted,unassigned,watch,alert,_)=g.Trench;
                string count=Pair(posted,g.Present);
                bool settled=posted==g.Present;
                if (brief) return alert ? "Trench alert" : unassigned>0 ? "Need posts" :
                    !settled ? Join(count," at posts") : watch>0 ? Phrase("{0} on watch",watch) : "Resting";
                string place=settled?" in trench":" at trench posts";
                if (alert) return Join(count,place," · Alert");
                if (unassigned>0)
                    return Join(count,Phrase(" arrived, {0} unassigned",unassigned));
                if (watch>0)
                    return Join(count,settled?place:" at posts",Phrase(" · {0} on watch",watch));
                return Join(count,place,settled?" · Resting":null);
            }
            if (!Profile.Indirect(g.Role) || g.Pending || !g.Ready || g.Busy || g.Safe || g.Garrison>=0) return label;
            if (team.MissionPause is string pause && (team.Mission!=null || team.LaidAt>=0)) return pause;
            if (team.PackUntil>Game.Ticks) return "Packing up";
            // The crew moving to its individual stations can leave a stale
            // travel report on the desk while the team is already set up.
            if (team.LaidAt<0 || detail!=Group.ActivityDetail.Idle && !g.EnRoute) return label;
            if (Game.Ticks<team.LaidAt) return "Setting up";
            if (team.Mission!=null) return team.Mission.Smoke ? "Laying smoke" : team.Mission.Ordered ? "Fire mission" : "Auto fire";
            if (Profile.Battery(g.Role) && team.NextMortar>Game.Ticks) return "Reloading";
            return team.AvailableRounds>0 ? "Ready" : "Out of rounds";
        }

        // Place crew controls next to the people operating the weapon. This
        // keeps the order bar fixed while laying, aiming and firing.
        // The range readout opens the relevant map or takes the player to the last
        // report. Targeting, flight and crew orders stay on the common command row.
        void Support(Rect r,Group g)
        {
            var team=Game.Sections(Game.Viewer)[g.Id];
            var report=SupportReport(g);
            Action action=report.HasValue ? Action.FindReport : Action.MapLayer;
            string reach,status,help;
            bool warning=false;
            if (Profile.Indirect(g.Role))
            {
                var fire=Game.MissionDisplay(g);
                var mission=team.Mission;
                reach=MissionReach(g.Stats,g.Equipment);
                action=fire.point.HasValue?Action.FindReport:Action.MapLayer;
                status=help=Phrase("{0} per salvo",g.Stats.MissionRounds);
                if (play.Mode==Tool.AimMission) help=CoversDistrict(g) ? DistrictReach : "Inside the dashes is too close, outside the line too far";
                else if (fire.point is Vector2 at)
                {
                    string remaining=team.SendingMission(g) && mission?.Serial!=g.Issued ? "Order sent" :
                        mission!=null && !mission.Effect ? "Ranging" : Phrase("{0} left",mission?.Rounds ?? 0);
                    if (mission!=null && !team.SendingMission(g) && team.MissionPause is string pause)
                    {
                        remaining=pause;
                        warning=true;
                    }
                    status=Join(GridName(at)," · ",remaining);
                    help=Join(MissionLabel(g,team,fire.ordered),status," in this fire mission");
                }
                else if (team.Garrison!=null && team.LaidAt<0) status="Move outdoors";
                else if (team.AvailableRounds==0) { status="Out of rounds"; warning=true; }
                else if (!selectionInfo.Battery && g.EnRoute) status="Stop to set up";
                else if (team.LaidAt>=0 && !g.Holding && team.CanFireMortar &&
                    team.LaidAt<=Game.Ticks && !selectionInfo.Battery) status="Fires when somebody reports a target";
            }
            else if (g.Role==Role.Drone)
            {
                reach=DroneReach;
                if (g.Scouting)
                {
                    if (play.Mode==Tool.DroneStrike) action=Action.MapLayer;
                    string task=team.DroneTask==Patrol.Hover ? "Hover" : team.Drone.Waits && Game.Interference.Jammed(team.Side,team.Drone.GivenCenter) ? "Jammed there, waiting" : "Orbit";
                    if (team.DroneTask!=Patrol.Local && (team.DronePoint-Game.PatrolPoint(team)).sqrMagnitude>1) task="En route";
                    status=Join(task,Phrase(" · {0} in view",droneContacts.Count));
                    help=action==Action.FindReport ? ReportDetail(report.Value) : "Show where it circles";
                }
                else
                {
                    status=g.FlightState switch
                    {
                        DroneState.Launching=>"Launching",
                        DroneState.Recalling=>"Returning to team",
                        DroneState.Diving=>Join(team.DroneTarget<0?"Diving where the target was last seen":"Diving on target"," · ",GridName(team.PatrolCenter)),
                        DroneState.Refitting=>Join("New drone in ",TimeLabel.Seconds(SecondsUntil(team.DroneUntil))),
                        _ when g.Busy=>"Team working",
                        _ when !team.Leader.Mobile=>"The operator is down",
                        _ when team.Garrison!=null && !team.CanScout(Game.Ticks)=> "Needs a roof or an outpost",
                        _ when g.EnRoute=>"Launches when they stop",
                        _=>"Waiting to launch"
                    };
                    if (!report.HasValue) action=Action.Block;
                    help=report is Sighting last ? ReportDetail(last) : "The drone starts when its team stands still outdoors, on a roof or in an outpost.";
                }
            }
            else
            {
                var issue=SpecialistStatus(g);
                reach=g.HasReports && g.Reports[0].At>=0 ? Metres(g.Reports[0].WeaponRange) : "No report";
                status=team.ForcedTarget.HasValue ? "Target set" : report.HasValue ? "Target reported" : "Nobody reports a target";
                warning=issue!=null;
                if (warning) status=team.ForcedTarget.HasValue || report.HasValue ? Join(issue," · ",status) : issue;
                if (!report.HasValue && warning) action=Action.Frame;
                help=team.ForcedTarget is Sighting priority ?
                    Join(issue==null && EscortsOnly(team,priority.Vehicle,priority.Airborne) ?
                        g.Stats.AirLauncher ? "The launcher only fires at aircraft" : "The launcher only fires at vehicles" : "Target"," · ",ContactName(priority)) :
                    report is Sighting lastSeen ? ReportDetail(lastSeen) : issue!=null ? "Click one of the team to see more." :
                    g.Role==Role.Sniper ? PairRoles(g.Stats) : g.Stats.AirLauncher ?
                        "Right-click a flying helicopter to fire at it." : "Right-click a vehicle to fire at it.";
                if (Profile.IsLauncher(g.Role) && AmmoReadout(g) is string ammo) help=Join(ammo," · ",help);
            }

            string label=action switch
            {
                Action.FindReport=>Profile.Indirect(g.Role)?"Find target":"Find report",
                Action.MapLayer=>"Show range", Action.Frame=>"Locate", _=>"Drone"
            };
            string key=action==Action.Block ? null : Shortcut(action==Action.MapLayer?Action.FindReport:action);
            bool hot=Hitbox(r,action,help==status ? Join(label," · ",status) : Join(Join(label," · ",status)," · ",help),shortcut:key);
            if (hot && action!=Action.Block) Paint(r,fieldHover);
            FlashKey(r,action);
            string icon=action switch { Action.FindReport=>"target",Action.Frame=>"locate",Action.Block=>"drones",_=>"range" };
            float inset=Points(12,8), mark=Cell(Signs.Small), left=r.x+inset+mark+Gap;
            Sign(icon,new Vector2(r.x+inset+mark*.5f,r.center.y),Signs.Small,hot?white:paper);
            Text(reach,left,r.center.y,Letters.Body,white);
            Text(status,r.xMax-inset,r.center.y,Letters.Small,warning?white:plain,align:Align.Right,max:r.xMax-inset-left-Length(reach,Letters.Body)-Gap);
        }

        string RivalBaseHint => Join("Enemy HQ · ",Game.Rules.ArmyName(RivalAt(play.NextRival).Side));

        string ContactName(Sighting seen)
        {
            if (seen.ByEar) return seen.Stats.Helicopter ? "Heard rotors" : seen.Shape==Role.IFV ? "Heard tracks" : "Heard an engine";
            int side=Game.ContactSide(seen.Key);
            if (side==0) return "Enemy contact";
            string unit=seen.Stats.NameFor(Game.EquipmentFaction(seen.Key));
            return Join(unit,"  ·  ",Game.Rules.ArmyName(side));
        }

        string ReportDetail(Sighting seen) => Join(ContactName(seen),"  ·  ",Game.Location(seen.Position),
            Join(" · Reported ",TimeLabel.Seconds(ReportAge(seen.At))," ago"));

        int SecondsUntil(int tick) => (tick-Game.Ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond;

        // The selected gun and its visible rack update on launch. Dispatch still uses the radio report.
        internal (int stock,int capacity) SelectedSupply(Group g)
        {
            if (!Profile.Indirect(g.Role)) return VisibleSupply(g);
            int rounds=g.Side==Game.Viewer && g.Ready ? Game.Sections(g.Side)[g.Id].AvailableRounds : -1;
            return (rounds,g.Stats.RoundCapacityFor(g.Equipment));
        }

        internal (int stock,int capacity) VehicleAmmo(Group g) =>
            g.Stats.Cargo>0 ? g.ReportedAmmo : SelectedSupply(g);

        void UnitStock(Rect stock,Group g,int stores,int capacity)
        {
            string alert=Profile.Indirect(g.Role) ? AmmoAlert(stores,capacity) : StockAlert(g);
            bool recipient=Game.CanSupplyGroup(g);
            DisplayedDispatch=false;
            var (label,state,help)=recipient ? TruckAction(null,g) : ("Routes",null,"Click to plan your supply trucks");
            bool over=recipient ? Hitbox(stock,Action.SupplyGroup,help,g.Id) :
                Hitbox(stock,Action.MapLayer,help,(int)MapLayer.Supply);
            if (over) Paint(stock,fieldHover);
            Block(stock.x,stock.y+4,Hairline,stock.height-8,fieldRule);
            Block(stock.xMax,stock.y+4,Hairline,stock.height-8,fieldRule);
            var tint=alert==null?paper:white;
            string load=stores<0?"No report":Pair(stores,capacity);
            float start=stock.x+25, end=stock.xMax-6-Length(load,Letters.Small,Type.Book)-Gap;
            Sign("truck",new Vector2(stock.x+13,stock.center.y),Signs.Middle,DisplayedDispatch?white:tint);
            // Words that don't fit stay in the help.
            string words=state==null ? label : Join(label," · ",state);
            if (Length(words,Letters.Body,Type.Book)>end-start) words=label;
            if (Length(words,Letters.Body,Type.Book)<=end-start) Text(words,start,stock.center.y,Letters.Body,paper,Type.Book);
            Text(load,stock.xMax-6,stock.center.y,Letters.Small,tint,Type.Book,Align.Right);
        }

        string VeteranRadio => Phrase(" · Experienced leader, radio is {0}% faster",Radio.VeteranReduction);

        static bool Veteran(in PersonReport p) => p.Condition!=Condition.Dead && p.Experience>=ServiceRecord.VeteranXP;

        static bool VeteranLeader(Group g) => g.Ready && (uint)g.LeaderSlot<g.Reports.Length &&
            g.Reports[g.LeaderSlot].CanReport && Veteran(g.Reports[g.LeaderSlot]);

        // A sergeant's three stripes sit on the portrait, clear of the health bar.
        void Chevrons(Rect frame) => Chevrons(new Vector2(frame.xMax-10,frame.y+4));

        // The rank of a veteran, its first peak at the point given.
        void Chevrons(Vector2 peak)
        {
            float size=Cell(Signs.Small)/16;
            for (int i=0;i<3;i++)
            {
                var left=peak+new Vector2(-6,3)*size;
                var right=peak+new Vector2(6,3)*size;
                var hem=Vector2.up*(2*size);
                Quad(left,peak,peak+hem,left+hem,white,default);
                Quad(peak,right,right+hem,peak+hem,white,default);
                peak.y+=4*size;
            }
        }

        // The members in the details, squad or crew: a row for each, in two columns.
        const float MemberRow=26, TeamGap=18, StockWidth=236;

        // The state stands whole, the name takes what is left.
        void MemberLine(Rect row,float lead,string name,string state,Color32 tint)
        {
            Text(state,row.xMax-4,row.center.y,Letters.Body,tint,align:Align.Right);
            Text(name,row.x+2+lead,row.center.y,Letters.Body,white,Type.Heavy,max:row.width-6-lead-Length(state,Letters.Body)-Gap);
        }

        string VehicleNote(Group g)
        {
            if (Game.SupplyFor(g) is SupplyLine line)
                return Join(Join(line.Source.Name," to ",line.Destination?.Name??line.Target.Call)," · ",line.Status);
            if (Game.CanHaul(g) && !g.ActiveOrder)
            {
                if (!VehicleLibrary.For(g.Stats,Game.EquipmentFaction(g)).FieldStation)
                    return "Right-click a unit or an outpost and the truck keeps it supplied.";
                return g.FieldStation ? Phrase("Gives first aid and radio within {0} m",Game.Own.TruckReach) :
                    SelectedSupply(g).stock>0 ? "Park it off the road for first aid and radio." : "It needs ammunition on board for first aid and radio.";
            }
            if (g.Feedback==null) return null;
            string activity=TaskLine(g,float.PositiveInfinity,out bool waiting);
            return waiting || g.Feedback==activity ? null : g.Feedback;
        }

        void Unit(Rect r,Group g,Rect key)
        {
            var frame = new Rect(r.x+8,r.y+8,100,100);
            Portrait(Picture(g.Stats),frame.x,frame.y,100,g.Equipment);
            if (VeteranLeader(g)) Chevrons(frame);
            int strength=g.Durability;
            if (strength==1)
                Block(frame.x,frame.yMax-3,frame.width,3,g.Wounded>0 || g.Dead>0?white:friendlyMark);
            else
            {
                float pitch=(frame.width+2)/strength;
                for (int i=0;i<strength;i++)
                    Block(frame.x+i*pitch,frame.yMax-4,pitch-2,4,i<g.Hull ? g.Damaged?white:friendlyMark : ink);
            }
            if (Hitbox(frame,Action.Frame,BattleKeys.Caption(Action.Frame),shortcut:Shortcut(Action.Frame)))
            {
                if (!g.Stats.Human) hint=Join("Focus · ",UnitDescription(g.Stats,Game.EquipmentFaction(g)),
                    Phrase(" · Crew has {0} XP",g.Reports[0].Experience));
                else if (g.Ready) hint=Join(hint," · Earns XP by reporting enemies and by building");
                if (VeteranLeader(g)) hint=Join(hint,VeteranRadio);
            }
            NetworkLabel(g.Radio,frame.x+2,frame.yMax+13,muted);
            if (Hitbox(new Rect(frame.x,frame.yMax,frame.width,26),Action.Block)) hint=RadioHelp(g);
            float left = r.x+120, right=r.xMax-Gap;
            UnitBadge(g,new Rect(left,r.y+11,22,22),true);
            string call = g.Call;
            var (stores,capacity)=SelectedSupply(g);
            float nameX=left+38+Length(call,Letters.Head,Type.Heavy,.6f);
            var stock=new Rect(key.x-Gap-StockWidth,r.y+6,StockWidth,27);
            stock.xMin=Mathf.Max(stock.xMin,nameX);
            float nameEnd=(capacity>0?stock.x:key.x)-Gap;
            Text(call,left+30,r.y+22,Letters.Head,white,Type.Heavy,spacing:.6f);
            if (RoleLabel(g) is string name && nameEnd-nameX>=Length(name,Letters.Small))
                Text(name,nameX,r.y+23,Letters.Body,muted,max:nameEnd-nameX);
            if (capacity>0) UnitStock(stock,g,stores,capacity);
            float end=right;
            if (strength>1)
            {
                string hull=Join("HULL ",Pair(g.Hull,strength));
                Code(hull,end,r.y+45,g.Hull<strength?white:muted,Letters.Small,Align.Right);
                end-=Length(hull,Letters.Small,Type.Book,.22f)+12;
            }
            if (g.Stats.Human && (g.Dead>0 || g.Wounded>0))
            {
                Code(Phrase("{0} KIA",g.Dead),end,r.y+45,g.Dead>0?white:muted,Letters.Small,Align.Right);
                Code(Phrase("{0} HURT",g.Wounded),end-52,r.y+45,g.Wounded>0?white:muted,Letters.Small,Align.Right);
                end-=116;
            }
            if (Hitbox(new Rect(left,r.y+34,right-left,22),Action.Block,null)) hint=OrderInfo(g);
            // The task line says an order awaits a reply; the stamp keeps how long.
            string stamp=g.Pending ? MessageTime(g) : ReportLabel(g.ReportedAt);
            float stampWidth=stamp==null ? 0 : Length(stamp,Letters.Small,Type.Book,.22f)+10;
            if (stamp!=null && end-left-stampWidth>102)
            {
                Code(stamp,end,r.y+45,g.Pending?white:muted,Letters.Small,Align.Right);
                end-=stampWidth;
            }
            float span=end-left;
            string activity=TaskLine(g,span,out bool waiting);
            bool place=!waiting && g.TrenchPosts==null && g.ActiveOrder && g.Party<0 && !g.EnRoute && g.Place!=null;
            float used=place?Mathf.Min(span*.65f,Length(activity,Letters.Body)):span;
            Text(activity,left,r.y+45,Letters.Body,waiting || g.Wounded>0?white:paper,max:used);
            if (place)
            {
                string where=g.Place;
                // Words too long for the card give way to the square of the same spot: a fire mission's is its target.
                if (Game.FromTown(where))
                    where=PlaceWithin(where,GridName(g.Order==Intent.Mission && Game.MissionPoint(g) is Vector2 target ? target : g.Destination),span-used-8);
                Text(where,left+used+8,r.y+45,Letters.Body,muted,max:span-used-8);
            }
            var area = new Rect(left,r.y+58,right-left,r.yMax-r.y-64);
            if (g.Stats.Human) Squad(area,g);
            else
            {
                Text(selectionInfo.VehicleNote,left,r.y+70,Letters.Body,muted,max:area.width);
                area.yMin+=VehicleNoteHeight;
                if (selectionInfo.VehicleRounds is string ammo)
                {
                    if (g.Role==Role.Tank) ammo=Join(ammo," · Auto");
                    var row=new Rect(left,area.y+1,area.width,22);
                    Text(ammo,left,row.center.y,Letters.Body,g.EmptyAmmo || g.LowAmmo?white:paper,Type.Heavy,max:row.width);
                    if (Hitbox(row,Action.Block)) hint=VehicleAmmoHint(g);
                }
                area.yMin+=MemberRow;
                Debug.Assert(!selectionInfo.BothVehicleRows || area.y+CrewRows(g)*MemberRow<=r.yMax,
                    "Vehicle feedback and ammunition crowded the crew out of Details");
                Crew(area,g);
            }
        }

        static int CrewRows(Group g) => (g.CrewSize+1)/2;

        // Everybody who came with the vehicle, in the rows of a squad. A wound stays with the man it hit. Whoever takes
        // over his gun leaves a seat of his own.
        void Crew(Rect area,Group g)
        {
            if (g.Side!=Game.Viewer || !g.HasReports) return;
            ref readonly var report=ref g.Reports[0];
            int size=g.CrewSize, rows=CrewRows(g);
            float width=(area.width-TeamGap)/2;
            for (int i=0;i<size;i++)
            {
                var cell=new Rect(area.x+i/rows*(width+TeamGap),area.y+i%rows*MemberRow,width,MemberRow-1);
                string name=Join(g.CrewName(i),", ",Lower(VehicleCrew.Station(g.Role,i))), state, help;
                int seat=size-1;
                while (seat>=0 && report.Crew.Occupant(seat)!=i) --seat;
                var tint=white;
                if (!report.CanReport) (state,help)=("Lost",null);
                else if (report.Crew.Hurt(i))
                {
                    state="Hurt";
                    help=Join(i==0 ? "Slower driving" : i==1 && g.Stats.DirectRange>0 ?
                        "Aims and reloads slower, hits less" : "Slower reload"," · Get it repaired to treat the crew");
                }
                else if (seat!=i)
                {
                    // Only the open gun gets a relief. He has no seat while he is on the way.
                    int gun=g.Vehicle.OpenSeats[0].Seat;
                    state=Join(seat<0 ? "To the " : "At the ",gun==1 ? "gun" : "MG");
                    tint=seat<0 ? white : white;
                    help=i==0 ? "Goes back to the wheel when the vehicle has to move" :
                        Join("Their own seat stays empty until the ",Lower(VehicleCrew.Station(g.Role,gun))," is treated");
                }
                else (state,help,tint)=("Ready",ReportLabel(report.At),friendlyMark);
                MemberLine(cell,0,name,state,tint);
                if (Hitbox(cell,Action.Block)) hint=Join(name," · ",help ?? state);
            }
        }

        void PersonHint(Group g,int i,bool strip=false)
        {
            if (ExpandedMap || OrdersOpen || play.House!=null) return;
            if (PersonCard && g==play.First && i==play.SelectedPerson) return;
            float gap=play.Message!=null || play.Paused && !PauseInBar || play.Mode!=Tool.Select ? 60 : 8;
            float width=SoldierWidth,height=128+SoldierLeading;
            var box=new Rect(card.width>0?card.x:(w-width)/2,(card.width>0?card.y:h-76)-gap-height,width,height);
            HelpPlate(box);
            SoldierReport(new Rect(box.x+15,box.y,box.width-30,height),g,i,strip?"Inspect":null);
        }

        void FacePortrait(Rect frame,Group g,int index)
        {
            ref readonly var p=ref g.Reports[index];
            SoldierPicture(frame,g.Equipment,Game.BattleEvents.Face(p.Key),g.Role,index);
            if (Veteran(p)) Chevrons(frame);
        }

        void SoldierPicture(Rect frame,Faction equipment,int key,Role? team,int index,bool floating=false)
        {
            // Use the reported identity, just like the name and rank on this card.
            int slot=(int)equipment*FieldView.Individual.Faces+FieldView.Individual.Head(key,equipment,team==Role.Specialist ? index : -1);
            if (!floating) Plate(frame,tileFace,tileRim);
            // Crop the shoulders in the strip so the heads keep their scale on narrow screens.
            float crop=floating ? 60*(1-frame.width/frame.height) : 0;
            Paint(frame,Color.white,new Rect(4+slot%16*128+crop,layout.musterTop+4+slot/16*128,120-2*crop,120));
        }

        void MemberGauge(Group g,int i,float x,float y)
        {
            ref readonly var p=ref g.Reports[i];
            if (p.Condition==Condition.Dead || p.At<0) return;
            bool aid=p.Condition==Condition.Unable || p.AidPercent>0;
            var (rounds,limit)=g.RoundsOf(i);
            if (!aid && limit<=0) return;
            float share=aid?p.AidPercent*.01f:(float)rounds/limit;
            var tint=aid || Group.LowSupply(rounds,limit)?white:paper;
            Block(x,y,28,2,fieldRule);
            Block(x,y,28*Mathf.Clamp01(share),2,tint);
        }

        internal Rect CommandView
        {
            get
            {
                if (play.Minimal || h<=0) return new Rect(0,0,1,1);
                float bottom=FootTop;
                if (OrdersOpen && orderBounds.width>0)
                {
                    float ceiling=Mathf.Max(TrafficTop,Mathf.Max(ticker.yMax,alertRail.yMax));
                    if (TrainingVisible) ceiling=Mathf.Max(ceiling,TrainingBounds.yMax);
                    return Rect.MinMaxRect(0,1-bottom/h,
                        (orderBounds.x-Gap)/w,1-ceiling/h);
                }
                float top=Mathf.Max(HeaderBottom,Mathf.Max(quickRoster.yMax,alertRail.yMax));
                // The middle stays free between the two side rails, even with a long alert history.
                if (bottom-top<h*.3f) top=HeaderBottom;
                return Rect.MinMaxRect(0,1-bottom/h,1-Side/w,1-top/h);
            }
        }

        // One unit stands in the middle of the picture, left of the small map. Several, a town or a way need all the room beside it.
        internal Rect WideView
        {
            get
            {
                var view=CommandView;
                if (!play.Minimal && !OrdersOpen && CornerMap && w>0) view.xMax=Mathf.Min(view.xMax,(InsetFrame.x-Gap)/w);
                return view;
            }
        }

        const float DetailsWidth=630;
        float SoldierLeading => Mathf.Max(0,Tall(Letters.Body)-20);
        float SoldierWidth => Mathf.Min(w-2*Edge,DetailsWidth);

        // Keep the full order on hover. Use the reported destination's
        // own grid when the doorway is in a different square.
        readonly Dictionary<(string,string),string> stripPlaces=new();
        string TravelLabel(string task,string prefix,string verb,Vector2 point)
        {
            string grid=GridName(point);
            var key=(task,grid);
            if (stripPlaces.TryGetValue(key,out string label)) return label;
            string goal=task.Substring(prefix.Length);
            if (goal=="Medbay") goal="medbay";
            bool Fits(string text) => Length(text,Letters.Body,Type.Heavy)<=139;
            label=Join(verb,goal);
            int street=goal.IndexOf(" · ",System.StringComparison.Ordinal);
            if (goal.Length==0 || !Fits(label) && Game.FromTown(goal)) label=Join(verb,grid);
            else if (!Fits(label) && street>=0)
            {
                // A town's street too long for the tile is named by the town, as in the order.
                string town=goal.Substring(0,street);
                label=Join(verb,town);
                if (!Fits(label)) label=town;
            }
            else if (!Fits(label))
            {
                int n=goal.Length;
                if (n<3 || goal[n-3]!=' ' || !char.IsUpper(goal[n-2]) || !char.IsDigit(goal[n-1]))
                    goal=Join(goal," ",grid);
                int start=goal.LastIndexOf(' ',Mathf.Max(0,goal.Length-4))+1;
                label=Join(verb,goal.Substring(start));
                if (!Fits(label)) label=Join(verb,goal.Substring(goal.Length-2));
            }
            return Store(stripPlaces,key,label);
        }

        internal string StripActivity(Group g)
        {
            string task=Activity(g,brief:true);
            if (string.IsNullOrEmpty(task)) return "Ready";
            bool Starts(string verb) => task.StartsWith(verb,System.StringComparison.Ordinal);
            if (Starts("Soldiers aboard")) return "Loaded";
            // A few metres for a shot or a look is no march, in a house or out of one.
            if (task=="Moving to a firing position") return "To fire";
            if (task=="Moving to see the enemy") return "To look";
            if (g.Garrison>=0 && g.Held>0 && g.Held>=g.Present && !g.Entry.Active) return "Inside house";
            if (g.Riding!=null && g.Pending) return task;
            if (Starts("Moving to ") && g.Garrison>=0)
                return g.Held>0?"Entering house":"To house";
            if (g==play.First && selectionInfo.StreetMove is string move &&
                (task=="Moving" || Starts("Moving to ") || Starts("Running to ") || Starts("Crawling to "))) return move;
            if (Starts("Moving to ")) return TravelLabel(task,"Moving to ","To ",g.Destination);
            if (Starts("Running to ")) return TravelLabel(task,"Running to ","Run to ",g.Destination);
            if (Starts("Crawling to ")) return TravelLabel(task,"Crawling to ","Crawl to ",g.Destination);
            if (Starts("To site ")) return TravelLabel(task,"To site ","To ",g.Destination);
            if (Starts("Contact at ")) return TravelLabel(task,"Contact at ","Contact ",g.Position);
            if (g.Garrison>=0 && Starts("Holding ")) return TravelLabel(task,"Holding ","At ",g.Position);
            if (g.Riding!=null || g.Boarding!=null || g.Busy)
            {
                if (Length(Upper(task),Letters.Body,Type.Heavy,.6f)<=132) return task;
                if (g.Riding!=null) return "Aboard";
                if (g.Boarding!=null) return "Boarding";
                return Starts("Build ") ? "Building" : Starts("Help with ") ? "Helping build" : "Working";
            }
            if (g.Entry.Active && task==g.Entry.Status) return g.Entry.Brief;
            return task switch
            {
                "No report yet"=>"No report", "Wounded, on the way out"=>"Evacuating",
                "Going to help"=>"To aid",
                "Returning to base"=>"To base", "Handing over ammo"=>"Handing over",
                "Dragging casualty"=>"Dragging", "Carrying casualty"=>"Carrying",
                "Taking cover in the trench"=>"To trench",
                "Seeking shelter"=>"To cover", "Taking shelter"=>"Taking cover",
                "Replacing drone"=>"Refitting",
                "Scouting from one place"=>"Scouting", "Aid and radio post"=>"Aid post",
                _=>task
            };
        }

        internal static string CrewAction(Group g)
        {
            if (g.Stats.Human || g.Safe || g.LostAt>=0 || !g.HasReports || g.Reports[0].At<0) return null;
            return g.Reports[0].Reaction switch
            {
                Reaction.Searching => "Finding the shooter",
                Reaction.ReturningFire => "Returning fire",
                Reaction.MovingOff => "Moving out of fire",
                Reaction.AvoidingLauncher => "Evading a launcher",
                Reaction.InCover => ReportedPause(g) ?? "In cover",
                _ => ReportedPause(g)
            };
        }

        internal static (int rockets,int missiles,int charges,int gunner,int marksman) RaidKit(Group g)
        {
            int rockets=0,missiles=0,charges=0,gunner=-1,marksman=-1;
            for (int i=0;i<g.Reports.Length;i++)
            {
                if (g.Member(i).Family==Role.Guard) gunner=i;
                if (g.Member(i).Family==Role.Sniper) marksman=i;
                ref readonly var p=ref g.Reports[i];
                if (p.At<0 || !p.CarriesStores) continue;
                if (g.Stats.BearsCharge(i) && !g.ChargeSpent) charges++;
                if (g.Stats.ShoulderFor(g.Equipment,i) is not { } tube) continue;
                if (tube.Air) missiles+=p.BlastAmmo;
                else rockets+=p.BlastAmmo;
            }
            return (rockets,missiles,charges,gunner,marksman);
        }

        static bool CrewReported(Group g) => g.Ready && g.HasReports && g.Reports[0].At>=0;
        static int SmokeLeft(Group g) => CrewReported(g) ? g.Vehicle.SmokeBanks-g.Reports[0].Crew.SmokeSpent : -1;
        internal static int FlaresLeft(Group g) => CrewReported(g) ? VehicleCrew.FlareLoad-g.Reports[0].Crew.FlaresSpent : -1;

        // Present includes walking wounded. Wounded also includes people who need a carrier.
        string FightingStrength(Group g)
        {
            if (g.ReportedAt<0) return "No report";
            if (g.Safe || g.Surrendered || g.Riding!=null) return Phrase("{0} present",g.Present);
            int total=g.Reports.Length;
            int hurt=g.Wounded-(total-g.Present-g.Dead);
            if (g.Present==total) return hurt>0 ? Join(Number(hurt)," of ",Number(total)," hurt") : Join(Number(total)," of ",Number(total)," fit");
            return Join(Number(g.Present)," of ",Number(total),hurt>0?Phrase(" · {0} hurt",hurt):null);
        }

        string Shortcut(Action action,int id=0) => play.Prefs.Keys.Label(action,id);
        internal Action PositionKey(out int id)
        {
            // The interface may be hidden or the selection changed since the last draw.
            SelectionReadout info=default;
            ReadOrders(ref info);
            id=info.Passengers>0 ? 0 : info.NextPosture;
            return info.Passengers>0 ? Action.Unload : info.Infantry ? Action.Posture : Action.Ground;
        }

        // A held squad with somebody in its sights beats on its tag and on Allow fire.
        System.Predicate<Group> cued;
        System.Predicate<Group> Cued => cued??=g=>Game.Sections(Game.Viewer)[g.Id].InSights(Game.Ticks);
        static float Beat => Mathf.PingPong(FilmTime.Now*2,1);

        (Action action,int id,float until) pressedKey;
        internal void LightKey(Action action,int id=0) => pressedKey=(action,id,FilmTime.Now+.17f);
        void FlashKey(Rect cell,Action action,int id=0)
        {
            if (pressedKey.until<=FilmTime.Now || pressedKey.id!=id) return;
            if (action==pressedKey.action || action==Action.FireAtWill && pressedKey.action==Action.HoldFire ||
                action==Action.HoldFire && pressedKey.action==Action.FireAtWill)
                Paint(Grow(cell,-2),Fade(white,.24f));
        }

        // Hold, attack, smoke, retreat and hold fire always stand in the same five places. Whatever else a unit can do follows them.
        // In the air smoke is staying low and retreat the way home, and who has no weapon has no place for one.
        int fixedOrders;
        readonly List<(string icon,Action action,string effect,bool active,int id,int charges,string note,bool enabled)>
            stripOrders=new(12);

        void CollectOrders(Group g,bool aboard)
        {
            ref var info=ref selectionInfo;
            bool flying=play.Flying, unarmed=flying && info.Fire==null, dives=play.MainAttack==Action.DroneStrike;
            stripOrders.Clear();
            // Why nobody in the selection can do it keeps the place, faint.
            void Button(Action action,string effect=null,bool active=false,int id=0,int charges=-1,string note=null,string never=null)
            {
                var row=FieldGame.OrderRow.Of(action,id);
                never??=FieldGame.OrderRow.Of(action).Blocked?.Invoke(play,id);
                stripOrders.Add((row.Icon,action,effect ?? row.Help,active && never==null,id,charges,never ?? note,never==null));
            }

            if (dives) Button(Action.Patrol,active:Game.Sections(Game.Viewer)[g.Id].DroneTask==Patrol.Hover,id:1);
            else Button(Action.Halt,flying ? "Land right here and wait." : aboard ? "Stay where they get out." :
                Game.SupplyFor(g)!=null ?
                "Stop and end the deliveries." : null,g.ToldToHold);
            if (play.MainAttack==Action.AimMission) Shells(play.Gunner);
            else if (dives)
            {
                bool dive=play.Mode==Tool.DroneStrike;
                Button(Action.DroneStrike,dive?"Cancel dive":
                    Join(Phrase("{0} supplies · The drone crashes into the target · New one in ",Skirmish.DivePrice),
                        TimeLabel.Seconds(Skirmish.DroneRefit/Production.TicksPerSecond)),dive,
                    never:play.CanDive ? null : "Wait until the drone is up.");
            }
            else if (!unarmed) Button(Action.ForceTarget,
                active:play.Mode==Tool.ForceTarget || info.Fire is { } at && (at.target!=null || at.area),
                never:info.Fire.HasValue && play.CanAim() ? null : "Nobody here has a weapon.");
            if (play.DroneCrew) Button(Action.Patrol,play.Mode==Tool.Patrol ? "Cancel patrol" : Join("Click a place to circle over · ",DroneReach),
                play.Mode==Tool.Patrol,never:play.CanPatrol ? null : Activity(g));
            else if (flying)
            {
                bool low=play.Selection.TrueForAll(Game.StaysLow);
                Button(Action.StayLow,low ? "Fly at normal height again." : null,low);
            }
            else if (play.SmokeKey.action==Action.AimMission)
                Button(Action.AimMission,play.MissionSmoke ? "Stop aiming" : null,play.MissionSmoke,1,play.GunRounds);
            else Smoke();
            if (flying) Button(Action.Withdraw,id:1);
            else Button(Action.Withdraw,active:g.Purpose==MovePurpose.Withdraw && !g.Pending && g.EnRoute);
            bool holding=info.Fire is { } fire && (info.MixedFire ? !Game.ShouldHoldFire(play.Selection) : fire.hold);
            if (!unarmed) Button(holding?Action.FireAtWill:Action.HoldFire,
                !holding && info.Battery?"Stop firing. Shells in the air still land.":null,holding,never:info.Fire==null ? "Nobody here has a weapon." : null);
            fixedOrders=stripOrders.Count;
            Debug.Assert(fixedOrders==(unarmed ? 3 : 5));

            if (flying)
            {
                void Step(FlightStep step,string now=null) => Button(Action.Fly,play.NextFlight==step ? now : null,play.NextFlight==step,(int)step);
                if (info.Seats>info.Passengers) Step(FlightStep.PickUp);
                if (info.Passengers>0) Step(FlightStep.SetDown,"They get out right here.");
                if (play.Selection.TrueForAll(static g=>g.Stats.Gunship)) Step(FlightStep.Circle);
                Button(Action.Land,active:play.Mode==Tool.Land);
            }
            else if (info.Passengers>0) Button(Action.Unload,UnloadHelp);
            if (info.Infantry && !aboard && info.Passengers==0) Button(Action.Tempo,active:info.Tempo==(int)Tempo.Fast,id:(int)Tempo.Fast);
            if (play.CanFieldOrder && Game.OffersField(g,FieldOp.Jam))
                Button(Action.FieldPick,active:Picking(FieldOp.Jam),id:(int)FieldOp.Jam);
            // Whoever has no further orders finds it here. The picture of a helicopter does it.
            if (!flying && !play.CanOpenFieldOrders && info.Vehicle && !info.Battery && info.Passengers==0 && g.FollowSlot() is >=0 and var follow)
                Button(Action.Inspect,null,play.Following,follow);
            if (play.CanDrive && !flying) Button(Action.TakeWheel);
            if (play.DroneCrew && play.Selection.Count==1)
            {
                Button(Action.DroneView,play.Scoping ? "Back to the field." : null,play.Scoping,
                    never:play.Scoping || g.Scouting ? null : "The drone has to be up on patrol.");
            }
            if (play.CanOpenFieldOrders) Button(Action.FieldOrders,active:OpenPanel==Action.FieldOrders);

            void Shells(Group g)
            {
                bool picking=play.Mode==Tool.AimMission;
                string empty=play.NoRounds;
                string reach=MissionReach(g.Stats,g.Equipment);
                string tip=picking ? Join("Stop aiming · ",reach) : empty!=null ?
                    Join(empty," · ",reach) : Join("Click a place on the ground or the map · ",reach);
                if (selectionInfo.Battery && !picking && empty==null)
                    tip=Join(tip,Join(" · Ready to fire after ",TimeLabel.Seconds(Mathf.CeilToInt(g.Stats.SetTicks*Skirmish.Step))),
                        Join(" · Pack ",TimeLabel.Seconds(Mathf.CeilToInt(g.Stats.PackTicks*Skirmish.Step))));
                Button(Action.AimMission,tip,picking && !play.MissionSmoke,charges:play.GunRounds);
            }

            void Smoke()
            {
                const int id=(int)FieldOp.Smoke;
                if (!play.CanFieldOrder || !Game.OffersField(g,FieldOp.Smoke)) { Button(Action.FieldPick,id:id); return; }
                int left=0;
                string help,note=null;
                if (g.Stats.Human)
                {
                    bool used=false;
                    foreach (ref readonly var p in g.Reports)
                    {
                        if (p.At<0 || p.Kit.Issued!=Special.Smoke) continue;
                        if (p.Kit.Spent) used=true;
                        else if (p.CanReport) left++;
                    }
                    help=infantrySmokeHelp;
                    if (left==0) note=used?"Smoke grenade already used.":"Nobody has one, as far as we know.";
                }
                else
                {
                    left=SmokeLeft(g);
                    help=VehicleSmokeHelp(g);
                    if (left<=0) note=left==0?"No smoke left. Stop near supplies to refill.":"No report";
                }
                Button(Action.FieldPick,help,Picking(FieldOp.Smoke),id,left,note);
            }

            bool Picking(FieldOp op) => play.Mode==Tool.FieldPoint && play.FieldChoice==op;
        }

        static string ActivitySign(in PersonReport p)
        {
            if (p.Condition==Condition.Dead) return "dead";
            if (p.Duty==Duty.Evacuated) return "litter";
            if (p.Condition==Condition.Unable) return "wounded";
            if (p.Pinned) return "pinned";
            if (FireActivity(p).sign is string sign) return sign;
            if (p.Entry.Active && p.Building<0) return "door";
            return p.Duty switch
            {
                Duty.Assisting=>"care", Duty.Carrying=>"litter", Duty.SeekingShelter=>"shelter",
                Duty.Working=>"hammer", Duty.Resting=>"tired", Duty.Recovering=>"reinforce",
                Duty.Moving or Duty.Returning=>p.Running?"run":"move",
                Duty.Holding=>"post", _=>p.Sheltered?"shelter":null
            };
        }

        // Fire teams of the selected unit: rank, name and what each one is doing.
        void Squad(Rect area,Group g)
        {
            int n = g.Reports.Length;
            int teams = n>=6 ? 2 : 1;
            int per = (n+teams-1)/teams;
            float colW = (area.width-(teams-1)*TeamGap)/teams;
            float header=teams>1?14:0;
            float rowH = Mathf.Min((area.height-header)/per,MemberRow);
            int fit = 0, hurt = 0;
            // The names stand in line behind the longest rank.
            float rank=0;
            for (int i=0;i<n;i++) rank=Mathf.Max(rank,Length(Upper(g.Reports[i].Grade),Letters.Small,Type.Book,.22f)+Gap);
            for (int t=0;t<teams;t++)
            {
                float cx = area.x+t*(colW+TeamGap);
                if (teams>1) Code(teamNames[t],cx+1,area.y+6,muted,Letters.Small);
                for (int j=0;j<per;j++)
                {
                    int i = t*per+j;
                    if (i>=n) break;
                    ref readonly var p = ref g.Reports[i];
                    if (p.Condition==Condition.Fit) ++fit;
                    else if (p.Condition is Condition.Injured or Condition.Unable) ++hurt;
                    var cell = new Rect(cx,area.y+header+j*rowH,colW,rowH-1);
                    bool hot = Hitbox(cell,Action.Person,null,i);
                    if (hot)
                    {
                        Paint(cell,raised);
                        PersonHint(g,i);
                    }
                    // Keep each gauge with its rank so it doesn't underline the whole team.
                    MemberGauge(g,i,cell.x+2,cell.yMax-3);
                    Code(Upper(p.Grade),cell.x+2,cell.center.y-2,Veteran(p)?white:muted,Letters.Small);
                    MemberLine(cell,rank,p.Name,Status(p),StatusTint(p));
                }
            }
            if (teams==1 && area.height>per*rowH+16)
                Code(Phrase("{0} FIT",fit),area.x,area.yMax-4,hurt>0?white:muted,Letters.Small);
        }

        void IssuedWeaponSign(Group g,int index,Vector2 center,Signs size,Color32 tint)
        {
            // A long gun drawn in a square cell is small in it, so its frame is half as wide again.
            float side=1.5f*Cell(size);
            var frame=new Rect(center.x-side*.5f,center.y-side*.5f,side,side);
            var member=g.Member(index);
            var faction=g.Equipment;
            // A rifle squad's automatic rifle and a gun team's heavier gun share a role.
            if (g.Role==Role.Specialist && ProfileMark(FieldView.RaidWeapon(member,faction,index),"",frame,tint)) return;
            if (member.Family==Role.Guard &&
                ProfileMark(member.UniformFor(faction,g.Role,index).skin,"",frame,tint)) return;
            // Use the issued model when available, including national launchers.
            string build=member.Family==Role.Mortar || member.AirLauncher ? member.IconBuild(faction) : member.BuildFor(faction);
            if (!ProfileMark(build,"",frame,tint)) ProfileMark(Profile.Roster[(int)Role.Line].BuildFor(faction),"",frame,tint);
        }

        internal static string IssuedWeapon(Profile team,Faction faction,int slot)
        {
            var member=team.Member(slot,faction).Family;
            if (Profile.IsLauncher(member)) return LauncherSpec.For(faction,member).Name;
            if (member==Role.Mortar) return "Mortar";
            return InfantryKit.For(faction).Weapon(team.Family,member,slot).Name;
        }

        // One roll call, whether hovering a face or inspecting the soldier.
        void SoldierReport(Rect r,Group g,int i,string key=null)
        {
            ref readonly var p=ref g.Reports[i];
            var member=g.Member(i);
            float x=r.x,y=r.y;
            string name=Upper(PersonName(p));
            Text(name,x,y+20,Letters.Head,white,Type.Heavy,spacing:.6f);
            string right=key??MemberJob(member);
            float end=r.xMax;
            Text(right,end,y+20,Letters.Body,key==null?muted:white,Type.Heavy,Align.Right);
            if (key==null)
                Text(Phrase("{0} XP",p.Experience),x+Length(name,Letters.Head,Type.Heavy,.6f)+12,y+21,Letters.Body,
                    Veteran(p)?white:muted,Type.Heavy);
            if (p.At<0 || Game.Ticks-p.At>=Production.TicksPerSecond*5)
                Text(ReportLabel(p.At),end-Length(right,Letters.Body,Type.Heavy)-18,y+21,Letters.Body,muted,align:Align.Right);

            IssuedWeaponSign(g,i,new Vector2(x+22,y+50),Signs.Large,paper);
            string weapon=IssuedWeapon(g.Stats,g.Equipment,i);
            var (rounds,capacity)=g.RoundsOf(i);
            bool stock=p.At>=0 && capacity>0;
            var tint=stock && Group.LowSupply(rounds,capacity)?white:paper;
            string count=stock?Pair(rounds,capacity):"Unknown";
            const float bar=2*ControlHeight;
            float number=end-(stock?bar+Gap:0);
            float icon=number-Length(count,Letters.Body,Type.Heavy)-Gap-18;
            float label=Length("AMMO",Letters.Body,Type.Heavy)+Gap;
            if (icon-label>=x+55+Length(weapon,Letters.Body,Type.Heavy)+Gap)
            {
                icon-=label;
                Text("AMMO",icon+18+Gap,y+50,Letters.Body,muted,Type.Heavy);
            }
            Text(weapon,x+55,y+50,Letters.Body,paper,Type.Heavy,max:icon-Gap-x-55);
            Sign("ammo",new Vector2(icon+9,y+50),Signs.Small,tint);
            Text(count,number,y+50,Letters.Body,tint,Type.Heavy,Align.Right);
            if (stock) StockBar(new Rect(number+Gap,y+48,bar,4),rounds,capacity,tint);
            Block(x,y+69,r.width,Hairline,fieldRule);

            string health=p.At<0?"Unknown":p.Condition switch
            {
                Condition.Dead=>"Killed", Condition.Unable=>p.Unconscious?"Unconscious":"Down", Condition.Injured=>"Injured",
                Condition.Exhausted=>"Exhausted", _=>"Fit"
            };
            string action=p.At<0?"Unknown":p.Aboard?"Aboard":Status(p) switch
            {
                "KIA"=>"None", "Down"=>p.CarePartner!=null?"Receiving aid":"Needs aid",
                "In cover" or "Hurt" or "Winded"=>p.CarePartner!=null?"Receiving aid":"Waiting",
                "Roof" or "Upstairs" or "Gallery" or "Ground"=>p.Duty==Duty.Moving?"Moving":"At post",
                var state=>state
            };
            bool located=p.At>=0 && p.OnField;
            Field(x,"CONDITION",health,null,p.At>=0 && p.Condition!=Condition.Fit ? white : paper);
            Field(x+Mathf.Max(r.width*.31f,Length("CONDITION",Letters.Body,Type.Heavy,.6f)+Gap),"ACTION",action,p.At<0?null:p.Aboard?"boarded":ActivitySign(p),
                p.Pinned || p.HeldUp ? white : white);
            Field(x+r.width*.71f,"COVER",!located?"Unknown":p.Sheltered?"Covered":"Exposed",
                !located?null:p.Sheltered?"shield":"exposed",located && !p.Sheltered && p.UnderFire?white:paper);

            void Field(float left,string title,string value,string sign,Color32 color)
            {
                Text(title,left,y+86,Letters.Body,muted,Type.Heavy,spacing:.6f);
                if (sign!=null) Sign(sign,new Vector2(left+9,y+108+SoldierLeading),Signs.Small,color);
                Text(value,left+(sign==null?0:26),y+108+SoldierLeading,Letters.Body,color,Type.Heavy);
            }
        }

        void Soldier(Rect r,Group g,int index)
        {
            ref readonly var p = ref g.Reports[index];
            float extra=SoldierLeading;
            float column=Mathf.Max(100,Length("Cannot follow",Letters.Body));
            var frame = new Rect(r.x+Gap+(column-100)/2,r.y+Gap,100,100);
            Shade(frame,raised,slate,true);
            FacePortrait(frame,g,index);
            Block(frame.x,frame.yMax-3,frame.width,3,p.Condition==Condition.Fit?paper:white);
            if (p.CanFollow && !play.Following)
            {
                if (Hitbox(frame,Action.Inspect,"Follow this soldier",index,Shortcut(Action.Inspect))) Border(frame,white);
                StationButton(new Rect(r.x+Gap,frame.yMax+4,column,28+extra),"Follow",Action.Inspect,index,paper,key:Shortcut(Action.Inspect));
            }
            else Text(play.Following?"Following":"Cannot follow",frame.center.x,frame.yMax+18+extra/2,Letters.Body,muted,align:Align.Center);
            StationButton(new Rect(r.x+Gap,frame.yMax+36+extra,column,29+extra),"Squad",Action.Frame,0,paper,key:Shortcut(Action.Frame));
            r.xMin+=Gap+column+15;
            r.xMax-=12;
            SoldierReport(r,g,index);
            float kitY=r.y+143+extra;
            Block(r.x,kitY-15,r.width,Hairline,fieldRule);
            float kitEnd=r.xMax;
            if (p.Condition!=Condition.Dead)
            {
                if (p.Condition==Condition.Unable || p.AidPercent>0)
                {
                    string aid=Posture(p);
                    Text(aid,kitEnd,kitY,Letters.Body,white,Type.Heavy,Align.Right);
                    kitEnd-=Length(aid,Letters.Body,Type.Heavy)+Gap;
                }
                else
                {
                    Meter("STRAIN",p.Strain,.6f);
                    Meter("FATIGUE",p.Fatigue,.7f);
                }
            }
            string kit=KitLine(p);
            Debug.Assert(kitEnd>r.x,"Soldier gauges cover kit");
            Text(kit,r.x,kitY,Letters.Body,muted,max:kitEnd-r.x);
            if (play.Prefs.Hints.Enabled && hover==(Action.Block,0) &&
                new Rect(r.x,kitY-14,r.width,25+extra).Contains(mouse))
            {
                hint=Join(temperNames[(int)p.Temper],"   ",Posture(p));
                if (Length(kit,Letters.Body)>kitEnd-r.x) hint=Join(kit,"   ",hint);
                if (p.SawAt>=0) hint=Join(hint,"   Seen ",Clock(p.SawAt));
                if (p.HeardAt>=0) hint=Join(hint,"   Heard ",Clock(p.HeardAt));
                if (p.LastSuppression>=0) hint=Join(hint,"   Last covering fire ",Clock(p.LastSuppression));
            }
            if (g.Service!=null && g.Service[index].Key==p.Key) Record(r,g.Service[index]);

            void Meter(string name,float fill,float warning)
            {
                kitEnd-=ControlHeight;
                Block(kitEnd,kitY-2,ControlHeight,4,steel);
                Block(kitEnd,kitY-2,ControlHeight*Mathf.Clamp01(fill),4,fill>warning?white:paper);
                kitEnd-=Gap+Length(name,Letters.Body,Type.Heavy);
                Text(name,kitEnd,kitY,Letters.Body,muted,Type.Heavy);
                kitEnd-=2*Gap;
            }
        }

        string MilestoneText(in ServiceEntry e) => e.What switch
        {
            Milestone.Joined=>"Joined unit",
            Milestone.Replaced=>Join("Replaced ",e.Who),
            Milestone.Working=>"Started work",
            Milestone.Aided=>Join("Aided ",e.Who),
            Milestone.Carried=>Join("Carried ",e.Who),
            Milestone.ReceivedAid=>Join("Aid from ",e.Who),
            Milestone.Evacuated=>Join("Moved by ",e.Who),
            Milestone.Wounded=>"Wounded",
            Milestone.Down=>"Went down",
            Milestone.Mobile=>"Back on feet",
            Milestone.Returned=>"Back on duty",
            Milestone.Promoted=>Join("Promoted to ",e.Who),
            Milestone.Lost=>"Killed in action",
            Milestone.Recovered=>"Brought home",
            Milestone.Home=>"Reached safety",
            _=>null
        };

        void Record(Rect r,in ServiceRecord history)
        {
            bool over=Hitbox(new Rect(r.x,r.yMax-24,r.width,20),Action.Block);
            string distance=Phrase("Service log   {0} m",Mathf.RoundToInt(history.Metres));
            Text(MilestoneText(history.Latest),r.x,r.yMax-14,Letters.Body,over?white:muted,max:r.width-Length(distance,Letters.Body,Type.Heavy)-Gap);
            Text(distance,r.xMax,r.yMax-14,Letters.Body,over?white:muted,Type.Heavy,Align.Right);
            if (!over) return;
            string line=Entry(history.Latest);
            if (history.Previous.What!=Milestone.None) line=Join(Entry(history.Previous)," · ",line);
            if (history.Earlier.What!=Milestone.None) line=Join(Entry(history.Earlier)," · ",line);
            hint=line;

            string Entry(in ServiceEntry e) => Join(Clock(e.At),"  ",MilestoneText(e));
        }

        void Several(Rect r,Rect key)
        {
            Text(Phrase("{0} units selected",play.Selection.Count),r.x+14,r.y+22,Letters.Body,white,Type.Heavy,spacing:.5f);
            Text("Right-click to send them all there  ·  Shift-click to add or remove",r.x+14,r.y+44,Letters.Body,muted,max:r.width-172);
            float cw = (r.width-30)/2;
            Frame.Each((hud:this,first:new Rect(r.x+12,r.y+58,cw,20)),Mathf.Min(play.Selection.Count,8),static (t,i) =>
                t.hud.SelectedRow(new Rect(t.first.x+i%2*(t.first.width+6),t.first.y+i/2*22,t.first.width,t.first.height),t.hud.play.Selection[i]),
                static (t,i) => Frame.Of(t.hud.play.Selection[i]));
            key.x-=key.width;
            TextLink(key,BattleKeys.Caption(Action.Frame),Action.Frame,0,paper,key:Shortcut(Action.Frame));
            key.x-=key.width;
            TextLink(key,"Hold",Action.Halt,0,paper,key:Shortcut(Action.Halt));
        }

        void SelectedRow(Rect cell,Group g)
        {
            if (Hitbox(cell,Action.Group,null,g.Id))
            {
                Paint(cell,raised);
                hint=OrderInfo(g);
            }
            Code(g.Number,cell.x+12,cell.center.y,UnitTint(g),Letters.Small,Align.Center);
            UnitSign(g.Stats,new Vector2(cell.x+29,cell.center.y),Signs.Small,paper);
            Text(g.Call,cell.x+41,cell.center.y,Letters.Body,white,Type.Heavy,max:70);
            TaskSummary(g,cell.xMax-5,cell.center.y,cell.width-120,Letters.Small,Align.Right);
        }

        internal bool RadioRange;
        internal Site DisplayedCare { get; private set; }

        internal string DeliveryTime(Group g)
        {
            int ticks=g.OrderDue-Game.Ticks;
            int tenths=Mathf.Max(1,(ticks*10+Production.TicksPerSecond-1)/Production.TicksPerSecond);
            return tenths>=100?TimeLabel.Seconds((tenths+9)/10):TenthsOfSecond(tenths);
        }

        string MessageTime(Group g)
        {
            if (g.Pending && g.OrderDue>Game.Ticks)
                return Siltline.Radio.LinkProblem(Game.Of(g.Side),g.Position) ?? Join("Sending ",DeliveryTime(g));
            if (g.Pending) return AwaitingReply(g) ? "Awaiting reply" : "Acknowledged";
            if (g.ReportedAt<0) return "Nothing heard yet";
            if (OrderProblem(g)) return g.Reply switch
            {
                OrderReply.HeldUp=>"Held up", OrderReply.Short=>"Stopped short",
                OrderReply.Unreachable=>"Unreachable", _=>"Refused"
            };
            return g.Issued>0 && g.Reply==OrderReply.Acknowledged ? "Acknowledged" : RadioDelay(g) ?? "In contact";
        }

        string RadioDelay(Group g)
        {
            if (g.ReportedAt<0) return "No report";
            int ticks=g.ReceivedAt-g.ReportedAt;
            int tenths=Mathf.Max(0,(ticks*10+Production.TicksPerSecond/2)/Production.TicksPerSecond);
            return tenths==0 ? null : Join("Delay ",TenthsOfSecond(tenths));
        }

        void RadioSwitch(Rect r)
        {
            const string label="Radio range";
            bool hot=Hitbox(r,Action.RadioRange,RadioRange ? "Hide radio range" :
                "Show radio range   ·   Broken rings have no contact with HQ");
            CommandState(r,hot,RadioRange);
            float x=r.center.x-(Length(label,Letters.Body,Type.Book)+5)*.5f;
            Sign("radio",new Vector2(x,r.center.y),Signs.Small,hot || RadioRange?white:plain);
            Text(label,x+15,r.center.y,Letters.Body,white,Type.Book,max:r.xMax-x-18);
        }

        static int VoiceMetres => Mathf.RoundToInt(Radio.VoiceReach);

        string RadioHelp(Group g)
        {
            string leader="Nothing heard from the leader";
            if ((uint)g.LeaderSlot<g.Reports.Length)
            {
                ref readonly var p=ref g.Reports[g.LeaderSlot];
                leader=Join(Phrase("Leader's stress {0}%",Mathf.RoundToInt(100*p.Strain)),
                    Phrase(" · tiredness {0}%",Mathf.RoundToInt(100*p.Fatigue)),p.Condition==Condition.Injured?" · injured":"");
            }
            var help=Join(Phrase("Radio level {0} · ",g.Radio),g.Radio>0?"What one sees, all know":Phrase("Tell each other what they see within {0} m",VoiceMetres),
                CoveredByRadio(g.Position)?" · In range · ":" · Outside range · ",leader);
            if (VeteranLeader(g)) help=Join(help,VeteranRadio);
            return help;
        }

        bool CareButton(Rect care,Group g)
        {
            if (!g.Stats.Human || g.Wounded<=0 || Clinic?.Plan.Medical==true || !Game.CanOrder(g)) return false;
            DisplayedCare=Game.Wards.For(g);
            void Offer(string title,Action action,int id,Color32 tint,string help)
            {
                bool over=Hitbox(care,action,null,id);
                if (over) Paint(care,fieldHover);
                Sign(action==Action.Blueprint?"clinic":"care",care.center,Signs.Small,tint);
                if (over) SquadTip(card,Upper(title),action==Action.Blueprint?Shortcut(action,id):null,help);
            }
            if (DisplayedCare is Site bay)
            {
                bool inside=Skirmish.WoundedInCare(Game.Own,bay,g);
                Offer(inside?"In care range":"Send to medbay",inside?Action.Care:Action.SendToCare,
                    inside?Game.Sites.IndexOf(bay):g.Id,inside?friendlyMark:white,inside?"Inspect the medbay":
                    Join("Send the whole squad to ",bay.Name,". Those who can't walk have to be carried."));
            }
            else Offer("Build medbay",Action.Blueprint,(int)Works.Clinic,white,
                "You have no medbay for them yet. Choose a place for one.");
            return true;
        }

        string VehicleCondition(Group g)
        {
            if (!g.HasReports || g.Reports[0].At<0) return "No report";
            ref readonly var report=ref g.Reports[0];
            string condition=Join("Hull ",Pair(g.Hull,g.Durability));
            if (FaultText(g) is string fault) condition=Join(condition," · ",fault);
            if (g.Ready && g.CrewSize>0)
                condition=Join(condition," · Crew ",Pair(g.CrewSize-report.Crew.Wounded,g.CrewSize));
            if (g.Stats.Helicopter)
                condition=Join(condition," · ",report.FlightHeight>0 ? Metres(report.FlightHeight) : "Landed",
                    Phrase(" · Fuel {0}%",Mathf.RoundToInt(100*report.FuelKg/g.Vehicle.Airframe.FuelKg)));
            if (selectionInfo.Seats>0)
                condition=Join(condition," · ",SeatLabel(selectionInfo.Passengers,selectionInfo.Seats,selectionInfo.Boarding));
            if (g.Stats.Cargo>0 && VehicleLoad(g) is string load) condition=Join(condition," · ",load);
            return condition;
        }

        internal Force ScoreArmy(int slot) => slot==0 ? Game.Own : TwoScores ? Game.Foe : RivalAt(slot-1);

        internal float ScoreWidth => TwoScores ?
            // Four figures stand clear of the outer towns at every size.
            Mathf.Max(Points(296,272),2*(Points(16,10)+Length("0,000",Letters.Head)+Gap)+(Game.Towns.Count-1)*TownPitch+Cell(Signs.Middle)+Gap) :
            Mathf.Min(Game.Rules.Towns || Stranded ? 620 :
            Game.Rules.Deadline>0 ? 450 : 400,
            2*(StoresPlate.x-ObjectiveCenter-6));
        float HeaderBottom => Edge+ScoreTall+Gap+InterceptHeight+(ScoreOpen?(Game.Rules.Towns?townStripHeight+Gap:ExtraObjectiveRow+24):0);

        void ArmyScores(Rect score,bool hot,System.ReadOnlySpan<int> rates)
        {
            int count=Game.Armies.Count;
            float wing=(score.width-TownPitch*Game.Towns.Count)*.5f,height=score.height*.5f;
            for (int i=0;i<count;i++)
            {
                var army=ScoreArmy(i);
                var cell=new Rect(i%2==0?score.x+6:score.xMax-wing+6,score.y+i/2*height,wing-12,height);
                var tint=OwnerTint(army.Side);
                float cy=cell.center.y;
                string name=i==0?"You":Game.Rules.ArmyName(army.Side);
                string rate=Phrase("+{0}/s",rates[MatchRules.IndexOf(army.Side)]);
                ArmyFlag(army.Faction,cell.x,cy,18);
                float digits=Length("9999",Letters.Body,Type.Heavy),pace=Length("+5/s",Letters.Body);
                float end=cell.xMax-pace-Gap;
                Text(name,cell.x+23,cy,Letters.Body,tint,Type.Heavy,max:end-digits-cell.x-27);
                Text(Number(Game.Score(army.Side)),end,cy,Letters.Body,white,Type.Heavy,Align.Right);
                Text(rate,cell.xMax,cy,Letters.Body,tint,align:Align.Right);
                if (hot && cell.Contains(mouse)) hint=Join(Game.Rules.ArmyName(army.Side),"  ·  ",hint);
            }
        }

        void ScoreSummary(float cx)
        {
            var rules=Game.Rules;
            var bar=new Rect(cx-ScoreWidth*.5f,Edge,ScoreWidth,ScoreTall);
            bool hot=Hitbox(bar,LowView?Action.Block:Action.ToggleScore) && !LowView;
            TopPlate(bar,hot);
            bool timed=rules.Deadline>0;
            bool elapsed=play.Prefs.Clock.Enabled;
            var score=bar;
            if (timed || BattleClock)
            {
                // The wall clock has a glyph beside it. A countdown has a caption below.
                float width=timed || elapsed
                    ? Mathf.Max(Length(timed?"Time left":"Elapsed",Letters.Body),Length("000:00",Letters.Body))+16
                    : Length("00:00",Letters.Body)+44;
                score.width-=Mathf.Max(timed?84:100,Mathf.Ceil(width));
            }
            float mid=score.center.x;
            bool rescue=Stranded;
            string task,details;
            if (play.Watching)
            {
                task="Your army is out of the battle";
                details=ArmiesFighting();
            }
            else if (timed)
            {
                task=MissionOrder(score.width-12);
                details=rescue ? RescueOrder(score.width-10) : MissionStatus(score.width-10);
            }
            else
            {
                bool lost=Game.Sites[0].Lost;
                task=lost ? "Retake your HQ" : Game.Sites[0].Capture>0 ? "Defend your HQ" :
                    rules.Pairs ? "Take both enemy HQs" : rules.TeamCount>2 ? "Be the last army with an HQ" : rules.Contest.Sandbox ? rules.Contest.Title : "Take the enemy HQ";
                details=lost ? Join("RESERVE  ",TimeLabel.Seconds(Game.Own.CommandLeft(Game.Ticks))) :
                    Game.Sites[0].Capture>0 ? Phrase("{0}% OVERRUN",Mathf.RoundToInt(Game.Sites[0].Capture*100)) : null;
            }
            if (hot && !(ExpandedMap && rules.Contest.EndsAtGate))
                hint=play.Watching ? "Show remaining armies" : rescue ? RescueOrder(float.PositiveInfinity) :
                    PickupBlocked ? TownHint(Game.Wells,labeled:true) :
                    Game.LastPickup ? Game.Viewer==1 ? "If this group doesn't get home, you lose" : "Stop this group and you win" : ObjectiveDetail(rules,Game.Map.Layout);
            if (details==null)
            {
                if (Length(task,Letters.Body,Type.Heavy)>score.width-54)
                    task=rules.Pairs ? "Take both enemy HQs" : rules.TeamCount>2 ? "Last army wins" : "Take enemy HQ";
                Sign("flag",new Vector2(score.x+24,score.center.y),Signs.Small,white);
                Text(task,mid+12,score.center.y,Letters.Body,white,Type.Heavy,Align.Center,max:score.width-54);
            }
            else
            {
                Text(task,mid,bar.y+bar.height*.32f,Letters.Body,white,Type.Heavy,Align.Center,max:score.width-12);
                Text(details,mid,bar.y+bar.height*.7f,Letters.Body,rescue || Game.LastPickup?white:paper,Type.Heavy,Align.Center,max:score.width-10);
            }
            if (score.width<bar.width)
            {
                var timer=new Rect(score.xMax+6,score.y,bar.xMax-score.xMax-6,score.height);
                Block(timer.x-3,timer.y+10,Hairline,timer.height-20,fieldRule);
                int seconds=timed?(rules.Deadline-Game.Ticks+19)/20:Game.Ticks/20;
                string time=timed || elapsed ? TownTime(Mathf.Max(0,seconds)) : Clock(showSeconds:false);
                if (timed || elapsed)
                {
                    Text(time,timer.center.x,bar.y+bar.height*.32f,Letters.Body,timed && seconds<=60?white:white,Type.Book,Align.Center,max:timer.width-10);
                    Text(timed?"Time left":"Elapsed",timer.center.x,bar.y+bar.height*.7f,Letters.Body,paper,align:Align.Center);
                }
                else
                {
                    if (hot && timer.Contains(mouse)) hint="Local time";
                    Sign("clock",new Vector2(timer.x+15,timer.center.y),Signs.Small,plain);
                    Text(time,timer.xMax-6,timer.center.y,Letters.Body,white,Type.Book,Align.Right,max:timer.width-36);
                }
            }
        }

        bool Stranded => play.EvacuationCarrier is { Disabled:true };
        string ConquestOrder(float width)
        {
            var rules=Game.Rules;
            string order=rules.Pairs ? "Take both enemy HQs and keep one of yours." : Objective(rules,Game.Map.Layout);
            if (Length(order,Letters.Body,Type.Heavy)<=width) return order;
            return rules.Pairs ? "Take two HQs, keep one" : rules.TeamCount>2 ? "Be the last with an HQ" : "Take theirs, keep yours";
        }

        string RescueOrder(float width)
        {
            string full=Phrase("Bring an empty truck and infantry within {0} m, repair it or tow it to HQ",Game.Own.TruckReach);
            return Length(full,Letters.Body,Type.Heavy)<=width ? full :
                Phrase("Empty truck and infantry within {0} m, repair or tow",Game.Own.TruckReach);
        }

        string ArmiesFighting()
        {
            int count=0;
            foreach (var army in Game.Armies) if (!army.Beaten) ++count;
            return Phrase("{0} armies still fighting",count);
        }

        int ExtraObjectiveRow => Stranded ? 48 : Game.Rules.Deadline>0 || Game.Armies.Count>2 ? 32 : 0;

        // Expanded objectives keep the score in place and expose map targets.
        void Objective()
        {
            float cx=ObjectiveCenter;
            var r=new Rect(cx-ScoreWidth*.5f,Edge,ScoreWidth,64+ExtraObjectiveRow);
            bool hot=Hitbox(r,Action.ToggleScore,"Hide objective details",shortcut:"Esc");
            TopPlate(r,hot);
            int left=(Game.Rules.Deadline-Game.Ticks+19)/20;
            float y=r.yMax-14;
            int seconds=Game.Ticks/20;
            string elapsed=!play.Prefs.Clock.Enabled ? null : seconds<3600 ? Minutes(seconds) : Phrase("{0}m",seconds/60);
            string timer=Game.Rules.Deadline>0 ? Minutes(left) : elapsed??"OPEN";
            float room=r.width-24-Gap-Length(timer,Letters.Body,Type.Book,.22f);
            if (Game.Rules.Deadline>0 && elapsed!=null)
            {
                Code(elapsed,r.x+12+room,y,muted,Letters.Small,Align.Right);
                room-=Gap+Length(elapsed,Letters.Small,Type.Book,.22f);
            }
            Text(play.Watching ? ArmiesFighting() : Game.Rules.Deadline>0 ? MissionStatus(room) : ConquestOrder(room),
                r.x+12,y,Letters.Body,paper,Type.Heavy,max:room);
            Code(timer,r.xMax-12,y,left<=60 && left>0?white:white,Letters.Body,Align.Right);
            if (Game.Rules.Deadline>0)
            {
                Text(MissionOrder(r.width-24),r.center.x,r.y+39,Letters.Body,white,Type.Heavy,Align.Center,max:r.width-24);
                if (Stranded) Text(RescueOrder(r.width-24),r.center.x,r.y+62,Letters.Body,white,Type.Heavy,Align.Center,max:r.width-24);
                bool evacuation=Game.Rules.Contest.Pickup;
                int count=evacuation ? 2 : Game.Towns.Count;
                float width=(r.width-12)/count;
                for (int i=0;i<count;i++)
                {
                    var cell=new Rect(r.x+6+i*width,r.y,width,32);
                    bool home=evacuation && i==1;
                    var town=home ? null : Game.Towns[i];
                    var action=home ? Game.Viewer==1 ? Action.LocateBase : Action.Enemy : Action.Town;
                    string tip=!home ? TownHint(town) : Game.Viewer==1 ?
                        "Right-click to send the loaded truck to HQ." : "Stop the truck before it reaches the enemy HQ.";
                    if (Hitbox(cell,action,tip,home ? 0 : i))
                        Paint(cell,Fade(paper,.12f));
                    Text(home ? Game.Company.Sites[0].Name : town.Name,cell.center.x,cell.center.y,Letters.Body,home ? OwnerTint(1) :
                        Game.IsGate(town) || evacuation ? white : town.RouteHeld ? OwnerTint(1) : paper,
                        Type.Heavy,Align.Center,max:cell.width-6);
                    if (!home) TownProgress(town,cell.x+5,cell.yMax-2,cell.width-10);
                }
                return;
            }
            for (int i=0;i<Game.Armies.Count;i++)
            {
                var f=ScoreArmy(i);
                bool ours=f==Game.Own;
                float column=(r.width-2*Gap)/2;
                var cell=new Rect(r.x+Gap+i%2*column,r.y+i/2*32,column,32);
                if (!f.Beaten && Hitbox(cell,ours?Action.LocateBase:Action.Enemy,id:ours?0:EnemySiteId(f,0)))
                {
                    Paint(cell,Fade(paper,.12f));
                    string rule=ours ? ObjectiveDetail(Game.Rules,Game.Map.Layout) : SiteAction(f.Sites[0]);
                    hint=Join(ours?"You · ":"Reported bases · ",Game.Rules.ArmyName(f.Side)," · ",rule);
                }
                var tint=ExtraObjectiveRow>0 ? OwnerTint(f.Side) : ours?friendlyMark:enemyMark;
                Sign("hq",new Vector2(cell.x+14,cell.center.y),Signs.Small,tint);
                string label=Game.Armies.Count>2 ? Game.Rules.ArmyName(f.Side) :
                    play.Lan.Active ? Join(Game.Rules.ArmyName(f.Side)," bases") : ours?"Your bases":"Enemy bases";
                Text(label,cell.x+28,cell.center.y,Letters.Body,paper,Type.Heavy,max:cell.width-100);
                if (f.Beaten)
                {
                    Text("Out",cell.xMax-6,cell.center.y,Letters.Body,muted,Type.Heavy,Align.Right);
                    continue;
                }
                int held = 0;
                float danger = 0;
                for (int j=0;j<f.Sites.Count;j++)
                {
                    var site=f.Sites[j];
                    if (!site.Plan.Base || !play.View.ShowsSite(site)) continue;
                    if (ours ? site.Lost : play.View.RivalSiteTaken(f,j)) continue;
                    ++held;
                    danger = Mathf.Max(danger,play.View.SiteCapture(site));
                }
                string state=ours && f.Sites[0].Lost ? Join(TimeLabel.Seconds(f.CommandLeft(Game.Ticks))," left") :
                    danger>0 ? Phrase(ours?"{0}% overrun":"{0}% taken",Mathf.RoundToInt(danger*100)) : Number(held);
                Text(state,cell.xMax-6,cell.center.y,Letters.Body,danger>0?(ours?enemyMark:friendlyMark):tint,align:Align.Right);
                if (danger>0)
                {
                    Block(cell.x+128,cell.y+22,58,2,steel);
                    Block(cell.x+128,cell.y+22,58*danger,2,ours?enemyMark:friendlyMark);
                }
            }
        }

        readonly List<(int index,int serial,int rank,float attention)> alerts=new(24);
        // The rows of the log, oldest first, and how many of the desk's lines they cover.
        readonly List<(Dispatch item,Group group,string grid,string body)> history=new(24);
        int historyRead;
        float RadioColumn => DrawerWidth-24-18-20;
        float radioPitch;
        (List<Dispatch> lines,int filter,float column,float letters) historyKey;
        static readonly string[] reportFilters={"All","Alerts","Losses"};
        int reportFilter,radioAnchor,radioFirst,radioRows;
        float radioWheel;
        internal Rect alertRail;
        float alertPitch;
        internal readonly List<(Dispatch item,Group group,string sign,string label)> warnings=new(12);
        const int WarningPitch=46, WarningRows=2;
        int timedReport;
        internal (float until,string label)[] timedAlerts;
        (string text,string heading,string speaker,bool urgent,int spoken,float until) subtitle;
        const float NewsFade=.2f;
        (float until,string label) TimedAlert(Dispatch item) => timedAlerts[item.Serial%timedAlerts.Length];

        // The desk keeps contiguous serials in a bounded, newest-first log. Time
        // each arrival once, even when the rail is hidden or the canvas redraws.
        void TimeReports(float now)
        {
            var log=Game.OwnDesk.Log;
            if (log.Count==0 || log[0].Serial==timedReport) return;
            timedAlerts??=new (float,string)[log.Capacity];
            foreach (var item in log)
            {
                if (item.Serial<=timedReport) break;
                if (!item.Urgent && item.Kind!=DeskUpdate.Decoyed) continue;
                string label=item.Kind==DeskUpdate.EnemyWork ? item.Text : StyleOf(item.Kind).Label;
                if (item.Kind==DeskUpdate.AttackStopped)
                {
                    // The last fact is the reason. The rail already shows the squad's name.
                    const string separator=" / ";
                    int split=item.Text.LastIndexOf(separator,System.StringComparison.Ordinal);
                    Debug.Assert(split>=0 && split+separator.Length<item.Text.Length,"Stopped attack lacks a reason");
                    if (split>=0) label+=" · "+item.Text[(split+separator.Length)..];
                }
                float life=play.Prefs.ReadingSeconds(label ?? item.Text,ReportSource(item)?.Call);
                // On first opening a running match the log can already be minutes old.
                float age=timedReport==0 ? (Game.Ticks-item.At)*Skirmish.Step : 0;
                timedAlerts[item.Serial%timedAlerts.Length]=(now+life+NewsFade-age,label);
            }
            timedReport=log[0].Serial;
        }

        // A failed reply stays on the order card. Only a new answer warrants another alert.
        internal bool ShowFailure(Group g,string text,float now)
        {
            ref var last=ref tracks[g.Id].Failure;
            if (last.order!=g.Issued || last.reply!=g.Reply)
                last=(g.Issued,g.Reply,now+play.Prefs.ReadingSeconds(text,g.Call)+NewsFade);
            return g.WorkBlocked || now<last.until;
        }

        readonly struct ReportStyle
        {
            internal readonly string Label,Sign;
            internal readonly bool Loss,Enemy,Live;
            internal ReportStyle(string label,string sign="radio",bool loss=false,bool enemy=false,bool live=false) =>
                (Label,Sign,Loss,Enemy,Live)=(label,sign,loss,enemy,live);
        }
        static ReportStyle StyleOf(DeskUpdate kind) => kind switch
        {
            DeskUpdate.EnemyInfantry => new("Enemy infantry","rifles",enemy:true),
            DeskUpdate.EnemyVehicle => new("Enemy vehicle","tank",enemy:true),
            DeskUpdate.EnemyAircraft => new("Enemy helicopter","gunship",enemy:true),
            DeskUpdate.EnemyAirDefence => new("Enemy air defence","airdefence",enemy:true),
            DeskUpdate.UnderFire or DeskUpdate.Pinned or DeskUpdate.ManDown => new(null,live:true),
            DeskUpdate.Incoming => new("Incoming","alarm"),
            DeskUpdate.DoorClash => new("Fight at the door"),
            DeskUpdate.Restored => new("Back online"),
            DeskUpdate.Abandoned => new("Abandoned","alarm",loss:true),
            DeskUpdate.Surrender => new("Surrendered","alarm",loss:true),
            DeskUpdate.LowAmmo => new("Low ammo","ammo",live:true),
            DeskUpdate.EmptyAmmo => new("Out of ammo","ammo",live:true),
            DeskUpdate.Killed => new("Killed","dead",loss:true),
            DeskUpdate.SquadLost => new("Squad lost","dead",loss:true),
            DeskUpdate.Disabled => new("Disabled","alarm"),
            DeskUpdate.TownLost => new("Town lost","town",loss:true),
            DeskUpdate.EnemyDestroyed => new("Vehicle destroyed","ack"),
            DeskUpdate.DroneUnderFire => new("Drone under fire","alarm"),
            DeskUpdate.DroneLost => new("Scout drone lost","dead",loss:true),
            DeskUpdate.EnemyDroneDown => new("Enemy drone down","ack"),
            DeskUpdate.EnemyAbandoned => new("Vehicle abandoned","board"),
            DeskUpdate.EnemyDisabled => new("Vehicle immobilized","stuck"),
            DeskUpdate.Impact => new("Impact","target"),
            DeskUpdate.EnemyDown => new("Enemy down","ack"),
            DeskUpdate.Course => new("Town count","town"),
            DeskUpdate.Missile => new("Incoming missile","alarm"),
            DeskUpdate.Duel => new("Armor duel","tank"),
            DeskUpdate.Destroyed => new("Destroyed","dead",loss:true),
            DeskUpdate.FireMission => new("Fire mission"),
            DeskUpdate.Smoke => new("Smoke"),
            DeskUpdate.AttackStopped => new("Attack stopped","stuck"),
            DeskUpdate.HoldingBack => new("Holding back"),
            DeskUpdate.TruckLost => new("Truck lost","dead",loss:true),
            DeskUpdate.LineLost => new("Line lost","stuck"),
            DeskUpdate.Evacuate => new("To HQ"),
            DeskUpdate.Contested => new("Contested","town"),
            DeskUpdate.Losing => new("Losing ground","town"),
            DeskUpdate.NeedBlock => new("Need a block","town"),
            DeskUpdate.Unoccupied => new("Unoccupied","town"),
            DeskUpdate.Neutral => new("Neutral","town"),
            DeskUpdate.Retaken => new("Retaken"),
            DeskUpdate.Taken => new("Captured"),
            DeskUpdate.SiteOverrun => new("Overrun","alarm"),
            DeskUpdate.SiteLost => new("Site lost","dead",loss:true),
            DeskUpdate.HeadquartersLost => new("HQ lost","dead",loss:true),
            DeskUpdate.Collapsed => new("Collapsed"),
            DeskUpdate.Damaged => new("Damaged"),
            DeskUpdate.RoadBlocked => new("Road blocked","stuck"),
            DeskUpdate.RunnerLost => new("Runner down","dead",loss:true),
            DeskUpdate.NeedRunner => new("Need runner"),
            DeskUpdate.CrewDown => new("Crew down"),
            DeskUpdate.Unmanned => new("Unmanned"),
            DeskUpdate.ExitBlocked => new("Exit blocked","stuck"),
            DeskUpdate.EnemySurrender => new("Enemy gave up"),
            DeskUpdate.EnemySite => new("Enemy site"),
            DeskUpdate.EnemyWork => new(null,"eye",enemy:true),
            DeskUpdate.PhoneCut => new("Phone cut","phoneoff"),
            DeskUpdate.Wired => new("Leave bridge"),
            DeskUpdate.Mine => new("Move clear"),
            DeskUpdate.Decoyed => new("Decoy worked"),
            DeskUpdate.Hazard => new("Hazard"),
            DeskUpdate.EngineHeard => new("Engine heard"),
            DeskUpdate.Interrupted => new("Work halted"),
            _ => new("Radio alert")
        };

        Group ReportSource(Dispatch item) => (uint)item.Unit<Units.Count ? Units[item.Unit] : null;
        readonly Dictionary<string,string> corrected=new();
        internal string ReportText(Dispatch item) => DisplayFacts(item.Text);
        string DisplayFacts(string source) => source!=null && source.Contains(" / ") ?
            Cached(corrected,source,static s=>s.Replace(" / "," · ")) : source;

        internal void FilterReports(int index)
        {
            reportFilter=index;
            radioFirst=radioAnchor=0;
            radioWheel=0;
            SetVerticesDirty();
        }

        internal void ScrollReports(float wheel)
        {
            radioWheel-=wheel;
            int steps=(int)radioWheel;
            if (steps==0) return;
            radioWheel-=steps;
            SeekReports(radioFirst+steps);
        }

        internal void SeekReports(int first)
        {
            radioFirst=Mathf.Clamp(first,0,Mathf.Max(0,history.Count-radioRows));
            radioAnchor=radioFirst==0 ? 0 : history[^(radioFirst+1)].item.Serial;
            SetVerticesDirty();
        }

        // Keep the row the player is reading still when a new dispatch arrives.
        void ReportHistory(Rect body)
        {
            if (DistrictRadio && play.First is Group unit) RadioLink(unit);
            LogIcon(new Vector2(body.x+17,body.y+20),paper);
            Text(BattleKeys.Caption(Action.Traffic),body.x+40,body.y+20,Letters.Head,white,Type.Heavy);
            KeyLabel(Shortcut(Action.Traffic),body.xMax-48,body.y+20);
            ToolIcon(new Rect(body.xMax-42,body.y,42,40),"close",Action.Traffic,"Close log");
            if (DistrictRadio)
            {
                body.yMax-=44;
                RadioSwitch(new Rect(body.x,body.yMax+6,body.width,36));
            }
            for (int i=0;i<reportFilters.Length;i++)
            {
                float third=body.width/reportFilters.Length;
                var tab=new Rect(body.x+third*i,body.y+45,third-3,32);
                PanelTab(tab,reportFilters[i],Action.ReportFilter,i,reportFilter==i);
            }
            // Only lines not yet read are wrapped: a long battle has thousands.
            var lines=Game.OwnDesk.History;
            var key=(lines,reportFilter,RadioColumn,Tall(Letters.Body));
            if (historyKey!=key)
            {
                history.Clear();
                historyRead=0;
                radioPitch=ReportHead+42;
                historyKey=key;
            }
            for (;historyRead<lines.Count;historyRead++)
            {
                var item=lines[historyRead];
                if (item.Kind is DeskUpdate.Received or DeskUpdate.Arrived || reportFilter==1 && !item.Urgent || reportFilter==2 && !StyleOf(item.Kind).Loss) continue;
                var prev=history.Count>0 ? history[^1].item : default;
                // The same news again takes the older row's place.
                if (history.Count>0 && item.ObservedAt==prev.ObservedAt &&
                    item.Position==prev.Position && item.Text==prev.Text && item.Urgent==prev.Urgent) history.RemoveAt(history.Count-1);
                var group=ReportSource(item);
                string grid=item.Position is Vector2 p ? GridName(p) : null;
                string message=ReportText(item);
                if (group!=null && message.StartsWith(group.Call,System.StringComparison.Ordinal)) message=message.Substring(group.Call.Length).TrimStart(' ','·');
                if (grid!=null && message.EndsWith(Join(" · ",grid),System.StringComparison.Ordinal))
                    message=message.Substring(0,message.Length-grid.Length-3);
                if (!item.Load.HasValue) radioPitch=Mathf.Max(radioPitch,ReportHead+4+WrappedCopy(message,RadioColumn));
                history.Add((item,group,grid,message));
            }
            float y=body.y+85;
            radioRows=Mathf.Max(1,Mathf.FloorToInt((body.yMax-42-y)/radioPitch));
            int end=Mathf.Max(0,history.Count-radioRows);
            radioFirst=0;
            if (radioAnchor!=0)
            {
                while (radioFirst<end && history[^(radioFirst+1)].item.Serial>radioAnchor) ++radioFirst;
                if (radioFirst==0) radioAnchor=0;
            }
            if (history.Count==0) Text(reportFilter==2?"No losses reported":reportFilter==1?"No recent alerts":"No reports yet",body.x+8,y+22,Letters.Body,muted);
            for (int i=0;i<radioRows && radioFirst+i<history.Count;i++)
            {
                var (item,group,grid,message)=history[^(radioFirst+i+1)];
                ReportCard(new Rect(body.x,y+i*radioPitch,body.width-(end>0?18:0),radioPitch-4),item,group,grid,message);
            }
            if (end>0)
            {
                float x=body.xMax-12, length=radioRows*radioPitch-4;
                Block(x,y,8,length,slate);
                float size=length*radioRows/history.Count;
                Block(x,y+(length-size)*radioFirst/end,8,size,white);
                float step=length/(end+1);
                for (int i=0;i<=end;i++) Hitbox(new Rect(x-4,y+i*step,16,step),Action.ReportScroll,id:i);
            }
            if (alerts.Count>0) StationButton(new Rect(body.x,body.yMax-32,ButtonWidth("Next alert",Action.NextAlert),32),"Next alert",Action.NextAlert,0,white,key:Shortcut(Action.NextAlert));
            float back=ButtonWidth("Return",Action.ReturnView);
            if (play.CanReturn) StationButton(new Rect(body.xMax-back,body.yMax-32,back,32),"Return",Action.ReturnView,0,paper,key:Shortcut(Action.ReturnView));
        }

        internal string ReportAge(Dispatch item,bool compact=false)
        {
            int seconds=ReportAge(item.ObservedAt);
            if (seconds==0) return "Now";
            string age=seconds<60 ? TimeLabel.Seconds(seconds) : Phrase("{0} min",seconds/60);
            return compact ? age : Join(age," ago");
        }

        Rect RadioLinkBounds => new(20,Mathf.Max(93,alertRail.yMax+10),265,168);

        void RadioLink(Group g)
        {
            var r=RadioLinkBounds;
            PanelPlate(r,smoke);
            if (r.Contains(mouse)) hint=RadioHelp(g);
            var p=new Vector2(r.x+32,r.y+24);
            UnitSign(g.Stats,p,Signs.Large,friendlyMark);
            Text(g.Call,r.x+62,p.y,Letters.Body,white,Type.Heavy,max:154);
            Code(GridName(g.Position),r.xMax-13,p.y,muted,Letters.Body,Align.Right);
            Block(r.x+13,r.y+45,r.width-26,1,fieldRule);
            bool linked=CoveredByRadio(g.Position);
            void Line(int i,string key,string value,Color32 tint)
            {
                float at=r.y+65+i*28;
                Text(key,r.x+13,at,Letters.Body,paper);
                Text(value,r.xMax-13,at,Letters.Body,tint,Type.Heavy,Align.Right,max:144);
            }
            Line(0,"Order",MessageTime(g),g.Pending || OrderProblem(g)?white:white);
            Line(1,"Last delay",g.ReportedAt<0?"No report":TenthsOfSecond(Mathf.RoundToInt(g.LinkSeconds*10)),white);
            Line(2,"Radio",Skirmish.RadioName(g.Radio),white);
            Line(3,"Coverage",linked?"In range":"Outside range",linked?friendlyMark:white);
        }

        float ButtonWidth(string label,Action action) => Mathf.Ceil(Length(label,Letters.Body)+KeySpace(Shortcut(action)))+3*Gap;

        // The line with the sender, above what he says.
        float ReportHead => Cell(Signs.Middle)+Gap*.5f;

        string PlaceWithin(string words,string grid,float room,float spacing=0) =>
            Length(words,Letters.Body,spacing:spacing)<=room ? words : grid;

        void ReportCard(Rect r,Dispatch item,Group group,string grid,string message)
        {
            var style=StyleOf(item.Kind);
            var tint=style.Loss || item.Urgent ? white : GoodNews(item.Kind) ? friendlyMark : muted;
            bool locate=play.CanVisit && (item.Position.HasValue || group is { ReportedAt:>=0 });
            string text=ReportText(item);
            bool hot=Hitbox(r,locate?Action.VisitReport:Action.Block,null,item.Serial);
            if (hot)
            {
                hint=locate?Join(VisitTip(item),"  ·  ",text):text;
                Paint(r,fieldHover);
            }
            Block(r.x,r.y+5,2,r.height-10,tint);
            var at=new Vector2(r.x+Gap+Cell(Signs.Middle)*.5f,r.y+ReportHead*.5f);
            if (item.Heard) Sign("waveform",at,Signs.Middle,tint);
            else if (style.Enemy)
            {
                Sign("hostile",at,Signs.Middle,enemyMark);
                Sign(style.Sign,at,Signs.Small,ink);
            }
            else if (group!=null) UnitSign(group.Stats,at,Signs.Middle,friendlyMark);
            else Sign(style.Sign,at,Signs.Small,tint);
            float left=at.x+Cell(Signs.Middle)*.5f+Gap, right=r.xMax-Gap;
            string age=ReportAge(item), from=item.Load?.Depot??group?.Call??"Command";
            if (grid!=null)
            {
                // The place in words where the row has room for it beside the whole name and age,
                // and the line below doesn't say it already.
                string words=Game.Location(item.Position.Value);
                string place=message.Contains(DisplayFacts(words)) ? grid : PlaceWithin(words,grid,
                    right-left-Length(from,Letters.Body,Type.Heavy)-Length(age,Letters.Body)-3*Gap,.22f);
                Code(place,right,at.y,muted,Letters.Body,Align.Right);
                right-=Length(place,Letters.Body,spacing:.22f)+1.5f*Gap;
            }
            Text(age,right,at.y,Letters.Body,muted,align:Align.Right);
            Text(from,left,at.y,Letters.Body,white,Type.Heavy,max:right-Length(age,Letters.Body)-Gap-left);
            if (item.Load is { } load)
            {
                OrderResource("box",Phrase("+{0}",load.Supplies),r.x+12,r.y+ReportHead+13);
                if (load.People>0) OrderResource("people",Phrase("+{0}",load.People),r.x+94,r.y+ReportHead+13);
                OrderResource("ammo","Restocked",r.x+(load.People>0 ? 163 : 94),r.y+ReportHead+13);
                return;
            }
            int before=ellipses;
            float height=WrappedCopy(message,RadioColumn,r.x+10,r.y+ReportHead,item.Urgent?white:paper);
            Debug.Assert(before==ellipses && ReportHead+4+height<=radioPitch,"Radio text must fit its rows");
        }

        // A negative serial identifies a live condition independently of its
        // place in the rail. Never navigate to a simulation transform.
        void Problem(int id,string name,string problem,Vector2 point,int at,string sign,Group group=null,DeskUpdate kind=DeskUpdate.None)
        {
            var item=new Dispatch(Game.Ticks,kind,Join(name,"  ·  ",problem),true,-id-1,point,at,unit:group?.Id??-1);
            warnings.Add((item,group,sign,problem));
        }

        const int Unshown=-1; // Recent reports follow active warnings.

        // Keep one ordering for clicks and keyboard visits. Moving the mouse to
        // a row or visiting its position must not move the next row underneath it.
        internal void OrderWarnings()
        {
            bool changed=alerts.Count!=warnings.Count;
            if (!changed)
                foreach (var row in alerts)
                {
                    // A row that has had its time, or stands behind the worst news of its fight, makes room.
                    var (item,_,sign,_)=warnings[row.index];
                    if (item.Serial!=row.serial || row.rank!=(sign==null ? Unshown : WarningRank(item))) { changed=true; break; }
                }
            if (!changed) return;
            alerts.Clear();
            for (int i=0;i<warnings.Count;i++)
            {
                var (item,_,sign,_)=warnings[i];
                int rank=sign==null ? Unshown : WarningRank(item);
                float attention=0;
                if (sign!=null)
                {
                    var point=item.Position.Value;
                    float distance=DistrictOpen ? PointerDistanceSquared(MapPoint(point)) :
                        Place(point.World(Game.Map.Elevation(point)),out var at) ? PointerDistanceSquared(at) : float.PositiveInfinity;
                    attention=Attention(item.Kind,distance);
                }
                // Sort by urgency first. Break ties once when the set changes.
                int slot=alerts.Count;
                alerts.Add(default);
                while (slot>0)
                {
                    var prior=alerts[slot-1];
                    if (prior.rank>rank || prior.rank==rank && (prior.attention>attention ||
                        prior.attention==attention && prior.serial>=item.Serial)) break;
                    alerts[slot]=prior;
                    --slot;
                }
                alerts[slot]=(i,item.Serial,rank,attention);
            }
        }

        internal string CasualtyLabel(Group g)
        {
            int down=Mathf.Max(0,g.Reports.Length-g.Dead-g.Present);
            return down>0?Phrase("{0} down",down):Phrase("{0} hurt",g.Wounded);
        }

        string DamageCaption(Group g,int count)
        {
            if (g.Stats.Human) return Phrase("{0} killed",count);
            ref readonly var hull=ref g.Reports[0];
            if (hull.Condition==Condition.Dead) return "Destroyed";
            if (hull.Condition==Condition.Unable) return "Abandoned";
            if (g.Disabled) return "Disabled";
            if (g.Vehicle.Burning(hull.Injuries)) return "On fire";
            return count>1 ? Phrase("Hull hit ×{0}",count) : "Hull hit";
        }

        float NewsTop => Mathf.Max(Mathf.Max(TrainingVisible?TrainingBounds.yMax+Gap:RailTop,ReturnPlate.yMax+Gap),
            speedsOpen?SpeedChoices.yMax+Gap:0);
        // Radio calls, warnings and order answers are read at the law's size for orders (Letters.Head), not for labels.
        float CaptionPitch => Mathf.Max(18,Tall(Letters.Head)+1);
        float AlertSign => Cell(Signs.Middle)+2*Gap;
        float WarningTop => quickRoster.x<322 ? Mathf.Max(NewsTop,quickRoster.yMax+6) : NewsTop;
        float CaptionHeight(int lines) => 40+CaptionPitch*lines;

        readonly List<Vector2> decoyReports=new();

        void MeasureMessages()
        {
            decoyReports.Clear();
            warnings.Clear();
            alertRail=ticker=default;
            float now=FilmTime.Now;
            TimeReports(now);
            if (play.Watching) { alerts.Clear(); return; }
            // The supply map has no room for the rail, but the way to a loss stays open.
            if (SupplyOpen) { UnreadWarnings(); OrderWarnings(); return; }
            // The log is newest first. Keep every radio entry, but only the
            // latest fix for each unit is a destination in the alert rail.
            const int damageWindow=10*Production.TicksPerSecond;
            foreach (var item in Game.OwnDesk.Log)
            {
                if (item.Kind==DeskUpdate.Decoyed && item.Position is Vector2 decoy && now<TimedAlert(item).until &&
                    !decoyReports.Contains(decoy)) decoyReports.Add(decoy);
                // A sound has a witness, no fix. A marked mine has a fix.
                if (item.Heard && item.Urgent &&
                    ReportSource(item) is { LostAt:<0 } witness && now<TimedAlert(item).until)
                    tracks[witness.Id].Heard??=item.Text;
                // A salvo can threaten several squads at once. Keep all their
                // destinations ahead of persistent trouble in both the rail and N.
                if (item.Kind==DeskUpdate.Incoming && item.Position.HasValue && now<TimedAlert(item).until)
                {
                    var style=StyleOf(item.Kind);
                    var squad=ReportSource(item);
                    if (squad!=null)
                    {
                        if (tracks[squad.Id].Incoming) continue;
                        tracks[squad.Id].Incoming=true;
                    }
                    warnings.Add((item,squad,style.Sign,style.Label));
                }
                if (!item.Urgent || item.Damage is not { } hit) continue;
                if (hit.Count==0 && !Units[hit.Unit].Disabled) continue;
                ref var damage=ref tracks[hit.Unit].Damage;
                if (damage.serial==0)
                {
                    if (now>=TimedAlert(item).until) continue;
                    damage=(item.Serial,item.At,hit.Count);
                }
                else if (damage.at-item.At<damageWindow) damage.count+=hit.Count;
            }
            // A squad outside the selection has no card to explain its state.
            // Give each incident a stable visit target even if two share a grid.
            for (int pass=0;pass<2;pass++)
            foreach (var g in rosterUnits)
            {
                if (g.ReportedAt<0 || g.Safe || g.LostAt>=0 || tracks[g.Id].Picked!=(pass==1)) continue;
                ref var t=ref tracks[g.Id];
                if (t.Incoming || t.Damage.serial!=0 && !g.Stats.Human) continue;
                if (t.Trouble.sign=="bearing")
                {
                    bool recent=firstFireUntil.TryGetValue(g.Id,out float until) && now<until;
                    Problem(g.Id*16+7,g.Call,FireReport(g),g.Position,g.ReportedAt,recent?"bearing":null,g,DeskUpdate.UnderFire);
                }
                if (t.Damage.serial==0 && g.Wounded>0 && t.Trouble.sign!="litter" && now<t.CasualtyUntil)
                    Problem(g.Id*16+11,g.Call,CasualtyLabel(g),g.Position,g.ReportedAt,"wounded",g,DeskUpdate.ManDown);
            }
            for (int i=0;i<Game.Sites.Count;i++)
            {
                var site=Game.Sites[i];
                if (site.Lost) continue;
                bool cut=Game.RadioCut(site);
                if (cut) waitingOnStock[site]=Game.Ticks;
                else if (waitingOnStock.TryGetValue(site,out int lastCut) && site.ReportedAt>lastCut) waitingOnStock.Remove(site);
                if (site.Capture>0) Problem(i*4,site.Name,"Under attack",site.Position,Game.Ticks,"alarm",kind:DeskUpdate.SiteOverrun);
                else if (cut) Problem(i*4+1,site.Name,"Radio is jammed",site.Position,Game.Ticks,"phoneoff");
            }
            foreach (var g in rosterUnits)
            {
                if (g.ReportedAt<0 || g.Safe || g.LostAt>=0) continue;
                ref var track=ref tracks[g.Id];
                var trouble=track.Trouble;
                if (trouble.sign=="failed" && !ShowFailure(g,trouble.text,now)) continue;
                if (!track.Incoming && trouble.text!=null && trouble.sign!="bearing" && (g.Stats.Human || track.Damage.serial==0))
                    Problem(g.Id*16+3,g.Call,trouble.text,g.Position,track.Warning.at,now<track.Warning.until?trouble.sign:null,g,
                        trouble.sign=="pinned" ? DeskUpdate.Pinned : DeskUpdate.None);
            }
            for (int i=0;i<Game.Towns.Count;i++)
            {
                var town=Game.Towns[i];
                if (town.Contested && Game.Relative(town.Owner)==1)
                    Problem(i*4+2,town.Name,"Contested",town.Center,Game.Ticks,"town",kind:DeskUpdate.Contested);
            }

            // Visit report cycles unexpired alerts, including those below the visible rows.
            // Older reports can still be opened directly from the log.
            foreach (var item in Game.OwnDesk.Log)
            {
                if (!item.Urgent || !item.Position.HasValue || item.Kind==DeskUpdate.Incoming ||
                    now>=TimedAlert(item).until || Covered(item) || item.Serial==Headline) continue;
                if (item.Kind==DeskUpdate.DroneUnderFire && Units[item.Unit].FlightState==DroneState.Refitting) continue;
                if (item.Damage is { } hit)
                {
                    var damage=tracks[hit.Unit].Damage;
                    if (damage.serial!=item.Serial || tracks[hit.Unit].Incoming) continue;
                    var group=Units[hit.Unit];
                    warnings.Add((item,group,group.Stats.Human || group.Dead>0 ? "dead" : "alarm",DamageCaption(group,damage.count)));
                    continue;
                }
                bool repeated=false;
                foreach (var (row,_,_,_) in warnings)
                    if (row.Position==item.Position && row.Kind==item.Kind && row.Unit==item.Unit) { repeated=true; break; }
                if (repeated) continue;
                var style=StyleOf(item.Kind);
                warnings.Add((item,ReportSource(item),style.Live?null:style.Sign,TimedAlert(item).label));
            }
            UnreadWarnings();
            GatherFights();
            OrderWarnings();
            if (play.Mode is (Tool.Select or Tool.Build) && play.House==null && !DetailsOpen && warnings.Count>0)
            {
                float top=WarningTop;
                float bottom=!ExpandedMap && card.width>0 ? card.y : h-96;
                int count=Mathf.Clamp((int)((bottom-top)/WarningPitch),0,Mathf.Min(WarningRows,alerts.Count));
                while (count>0 && warnings[alerts[count-1].index].sign==null) --count;
                if (count>0)
                {
                    float railWidth=204;
                    alertPitch=WarningPitch;
                    for (int i=0;i<count;i++)
                    {
                        var (item,group,_,label)=warnings[alerts[i].index];
                        float end=ShowReportAge(item) ? Length(ReportAge(item,compact:true),Letters.Body)+2*Gap : 0;
                        string place=AlertPlace(item,group);
                        if (place!=null) end+=Length(place,Letters.Head,Type.Heavy)+10;
                        railWidth=Mathf.Max(railWidth,Mathf.Ceil(AlertSign+Gap+Length(label,Letters.Head)+end)+1);
                    }
                    railWidth=Mathf.Min(railWidth,MessageRoom);
                    for (int i=0;i<count;i++)
                    {
                        var (item,group,_,label)=warnings[alerts[i].index];
                        alertPitch=Mathf.Max(alertPitch,AlertCopy(AlertPlace(item,group),label,railWidth-AlertSign-Gap)+14);
                    }
                    count=Mathf.Clamp((int)((bottom-top)/alertPitch),1,count);
                    alertRail=new Rect(Edge,top,railWidth,count*alertPitch-3);
                }
            }
            MeasureCaption(now);
        }

        // Riding along, at the wheel or looking from the aircraft only the radio line stays of the messages.
        void RidersRadio()
        {
            alertRail=ticker=default;
            if (play.Watching) return;
            MeasureCaption(FilmTime.Now);
            // Over the aircraft's picture it is a subtitle above the controls; the top holds the readouts.
            if (play.InAir && ticker.width>0) ticker.position=new Vector2((w-ticker.width)*.5f,h-AirControls-Gap-ticker.height);
            Messages();
        }

        void MeasureCaption(float now)
        {
            var net=play.Voices;
            if (!play.Prefs.Radio.Enabled || net==null) { subtitle=default; return; }
            // Never clear a caption mid-speech. A new call replaces the old text
            // and its visit target together, without delaying the radio.
            if (net.Caption is string line)
            {
                if (!ReferenceEquals(line,subtitle.text) || net.Speaker!=subtitle.speaker || net.Spoken!=subtitle.spoken)
                    subtitle=(line,net.Heading,net.Speaker,net.Urgent,net.Spoken,now+play.Prefs.ReadingSeconds(line,net.Heading));
            }
            else
            {
                if (now>=subtitle.until || ReferenceEquals(subtitle.text,net.CutCaption)) { subtitle=default; return; }
                subtitle.spoken=-1;
            }
            // A squad can raise an alert and answer a different order at the same time.
            // Keep the speaker with the words and give the alert its own destination.
            // The line widens with its letters, so two lines still hold as many words.
            float most=Mathf.Min(OrderWidth*Tall(Letters.Head)/Tall(Letters.Body),MessageRoom);
            var (first,second)=spoken.Fit(this,subtitle.text,most-AlertSign-Gap,Letters.Head);
            float wide=Mathf.Max(Length(first,Letters.Head),Length(second,Letters.Head));
            float size=Mathf.Min(MessageRoom,Mathf.Max(wide,Length(subtitle.heading,Letters.Head,Type.Heavy))+AlertSign+Gap);
            float topLine=WarningTop;
            if (alertRail.width>0)
            {
                topLine=alertRail.yMax+Gap;
                alertRail.width=size=Mathf.Max(size,alertRail.width);
            }
            ticker=new Rect(Edge,topLine,size,CaptionHeight(second==null?1:2));
            // Under the units the radio line can reach a headquarters panel on the left. It goes beside it.
            if (Station!=null && stationLeft && ticker.Overlaps(stationPanel)) ticker.x=stationPanel.xMax+Gap;
        }

        // Beside an open order panel the news keep to what it leaves of the screen.
        float MessageRoom => OrdersOpen ? orderBounds.x-Gap-Edge : float.PositiveInfinity;

        // Live conditions have no report age. The log still timestamps the original call.
        static bool ShowReportAge(in Dispatch item) => item.Serial>0 && !FightNews(item.Kind);

        string AlertPlace(in Dispatch item,Group group) => FightPlace(item) ?? (StyleOf(item.Kind).Enemy ? null : group?.Call);

#if UNITY_EDITOR
        internal float CheckAlertLine() => AlertCopy(null,"Under attack",float.PositiveInfinity);
#endif

        // The place and what happened there: in one line where they fit, otherwise the news below the place.
        float AlertCopy(string place,string label,float width,float x=0,float y=0,Color32 tint=default)
        {
            float line=LinePitch(Letters.Head), start=place==null ? 0 : Length(place,Letters.Head,Type.Heavy)+10;
            bool below=start>0 && start+Length(label,Letters.Head)>width;
            if (place!=null && tint.a!=0) Text(place,x,y+line*.5f,Letters.Head,white,Type.Heavy,max:width);
            if (below) (start,y)=(0,y+line);
            return (below?line:0)+WrappedCopy(label,width-start,x+start,y,tint,Letters.Head,line);
        }

        internal Dispatch Alert(int serial,int previous,int first,out int head)
        {
            head=alerts.Count==0?0:alerts[0].serial;
            if (serial!=0 && (Unread(serial)?.Item ?? CatchUp.Find(serial)) is { } known) return known;
            if (serial>0)
            {
                var said=Game.OwnDesk.History;
                if (serial<=said.Count) return said[serial-1];
            }
            else if (serial<0)
            {
                foreach (var row in warnings) if (row.item.Serial==serial) return row.item;
            }
            else if (alerts.Count>0)
            {
                if (first==head)
                    for (int i=0;i<alerts.Count-1;i++) if (alerts[i].serial==previous) return warnings[alerts[i+1].index].item;
                return warnings[alerts[0].index].item;
            }
            return default;
        }

        string VisitTip(Dispatch item) => play.Visiting(Action.VisitReport,item.Serial) ? "Back to the previous view" : "Go to report";

        void Messages()
        {
            for (int i=0;i*alertPitch<alertRail.height;i++)
            {
                var (item,group,sign,label)=warnings[alerts[i].index];
                var row=new Rect(alertRail.x,alertRail.y+i*alertPitch,alertRail.width,alertPitch-3);
                bool hot=Hitbox(row,play.CanVisit?Action.VisitReport:Action.Block,null,item.Serial);
                if (hot)
                {
                    string visit=play.CanVisit ? Join(" · ",VisitTip(item)) : null;
                    if (i==0 && play.CanVisit && Shortcut(Action.NextAlert) is string key) visit=Join(visit," · ",key);
                    hint=Join(ReportText(item)," · ",ReportAge(item),visit);
                }
                float prior=opacity;
                float until=Unread(item.Serial) is { } notice ? RowLeft(notice) : item.Serial>0 ? TimedAlert(item).until :
                    sign=="failed" && group!=null && !group.WorkBlocked ? tracks[group.Id].Failure.until :
                    sign=="wounded" && group!=null ? tracks[group.Id].CasualtyUntil :
                    item.Kind==DeskUpdate.UnderFire && firstFireUntil.TryGetValue(item.Unit,out float end) ? end :
                    group!=null ? tracks[group.Id].Warning.until : float.PositiveInfinity;
                if (!hot) opacity*=Mathf.Clamp01((until-FilmTime.Now)/NewsFade);
                Plate(row,hot?smokeHot:smoke,rim);
                bool enemy=StyleOf(item.Kind).Enemy;
                Sign(sign,new Vector2(row.x+AlertSign*.5f,row.center.y),Signs.Middle,enemy?enemyMark:white);
                float start=row.x+AlertSign;
                string place=AlertPlace(item,group);
                float room=row.xMax-Gap-start, height=AlertCopy(place,label,room);
                AlertCopy(place,label,room,start,row.center.y-height*.5f,white);
                start+=(place==null?0:Length(place,Letters.Head,Type.Heavy)+10)+Length(label,Letters.Head)+Gap;
                if (ShowReportAge(item))
                {
                    string age=ReportAge(item,compact:true);
                    if (Length(age,Letters.Body)<=row.xMax-Gap-start)
                        Text(age,row.xMax-Gap,row.center.y,Letters.Body,paper,align:Align.Right);
                }
                opacity=prior;
            }

            if (ticker.width==0) return;
            var (first,second)=spoken.Lines;
            var r=ticker;
            Group speaker=null;
            foreach (var g in Units)
                if (g.Call==subtitle.speaker && g.ReportedAt>=0) { speaker=g; break; }
            // A subtitle over the aircraft's picture takes no click from the contact beneath it.
            if (play.InAir) { }
            else if (LowView) Hitbox(r,Action.Block);
            else if (speaker!=null && play.CanVisit) Hitbox(r,Action.Speaker,play.Visiting(Action.Speaker,speaker.Id) ? "Back to the previous view" : "Go to the speaker's last report",speaker.Id);
            else Hitbox(r,Action.Traffic,"Open log",shortcut:Shortcut(Action.Traffic));
            Plate(r,smoke,rim);
            Sign("waveform",new Vector2(r.x+AlertSign*.5f,r.y+18),Signs.Middle,subtitle.urgent?enemyMark:friendlyMark);
            Text(subtitle.heading,r.x+AlertSign,r.y+18,Letters.Head,white,Type.Heavy);
            float baseline=r.y+30+CaptionPitch*.5f;
            Text(first,r.x+AlertSign,baseline,Letters.Head,white,max:r.width-AlertSign-Gap);
            if (second!=null) Text(second,r.x+AlertSign,baseline+CaptionPitch,Letters.Head,white,max:r.width-AlertSign-Gap);
        }

        WrappedLine spoken;

        internal struct WrappedLine
        {
            string source;
            float width,tall;
            (string first,string second) lines;
            internal (string first,string second) Lines => lines;

            internal (string first,string second) Fit(FieldHud hud,string text,float available,Letters size=Letters.Body)
            {
                float em=hud.Tall(size);
                if (ReferenceEquals(source,text) && width==available && tall==em) return lines;
                source=text;
                width=available;
                tall=em;
                lines=hud.SplitLine(text,width,size);
                return lines;
            }
        }

        // Balance the printed widths so neither line shrinks if both can fit.
        (string first,string second) SplitLine(string text,float width,Letters size)
        {
            float total=Length(text,size);
            if (total<=width) return (text,null);
            var face=widths[(int)Type.Book];
            float middle=(total*48/Tall(size)-face[0])*.5f,left=0,nearest=float.PositiveInfinity;
            int best=-1;
            for (int i=0;i<text.Length;i++)
            {
                if (text[i]==' ' && Mathf.Abs(left-middle)<nearest)
                {
                    nearest=Mathf.Abs(left-middle);
                    best=i;
                }
                left+=face[Index(text[i])];
            }
            return best<0 ? (text,null) : (text.Substring(0,best),text.Substring(best+1));
        }
    }
}
