using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void StationButton(Rect r,string label,Action action,int id,Color32 color,string help=null)
        {
            if (StationPending && (action is Action.CareTeam or Action.SendWorkers or Action.CancelWork ||
                WatchJob!=null && action is (Action.WatchPreset or Action.PostTeam)))
            {
                if (action==Action.CareTeam) label=WaitingForHost;
                action=Action.Block;
                color=quiet;
                help=WaitingForHost;
            }
            bool over=Hitbox(r,action,help,id);
            ControlFace(r,over);
            Text(label,r.center.x,r.center.y,15,over?white:color,Type.Heavy,Align.Center,max:r.width-10);
        }

        void StationHeader(Rect r,string title,string state,Color32 tint)
        {
            Text(title,r.x+4,r.y+17,20,white,Type.Heavy,max:134);
            Text(state,r.xMax-77,r.y+17,14,tint,Type.Heavy,Align.Right,max:93);
            if (!PlanningWatch) StationButton(new Rect(r.xMax-70,r.y+1,70,31),"×   Esc",Action.Back,0,paper,"Back to orders   Esc");
        }

        // Only plans use the drawer. A completed station keeps the selected groups for orders.
        internal bool StationAvailable => Game.CanSupplyTo(Station) && Station.Side==Game.Viewer &&
            (Station.Type==Works.ForwardBase || Outpost?.Host?.Service==Station);
        internal ILanOrder StationRequest;
        internal bool StationPending => StationRequest?.State==LanOrderState.Pending;
        // LAN orders can arrive between drawing a button and handling its click.
        internal PostRoster DisplayedWatch { get; private set; }
        internal bool DisplayedMedic { get; private set; }
        internal const string WaitingForHost="Waiting for host";
        const string DeployHere="Deploy new units here";
        const string AddSupplyTruck="Add supply truck";
        Site dockedStation;
        bool stationLeft;
        Rect stationPanel;
        Rect BesideStation => stationLeft ? new Rect(stationPanel.xMax,0,w-stationPanel.xMax,h) :
            new Rect(0,0,stationPanel.x,h);

        const int StationFoot=44, ExtensionHeight=36, StationPitch=44;
        int StationTop => Outpost==null ? 90 : 128;
        // Keep a manual order refundable here after a teammate switches deployment.
        bool ShowManualTruck => Game.Own.Depot==Station || queued.ContainsKey((Profile.Roster[(int)Role.Hauler],false));
        int StationRows => Outpost!=null ? Skirmish.WatchRoles.Length+1 : ShowManualTruck ? 2 : 1;

        void MeasureStation()
        {
            if (Outpost==null) ReadProduction();
            const float width=390, margin=12;
            // Panning and zooming must not move a button under the pointer.
            if (dockedStation!=Station)
            {
                var position=Station.Position;
                Place(position.World(Game.Map.Natural(position)),out var at);
                float gap=Mathf.Clamp(Station.Plan.Radius*h/play.Rig.Span+16,54,180);
                stationLeft=at.x+gap>w-margin-width;
            }
            // Leave room for training on the left, pinned controls and the stats line on the right.
            float top=stationLeft ? Mathf.Max(HeaderBottom+12,ShowsTraining && play.Training.Active?TrainingBounds.yMax+6:0) : DrawerTop+44;
            // Keep the dock centred clear of the returning minimap. A new truck row grows down.
            int fixedHeight=StationTop+ExtensionHeight+StationFoot;
            if (Outpost==null) top=Mathf.Max(top,(h-fixedHeight-2*StationPitch)*.5f);
            float available=h-top-(stationLeft?margin:36);
            float height=Mathf.Min(available,fixedHeight+StationRows*StationPitch);
            stationPanel=new Rect(stationLeft?margin:w-margin-width,top,width,height);
        }

        void Extensions(Rect row)
        {
            var cell=new Rect(row.x,row.y,row.width/4,row.height);
            void Link(int icon,string label,Action action,int id,string help)
            {
                bool hot=Hitbox(cell,action,help,id);
                if (hot) Paint(cell,raised);
                var tint=action==Action.Block ? quiet : hot ? focusGold : paper;
                Icon(icon,cell.x+4,cell.center.y-10,20,tint);
                Text(label,cell.x+28,cell.center.y,15,tint,Type.Heavy,max:cell.width-30);
                cell.x+=cell.width;
            }
            void Plan(Works type,string label,string tip)
            {
                var plan=Blueprint.Of(type);
                string error=StationPending ? WaitingForHost : Game.BuildError(type);
                string price=plan.Cost==0 ? "Free" : Phrase(plan.Line ? "{0} supplies/m" : "{0} supplies",plan.Cost);
                Link(Glyph(type),label,error==null?Action.Extend:Action.Block,(int)type,Join(error??tip,"  ·  ",price));
            }
            Plan(Works.Trench,"Trench","Draw a trench from this base with an excavator");
            Plan(Works.MGNest,"MG nest","Attach a gun pit by its rear entrance");
            Plan(Works.Bunker,"Bunker","Attach a covered bunker by its rear entrance");
            if (Outpost==null)
            {
                Plan(Works.Sandbags,"Sandbags","Drag sandbags around the perimeter. Keep supply roads clear.");
                return;
            }
            // A garrison detail is an explicit alternative to sending a machine.
            Group Available(Role role)
            {
                var g=Game.PostGroup(Outpost,role);
                return Game.CanSap(g) && g.Garrison==Outpost.Host.Id ? g : null;
            }
            var squad=Available(Role.Engineer) ?? Available(Role.Line) ?? Available(Role.Guard);
            bool ready=!StationPending && squad!=null;
            Link(Insignia(Role.Line),"By hand",ready?Action.SapPost:Action.Block,
                squad?.Id ?? -1,StationPending ? WaitingForHost : squad==null ?
                "Post engineers, infantry or gunners to dig from cover." : Join("Extend the trench with ",squad.Call,". Return to watch when finished."));
        }

        void StationPanel()
        {
            var r=stationPanel;
            PanelPlate(r,glass);
            float x=r.x+20, right=r.xMax-20;
            float nameWidth=Outpost==null?140:100;
            Icon(Glyph(Station.Type),x,r.y+9,22,ice);
            Text(Station.Name,x+28,r.y+20,18,white,Type.Heavy,max:nameWidth);
            var close=new Rect(r.xMax-38,r.y,38,34);
            bool hot=Hitbox(close,Action.Back,"Close   Esc");
            Icon(15,close.center.x-8,close.center.y-8,16,hot?white:quiet);

            ReadNetwork(Station);
            var stop=FindStop(Station,null);
            var (state,dot)=StationStatus(stop);
            float labelEnd=right-28, statusWidth=labelEnd-x-nameWidth-48;
            Text(state,labelEnd,r.y+20,15,paper,Type.Book,Align.Right,max:statusWidth);
            Dot(new Vector2(labelEnd-Mathf.Min(statusWidth,Length(state,15))-11,r.y+20),8,dot);
            StationReport(stop,x,right,r.y);
            float top=StationTop+ExtensionHeight;
            Extensions(new Rect(x-9,r.y+StationTop,right-x+18,ExtensionHeight));
            Block(x,r.y+top-1,right-x,1,steel);
            float pitch=(r.height-top-StationFoot)/StationRows;
            var row=new Rect(x-9,r.y+top,right-x+18,pitch);
            if (Outpost!=null)
            {
                var runner=Profile.Runner;
                bool hired=Station.Courier!=null;
                var price=Game.RunnerQuote(Station);
                string capacity=Phrase("{0} supplies per trip · No unit slot",Skirmish.RunnerLoad);
                string title=hired?Join("Runner   ",Pair(Station.RunnerCarry,Skirmish.RunnerLoad)," carried · ",
                    Phrase("{0} delivered",Station.RunnerStores)):"Runner";
                StationRow(row,title,hired?Action.Block:Action.HireRunner,0,
                    hired || price.Success ? Join(capacity,Phrase(". Uses trenches to reach stocked bases within {0} m.",Skirmish.RunnerReach)) : price.Error,
                    runner.Cost,hired?0:runner.Personnel,hired?RunnerStatus(Station)??"Ready at the outpost":price.Error??capacity,
                    hired?"Hired":"Hire",hired || price.Success,hired?Game.OwnGroups[Station.Courier.Team.Id]:null,price.Missing);
                row.y+=pitch;
                foreach (var role in Skirmish.WatchRoles)
                {
                    StationTeam(row,role);
                    row.y+=pitch;
                }
            }
            else
            {
                StationVehicle(row,Station==Game.Sites[0]?Action.Fleet:Action.AddSupplyTruck,stop);
                row.y+=pitch;
                if (ShowManualTruck)
                {
                    StationVehicle(row,Action.Buy,stop);
                    row.y+=pitch;
                }
            }
            Debug.Assert(Mathf.Abs(row.y-(r.yMax-StationFoot))<.01f,"Station rows must end at the footer");
            var foot=new Rect(x-9,r.yMax-StationFoot+3,right-x+18,38);
            if (Station!=Game.Sites[0])
            {
                // Right-click dispatch reads the displayed hit directly, even if the host just replied.
                TextLink(new Rect(foot.x,foot.y,99,38),stop.Paused?"Resume road":"Pause road",
                    StationPending?Action.Block:Action.Route,stop.Id,StationPending?quiet:paper,
                    StationPending?WaitingForHost:PriorityHelp(stop));
                var supply=TruckAction(Station,null);
                bool paused=stop.Paused || StationPending;
                var truck=new Rect(foot.x+99,foot.y,116,38);
                bool hover=Hitbox(truck,paused?Action.Block:Action.SupplyPost,StationPending?WaitingForHost:supply.help,stop.Id);
                if (hover) Paint(truck,raised);
                Text(supply.label,truck.center.x,supply.state==null?truck.center.y:truck.y+11,15,paused?quiet:hover?white:focusGold,
                    Type.Heavy,Align.Center,max:truck.width-6);
                if (supply.state!=null) Text(supply.state,truck.center.x,truck.y+27,13,quiet,align:Align.Center,max:truck.width-6);
                foot.xMin=truck.xMax;
            }
            float half=foot.width*.5f;
            TextLink(new Rect(foot.x,foot.y,half,38),"Control",Action.MapLayer,(int)MapLayer.Control,paper,
                "Open the control map at this site");
            TextLink(new Rect(foot.xMax-half,foot.y,half,38),"Supply",Action.MapLayer,(int)MapLayer.Supply,paper,
                "Open the supply map at this site");
        }

        (string state,Color32 dot) StationStatus(SupplyPoint stop)
        {
            if (StationPending) return (WaitingForHost,amber);
            if (Station.Capture>0) return ("Contested",accent);
            if (stop.Paused) return ("Paused",amber);
            if (stop.Interrupted || stop.Service?.Blocked==true) return ("Blocked",accent);
            if (Station==Game.Sites[0]) return DeliveryTiming.hold is string hold ? (hold,accent) :
                (Game.Inbound.State==Freight.Unloading?"Unloading":"Scheduled",calm);
            if (Station.Parent==null && Station!=Game.Own.SupplyRoot) return ("No link",amber);
            // Opening the dock hides the field label. Keep its live staffing reason here.
            if (Outpost!=null && Game.CrewStatus(Station.Host) is string crew) return (crew,amber);
            if (stop.Stock<0) return ("Awaiting report",quiet);
            // An assigned truck covers the request even while it waits for dispatch.
            if (stop.Service!=null)
            {
                var report=Report(stop.Service.Truck);
                return (report.State,report.Waiting?amber:calm);
            }
            if (stop.Covered) return (stop.Inbound>0?"Supplies inbound":"Truck at pickup",calm);
            if (Station.Runners.fetching>0 && Station.Courier?.ErrandTo!=null) return ("Runner dispatched",calm);
            return stop.Missing==0 ? ("Stocked",calm) : ("Waiting",amber);
        }

        void FortifyButton(Rect rect,Structure b)
        {
            string error=Game.FortifyError(b);
            string label=Join(b.Damaged?"Repair and fortify":"Fortify",Phrase("  ·  {0} supplies",Structure.Price));
            StationButton(rect,label,error==null?Action.Fortify:Action.Block,b.Id,error==null?ice:quiet,
                error ?? BuildTime(Works.Fortify,0,b.Center));
        }

        readonly Dictionary<Site,int> waitingOnStock=new();
        void StationReport(SupplyPoint stop,float x,float right,float y)
        {
            bool home=Station==Game.Sites[0];
            string stock=home && stop.Stock>=0 ? Number(stop.Stock) : StockText(stop);
            if (!home && stop.Stock>=0 && Station.ReportedAt>=0 && (Outpost!=null || Game.Ticks-Station.ReportedAt>=Production.TicksPerSecond))
                stock=Join(stock,Phrase(" · {0}s ago",ReportAge(Station.ReportedAt)));
            Icon(11,x,y+39,18,ice);
            Text(stock,x+23,y+48,16,white,Type.Heavy,max:134);

            var inbound=Game.Inbound;
            // Keep the gauge between the stock report and the right-aligned caption.
            float gaugeEnd=right-94, gaugeWidth=gaugeEnd-(x+160);
            if (Outpost!=null)
            {
                bool cut=Game.RadioCut(Station);
                bool restored=!cut && waitingOnStock.ContainsKey(Station);
                string radio=cut?"Stock radio cut":restored?"Restored · Awaiting report":"Stock radio connected";
                var tint=cut?accent:restored?focusGold:calm;
                Icon(Glyph(Works.Relay),x+166,y+39,18,tint);
                Text(radio,right,y+48,14,tint,Type.Heavy,Align.Right,max:right-x-188);
                int inside=Known(Station.Host).held, free=Game.PostVacancies(Game.Own,Station);
                int reserved=Station.Host.Capacity-free-inside;
                FortifyButton(new Rect(x,y+97,179,28),Station.Host);
                Text(Join(Phrase("{0} inside",inside),reserved>0?Phrase(" · {0} reserved",reserved):null,
                    Phrase(" · {0} free",free)),right,y+111,14,paper,align:Align.Right,max:right-x-188);
            }
            else if (Game.Own.Depot!=Station)
            {
                if (StationPending) Text(Join("Active base · ",Game.DepotName),right,y+48,15,quiet,align:Align.Right,max:180);
                else TextLink(new Rect(x+160,y+34,right-x-160,30),Game.HasRally?"Deploy here · Clears rally":DeployHere,
                    Action.Muster,stop.Id,focusGold,Join("New units currently deploy at ",Game.DepotName,
                        ". Queued orders stay at their original base."));
            }
            else if (home)
            {
                Text(Phrase("Every {0}s",inbound.Interval),right,y+48,15,paper,align:Align.Right,max:88);
                int planned=Game.Own.PlannedFleet;
                float pitch=Mathf.Min(17,gaugeWidth/DeliverySchedule.FleetLimit);
                for (int i=0;i<DeliverySchedule.FleetLimit;i++)
                {
                    var center=new Vector2(gaugeEnd-(DeliverySchedule.FleetLimit-i-.5f)*pitch,y+48);
                    Dot(center,11,i<inbound.Fleet?white:quiet,ring:i>=inbound.Fleet);
                    if (i>=inbound.Fleet && i<planned) Dot(center,5,amber);
                }
            }
            else
            {
                int depth=Game.Own.QueueDepth(Station);
                float pitch=Mathf.Min(14,gaugeWidth/Production.QueueLimit);
                for (int i=0;i<Production.QueueLimit;i++)
                    Block(gaugeEnd-(Production.QueueLimit-i)*pitch,y+43,pitch-2,10,i<depth?focusGold:steel);
                Text(Join(Pair(depth,Production.QueueLimit)," queued"),right,y+48,15,paper,align:Align.Right,max:86);
            }

            Icon(Insignia(Role.Hauler),x,y+62,18,ice);
            var bar=new Rect(x,y+83,right-x,4);
            if (home)
            {
                var (hold,clock)=DeliveryTiming;
                Text(Join("Next load  +",OrderCost(Game.Own.NextSupplies,Game.Own.NextRecruits)),
                    x+23,y+71,15,paper,max:right-x-87);
                if (hold==null) Text(clock,right,y+71,15,paper,align:Align.Right,max:60);
                Paint(bar,steel);
                Block(x,bar.y,bar.width*inbound.CycleProgress,bar.height,paper);
            }
            else
            {
                string incoming=ServiceText(stop,includeRunner:false);
                if (stop.Road is { State:Freight.Unloading } road && stop.Inbound>0)
                    incoming=Join(Phrase("+{0} · unloading  ",stop.Inbound),Minutes(Mathf.CeilToInt(road.HandlingLeft)));
                else if (stop.Inbound>0 && (stop.Service!=null || stop.Road?.State==Freight.Loading))
                    incoming=Join(Phrase("+{0} · ",stop.Inbound),incoming);
                Text(incoming,x+23,y+71,15,paper,max:right-x-23);
                StockBar(bar,stop);
            }
        }

        void StationRow(Rect row,string name,Action action,int id,string help,int cost,int people,
            string status,string command,bool ready,Group team=null,MissingResource missing=MissingResource.None,
            Production refund=null,int icon=-1)
        {
            // A newly reported team must not turn part of the order target into Find.
            if (Outpost!=null && action!=Action.HireRunner)
            {
                row.width-=52;
                if (team is { ReportedAt:>=0, LostAt:<0, Safe:false })
                    TextLink(new Rect(row.xMax,row.y,52,row.height),"Find",Action.LocateTeam,team.Id,paper,team.Call);
            }
            if (StationPending)
            {
                action=Action.Block;
                ready=false;
                if (Outpost!=null) command=null;
                help=WaitingForHost;
            }
            bool hot=Hitbox(row,action,help,id);
            if (hot)
            {
                Paint(row,Fade(paper,.10f));
                Block(row.x,row.y+4,2,row.height-8,amber);
            }
            float left=row.x+9, right=row.xMax-9;
            Block(left,row.yMax-1,right-left,1,steel);
            if (icon>=0)
            {
                Icon(icon,left,row.center.y-13,26,!ready?quiet:hot?white:focusGold);
                left+=34;
            }
            float offset=Mathf.Min(9,row.height*.23f);
            float y=row.center.y-offset;
            float end=right;
            if (refund!=null)
            {
                cost=refund.Cost;
                people=refund.Staff;
                missing=MissingResource.None;
            }
            if (people>0)
            {
                void Amount(int glyph,int value,float edge,MissingResource resource)
                {
                    var tint=missing==resource?accent:refund!=null?calm:paper;
                    Icon(glyph,edge-16,y-8,16,tint);
                    Text(refund==null?Number(value):Phrase("+{0}",value),edge-20,y,15,tint,Type.Heavy,Align.Right);
                }
                Amount(11,cost,right-46,MissingResource.Supplies);
                Amount(12,people,right,MissingResource.Personnel);
                end=right-110;
            }
            Text(name,left,y,16,hot?white:paper,Type.Heavy,max:end-left);
            y=row.center.y+offset;
            float room=right-left;
            float commandWidth=Mathf.Min(Length(command,15,Type.Heavy),room*.47f);
            Text(status,left,y,15,ready?paper:amber,max:room-commandWidth-8);
            Text(command,right,y,15,icon>=0?focusGold:!ready?quiet:hot?white:amber,Type.Heavy,Align.Right,max:commandWidth);
        }

        void StationVehicle(Rect row,Action action,SupplyPoint stop)
        {
            const Role role=Role.Hauler;
            bool fleet=action==Action.Fleet, automatic=action==Action.AddSupplyTruck;
            var unit=Profile.Roster[(int)role];
            queued.TryGetValue((unit,fleet),out var entry);
            if (automatic) entry=supplyOrders;
            var first=entry.first;
            var quote=RecruitQuote(unit,fleet:fleet,ordered:first!=null,supplyTo:automatic?Station:null);
            bool here=automatic || quote.source==Station;
            string error=here?quote.result.Error:"Queued here";
            string order=fleet ? Phrase("{0}s · 0 slots",Production.ConvoySeconds) :
                Phrase(automatic?"Automatic · {0}s · 1 slot":"{0}s · 1 slot",Skirmish.Duration(role));
            string help=error ?? (automatic?Join("Buy at ",quote.source.Name,". Automatically resupplies this FOB.") :
                fleet ? (first==null ? ConvoyHint() : "Queue another convoy upgrade") :
                Join("Order at ",Station.Name,". You choose this truck’s deliveries."));
            string queue=null;
            if (first!=null)
            {
                var (seconds,blocked)=Game.Own.DispatchEstimate(first);
                queue=first.Left>0 && blocked!=null ? Join(Phrase("{0} · ",entry.count),blocked) :
                    Join(Phrase("{0} queued · ",entry.count),first.Left<=0?BlockClock(first):Minutes(seconds));
                help=Join(first.Left<=0?BlockReason(first):help,
                    entry.count>1?" / Right-click to refund last · ":" / Right-click to refund ",RefundAmount(entry.last));
            }
            // A teammate can move muster while this base still has orders.
            if (!here || quote.complete || automatic && stop.Paused) action=first==null ? Action.Block : Action.RefundOnly;
            int id=action==Action.RefundOnly ? entry.last.Ticket : automatic?stop.Id:unit.OrderId;
            var refund=action==Action.RefundOnly ? entry.last : null;
            bool buy=refund==null && error==null && !StationPending;
            string name=fleet ? (quote.complete?"Convoy":"Upgrade convoy") :
                automatic ? (buy?AddSupplyTruck:"Supply truck") : buy?"Order manual truck":"Manual truck";
            string status=error??order;
            if (fleet && first!=null)
                name=Join(name," · ",Pair(Game.Own.PlannedFleet,DeliverySchedule.FleetLimit)," planned");
            else if (fleet && !quote.complete)
                queue=Join(Phrase("{0}s → ",Game.Inbound.Interval),Phrase("{0}s",Game.Inbound.UpgradedInterval));
            if (refund!=null && !StationPending) status="Right-click to refund";
            if (automatic && queue==null && stop.Assigned>0) queue=Phrase("{0} assigned",stop.Assigned);
            StationRow(row,name,action,id,help,quote.price,quote.staff,status,queue,refund!=null || error==null,
                missing:here?quote.result.Missing:MissingResource.None,refund:refund,icon:fleet?11:Insignia(role));
        }

        void StationTeam(Rect row,Role role)
        {
            var unit=Profile.Roster[(int)role];
            bool requested=Game.PostRequested(Station,role);
            if (requested!=DisplayedWatch.Has(role)) DisplayedWatch=DisplayedWatch.With(role,requested);
            var team=Game.PostGroup(Station,role);
            string state=Game.PostStatus(Station,role);
            OrderCheck dispatch=default;
            Production refund=null;
            string command;
            string help;
            if (requested)
            {
                // A manual posting can cover a request without owning its refund.
                foreach (var job in Game.Own.Queue)
                    if (job.Outpost==Station && job.Role==role && job.Request is { Cancelled:false }) { refund=job; break; }
                command=refund!=null?"Stop & refund":team==null?"Cancel request":"Stop replacements";
                help=refund!=null ? Join("End replacements and refund ",RefundAmount(refund)) :
                    team==null?"Cancel the request. No supplies or people will be refunded.":
                    "Stop replacements. Only teams sent automatically can be recalled.";
            }
            else if (state!=null)
            {
                command="Keep staffed";
                help="Request replacements when needed. Each costs the listed price and 1 unit slot.";
            }
            else
            {
                dispatch=Game.CheckRecruit(Game.Own,role,false,Station,out var order);
                state=dispatch.Error ?? Join("From ",order.source.Name,Phrase(" · {0}s",Skirmish.Duration(role)));
                command=dispatch.Success?"Request":"Request & wait";
                help=Join(dispatch.Success?Join("Request from ",order.source.Name):"Request now, pay when queued",
                    " · 1 unit slot per team. Replacements cost full price.");
            }
            int eta=Game.PostEta(Station,role);
            if (eta>0) state=Join(state,"  ",Minutes(eta));
            StationRow(row,Game.Own.UnitName(unit),Action.PostTeam,(int)role,help,unit.Cost,
                unit.Personnel,state,command,true,team,dispatch.Missing,refund);
        }

        void WorkOrders(Rect r,Assignment job)
        {
            DrawerHeading(new Rect(r.x,r.y,r.width,46),job.Label);
            float x=r.x,y=r.y+49;
            Paint(new Rect(x,y,r.width,78),glassInset);
            Text(StationPending ? WaitingForHost : WorkLabel(job),x+10,y+18,16,job.Stalled?alertText:ice,Type.Heavy,max:r.width-20);
            Block(x+10,y+34,r.width-20,4,steel);
            Block(x+10,y+34,(r.width-20)*job.Progress,4,calm);
            Text(Join("Committed   ",OrderCost(job.Paid,job.Staff)),x+10,y+57,15,paper,max:r.width-20);

            var crew=Game.AssignedExcavator(job) ?? (job.Sappers==null ? null : Game.OwnGroups[job.Sappers.Id]);
            StationButton(new Rect(x,y+87,108,36),Join("Site   ",GridName(job.Focus)),Action.WorkSite,job.Ticket,ice,"Center on the work");
            bool known=crew is { ReportedAt:>=0,LostAt:<0,Safe:false };
            StationButton(new Rect(x+112,y+87,r.width-112,36),known?Join("Find ",crew.Call):"No crew report",
                known?Action.LocateTeam:Action.Block,crew?.Id ?? 0,known?ice:quiet,"Last reported crew position");
            bool send=job.Sappers==null ? play.CanHelp : play.Selection.Exists(g=>g.Role==Role.Mole && Game.CanOrder(g));
            StationButton(new Rect(x,y+128,r.width,36),send?"Send selection to work":
                job.Sappers!=null?"Select an excavator":"Select infantry or an excavator",
                send?Action.SendWorkers:Action.Block,job.Ticket,send?ice:quiet,"Infantry speed up an active excavator");
            var jobs=Game.WorksInProgress;
            if (jobs.Count>1)
            {
                var next=jobs[(jobs.IndexOf(job)+1)%jobs.Count];
                StationButton(new Rect(x,y+169,r.width,34),Join("Next   ",next.Label,"   ",GridName(next.Focus)),
                    next.Type==Works.Outpost?Action.PlanWatch:Action.WorkSite,next.Ticket,paper);
            }
            float bottom=Mathf.Min(r.yMax,y+300);
            Text(job.Hardening?"The nest and its crew stay in place.":job.Access!=null?"Includes unfinished access work.":
                job.Line?"Completed sections stay in place.":"Only unfinished work is refunded.",
                x+4,bottom-53,14,quiet,max:r.width-8);
            StationButton(new Rect(x,bottom-37,r.width,37),Join("Cancel   /   Recover ",OrderCost(job.CancellationRefund,job.Staff)),
                Action.CancelWork,job.Ticket,alertText);
        }

        void PostOrders(Rect r)
        {
            var watch=WatchJob?.Watch ?? play.Watch;
            DisplayedWatch=watch;
            int free=PostRoster.Capacity-watch.Seats;
            string seats=free==1 ? "1 seat free" : Phrase("{0} seats free",free);
            StationHeader(r,PlanningWatch?"Outpost":"Outpost build",seats,free==0?amber:ice);
            float begin=PlanningWatch?145:80;
            if (PlanningWatch)
            {
                var plan=play.Plan;
                string action=watch.Slots==0?"Click ground to build · Unstaffed":"Click ground to build · Teams requested";
                Text(action,r.x+4,r.y+85,17,white,Type.Heavy,max:r.width-8);
                Text(Join("Build · ",OrderCost(plan.Cost,plan.Staff)),r.x+4,r.y+106,15,focusGold,max:r.width-8);
                bool covered=InStockRange(play.BuildPoint);
                string link=play.OverHud?"Hover over ground to check stock radio":covered?
                    "Stock reports within range":"Outside fixed radio range · Plan for a runner";
                Text(link,r.x+4,r.y+127,15,covered || play.OverHud?quiet:focusGold,max:r.width-8);
            }
            StationButton(new Rect(r.x,r.y+40,104,31),"Clear teams",Action.WatchPreset,0,paper);
            if (PlanningWatch)
                StationButton(new Rect(r.x+108,r.y+40,r.width-108,31),"Find open ground",Action.FindGround,0,ice);
            else
            {
                Text(StationPending?WaitingForHost:WorkLabel(WatchJob),r.xMax-4,r.y+54,14,ice,Type.Heavy,Align.Right,max:r.width-116);
                Block(r.x+110,r.y+68,(r.width-110)*WatchJob.Progress,3,calm);
            }

            var roles=Skirmish.WatchRoles;
            float pitch=Mathf.Min(60,(r.height-begin-54)/roles.Length);
            for (int i=0;i<roles.Length;i++)
            {
                var role=roles[i];
                var unit=Profile.Roster[(int)role];
                var row=new Rect(r.x,r.y+begin+i*pitch,r.width,pitch);
                bool requested=watch.Has(role);
                string name=Game.Own.UnitName(unit);
                string cost=OrderCost(unit.Cost,unit.Personnel);
                string error=requested ? null : Game.WatchError(watch.With(role,true));
                string help=error ?? (requested?"Remove this team from the plan":
                    Join(cost," and 1 unit slot when queued. Replacements cost full price."));
                float y=row.center.y, height=Mathf.Min(32,row.height-4);
                var button=new Rect(row.xMax-84,y-height/2,84,height);
                float offset=Mathf.Min(9,row.height*.23f);
                float left=row.x+8, right=button.x-8;
                if (requested) Block(row.x,row.y+2,3,row.height-5,calm);
                Text(name,left,y-offset,15,error!=null?quiet:paper,Type.Heavy,max:right-left);
                string need=Phrase("{0} seats",unit.Members);
                Text(cost,left,y+offset,14,requested?calm:paper,max:right-left-Length(need,14)-8);
                Text(need,right,y+offset,14,error!=null?amber:quiet,align:Align.Right);
                if (hover.action==Action.Block && row.Contains(mouse)) hint=help;
                StationButton(button,requested?"Remove":error!=null?"No room":"Add",
                    Action.PostTeam,(int)role,error!=null?quiet:requested?calm:ice,help);
                Block(row.x,row.yMax-1,row.width,1,steel);
            }
            float end=r.y+begin+roles.Length*pitch;
            string bill=watch.Slots==0 ? "Optional staffing · 1 unit slot per team" :
                Join("Teams · ",OrderCost(watch.Cost,watch.Personnel),
                    watch.Slots==1?" · 1 slot":Phrase(" · {0} slots",watch.Slots));
            Text(bill,r.x+4,end+15,15,paper,Type.Heavy,max:r.width-8);
            Text(watch.Slots==0?"Add teams now or after construction.":"Pay when queued. Replacements cost full price.",
                r.x+4,end+35,14,quiet,max:r.width-8);
        }

        string RunnerStatus(Site post)
        {
            var trip=post.Runners;
            if (trip.problem!=null) return trip.problem;
            bool trench=post.Courier?.FollowingTrench==true;
            if (trip.carry>0) return Phrase(trench?"Runner in trench · {0} supplies":"Runner bringing {0} supplies",trip.carry);
            if (trip.fetching>0) return Join(trench?"Trench to ":post.Courier?.ErrandTo==null?"Report to ":"Runner going to ",trip.source.Name);
            if (trip.returning>0) return trench?"Returning in trench":"Runner returning";
            return null;
        }

        internal int CarePage;
        readonly List<(Group group,int hurt,float distance)> wounded=new();

        // Sort only reported groups. A distant injury is a navigation aid,
        // not evidence that someone has already reached treatment.
        void MedbayOrders(Rect r)
        {
            var ward=Game.Medbay(Clinic);
            DisplayedMedic=ward.Requested;
            int reach=Game.Own.CareReach(Clinic);
            float x=r.x,y=r.y;
            StationHeader(r,Clinic.Name,Phrase("{0} m radius",reach),ice);
            Paint(new Rect(x,y+41,r.width,81),glassInset);
            Text(Clinic.Capture>0?"Care paused":ward.Treating==0?"Ready for patients":Phrase("{0} in care",ward.Treating),
                x+10,y+60,17,Clinic.Capture>0?accent:calm,Type.Heavy,max:172);
            Text(Phrase("{0} recovered",ward.Recovered),r.xMax-10,y+60,14,paper,Type.Heavy,Align.Right,max:111);
            Text(ward.Patient??(Clinic.Capture>0?"Treatment resumes when the site is safe.":"Wounded inside the ring heal out of fire."),
                x+10,y+87,15,paper,max:ward.Patient==null?r.width-20:r.width-110);
            if (ward.Patient!=null)
                Text(Percent(ward.Progress),r.xMax-10,y+87,14,ice,align:Align.Right);
            Block(x+10,y+106,r.width-20,5,steel);
            Block(x+10,y+106,(r.width-20)*Mathf.Clamp01(ward.Progress),5,calm);

            var medic=Profile.Roster[(int)Role.Medic];
            var quote=RecruitQuote(medic);
            Portrait(Bust(Role.Medic),x,y+131,48);
            Text(Game.Own.UnitName(medic),x+54,y+144,17,white,Type.Heavy,max:r.width-170);
            var order=ward.Order;
            string status,command,help;
            if (order!=null)
            {
                var (seconds,blocked)=Game.Own.DispatchEstimate(order);
                status=order.Left<=0 ? BlockClock(order) : blocked ??
                    Join(order.Waiting?"Queued at ":"Training at ",order.Source.Name," · ",Minutes(seconds));
                command="Cancel and refund";
                help=Join("End replacements and refund ",RefundAmount(order));
                Block(x+54,y+176,(r.width-60)*order.Progress,3,calm);
            }
            else if (ward.Requested)
            {
                status=ward.Status;
                command=ward.Team==null?"Cancel request":"Release team";
                help=ward.Team==null?"Cancel the unpaid request":"Stop replacements and release this squad";
                if (ward.Team is { ReportedAt:>=0, LostAt:<0, Safe:false } team)
                    StationButton(new Rect(r.xMax-110,y+127,110,29),team.Call,Action.LocateTeam,team.Id,ice,"Locate team");
            }
            else
            {
                status=Clinic.Capture>0?"Care paused":quote.result.Error ??
                    Join("From ",quote.source.Name,Phrase(" · {0}s",Skirmish.Duration(Role.Medic)));
                command=Game.Own.FreeTowns?"Request rescue crew":"Request medic team";
                help="Request now, pay when queued. The team travels here from the FOB.";
            }
            Text(status,x+54,y+165,14,order?.Left<=0?accent:ward.Requested?ice:quiet,max:r.width-58);
            StationButton(new Rect(x,y+185,r.width,37),command,Action.CareTeam,0,ward.Requested?amber:calm,help);
            string price=order!=null ? Join("Refund · ",RefundAmount(order)) :
                Join(ward.Team==null?null:"Replacement · ",OrderCost(quote.price,quote.staff)," · 1 slot");
            Text(price,x+4,y+239,14,!ward.Requested && quote.result.Shortage?accent:paper,Type.Heavy,max:r.width-8);
            Text("Move wounded here. Medics carry those who can't walk.",x+4,y+260,14,quiet,max:r.width-8);
            if (Clinic.Host!=null)
                FortifyButton(new Rect(x,y+266,r.width,26),Clinic.Host);
            else Text("Direct orders stop automatic replacements.",x+4,y+279,14,quiet,max:r.width-8);
            wounded.Clear();
            foreach (var g in Units)
            {
                if (!Current(g) || !g.HasReports || !g.Stats.Human) continue;
                int hurt=0;
                float distance=float.PositiveInfinity;
                foreach (ref readonly var p in g.Reports)
                {
                    if (p.Condition is not (Condition.Injured or Condition.Unable)) continue;
                    float away=Vector2.Distance(p.Position,Clinic.Position);
                    if (away<reach) continue;
                    ++hurt;
                    distance=Mathf.Min(distance,away);
                }
                if (hurt>0) wounded.Add((g,hurt,distance));
            }
            wounded.Sort((a,b)=>a.distance.CompareTo(b.distance));
            Text("Outside care range",x+4,y+308,17,paper,Type.Heavy);
            int rows=Mathf.Max(1,Mathf.FloorToInt((r.height-324)/36));
            int pages=Mathf.Max(1,(wounded.Count+rows-1)/rows);
            CarePage=Mathf.Clamp(CarePage,0,pages-1);
            if (pages>1)
            {
                Code(Pair(CarePage+1,pages),r.xMax-57,y+308,quiet,14,Align.Center);
                if (CarePage>0) StationButton(new Rect(r.xMax-112,y+293,32,30),"<",Action.CarePage,CarePage-1,ice);
                if (CarePage+1<pages) StationButton(new Rect(r.xMax-32,y+293,32,30),">",Action.CarePage,CarePage+1,ice);
            }
            else Text(wounded.Count==1?"1 group":Phrase("{0} groups",wounded.Count),r.xMax-6,y+308,14,quiet,align:Align.Right);
            for (int i=0;i<rows && CarePage*rows+i<wounded.Count;i++)
            {
                var (group,hurt,distance)=wounded[CarePage*rows+i];
                var row=new Rect(x,y+324+i*36,r.width,35);
                if (Hitbox(row,Action.LocateTeam,"Locate group",group.Id)) Paint(row,raised);
                Text(group.Call,x+5,row.center.y,15,paper,Type.Heavy,max:105);
                Text(Phrase("{0} hurt",hurt),x+117,row.center.y,14,amber);
                Text(Phrase("{0} m",Mathf.CeilToInt(distance)),r.xMax-88,row.center.y,14,quiet,align:Align.Right);
                if (Game.CanOrder(group))
                    StationButton(new Rect(r.xMax-80,row.y+2,80,31),"Send here",Action.SendToCare,group.Id,ice,
                        "Move the whole group to this medbay. Incapacitated people still need a carrier.");
                Block(x,row.yMax,r.width,1,steel);
            }
        }
    }
}
