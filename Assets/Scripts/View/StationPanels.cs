using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void StationButton(Rect r,string label,Action action,int id,Color32 color,string help=null)
        {
            if (StationPending && (action==Action.CareTeam || WatchJob!=null && action is (Action.WatchPreset or Action.PostTeam)))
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

        const int StationTop=144, StationFoot=48;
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
            float available=h-top-(stationLeft?margin:36);
            float height=Mathf.Min(available,StationTop+ExtensionHeight+StationFoot+StationRows*(Outpost==null?64:46));
            stationPanel=new Rect(stationLeft?margin:w-margin-width,top,width,height);
        }

        const float ExtensionHeight=34;

        void Extensions(Rect row)
        {
            Text("Extend",row.x+5,row.center.y,15,white,Type.Heavy,max:54);
            float x=row.x+63;
            void Plan(Works type,string label,float width,string tip)
            {
                string error=StationPending ? WaitingForHost : Game.BuildError(type);
                StationButton(new Rect(x,row.y,width-2,row.height),label,error==null?Action.Extend:Action.Block,
                    (int)type,error==null?paper:quiet,error??tip);
                x+=width;
            }

            Plan(Works.Trench,"Trench",75,"Draw a trench from this base with an excavator");
            Plan(Works.MGNest,"MG nest",79,"Attach a gun pit by its rear entrance");
            Plan(Works.Bunker,"Bunker",78,"Attach a covered bunker by its rear entrance");
            if (Outpost==null)
            {
                Plan(Works.Sandbags,"Bags",72,"Drag sandbags around the perimeter. Keep supply roads clear.");
                return;
            }
            // A garrison detail is an explicit alternative to sending a machine.
            Group Available(Role role)
            {
                var g=Game.PostGroup(Outpost,role);
                return Game.CanSap(g) && g.Garrison==Outpost.Host.Id ? g : null;
            }
            var squad=Available(Role.Line) ?? Available(Role.Guard);
            bool ready=!StationPending && squad!=null;
            StationButton(new Rect(x,row.y,row.xMax-x,row.height),"By hand",ready?Action.SapPost:Action.Block,
                squad?.Id ?? -1,ready?ice:quiet,StationPending ? WaitingForHost : squad==null ?
                "Post a rifle or guard squad to dig from cover." : Join("Extend the trench with ",squad.Call,". Return to watch when finished."));
        }

        void StationPanel()
        {
            var r=stationPanel;
            PanelPlate(r,ink);
            float x=r.x+20, right=r.xMax-20;
            float nameWidth=Outpost==null?158:100;
            Text(Outpost==null?Upper(Station.Name):Station.Name,x,r.y+26,18,white,Type.Heavy,
                spacing:Outpost==null?1.6f:0,max:nameWidth);
            var close=new Rect(r.xMax-38,r.y+6,38,38);
            bool hot=Hitbox(close,Action.Back,"Close   Esc");
            Icon(15,close.center.x-8,close.center.y-8,16,hot?white:quiet);

            ReadNetwork(Station);
            var stop=FindStop(Station,null);
            var (state,dot)=StationStatus(stop);
            float labelEnd=right-28, statusWidth=labelEnd-x-nameWidth-20;
            Text(state,labelEnd,r.y+26,15,paper,Type.Book,Align.Right,max:statusWidth);
            Dot(new Vector2(labelEnd-Mathf.Min(statusWidth,Length(state,15))-11,r.y+26),8,dot);
            StationReport(stop,x,right,r.y);
            float top=StationTop+ExtensionHeight;
            Extensions(new Rect(x-9,r.y+StationTop-8,right-x+18,ExtensionHeight-2));
            Block(x,r.y+top-6,right-x,1,steel);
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
                if (ShowManualTruck) StationVehicle(row,Action.Buy,stop);
            }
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
                ControlFace(truck,hover);
                Text(supply.label,truck.center.x,supply.state==null?truck.center.y:truck.y+11,14,paused?quiet:paper,
                    Type.Heavy,Align.Center,max:truck.width-6);
                if (supply.state!=null) Text(supply.state,truck.center.x,truck.y+27,13,quiet,align:Align.Center,max:truck.width-6);
                foot.xMin=truck.xMax;
            }
            float half=foot.width*.5f;
            TextLink(new Rect(foot.x,foot.y,half,38),"Control",Action.MapLayer,(int)MapLayer.Control,paper);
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
            if (Station.Parent==null) return ("No link",amber);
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
            void Line(string label,string value,float offset)
            {
                Text(label,x,y+offset,13,quiet,Type.Heavy,spacing:1.1f);
                Text(value,right,y+offset,16,paper,Type.Book,Align.Right,
                    max:right-x-Length(label,13,Type.Heavy,1.1f)-16);
            }

            bool home=Station==Game.Sites[0];
            string stock=home && stop.Stock>=0 ? Number(stop.Stock) : StockText(stop);
            if (Outpost!=null)
            {
                bool cut=Game.RadioCut(Station);
                bool restored=!cut && waitingOnStock.ContainsKey(Station);
                string status=cut?"Cut":restored?"Restored · awaiting stock report":"Connected";
                string age=Station.ReportedAt<0?"":Phrase(" · {0}s ago",ReportAge(Station.ReportedAt));
                Line(Join("STORES",age),stock,48);
                Text("STOCK RADIO",x,y+67,13,quiet,Type.Heavy);
                Text(status,right,y+67,14,cut?accent:restored?focusGold:calm,Type.Heavy,Align.Right,max:right-x-102);
            }
            else
            {
                if (!home && stop.Stock>=0 && Game.Ticks-Station.ReportedAt>=Production.TicksPerSecond)
                    stock=Join(ReportLabel(Station.ReportedAt),"    ",stock);
                Line("STORES",stock,58);
            }
            var bar=new Rect(x,y+98,right-x,3);
            var inbound=Game.Inbound;
            if (home)
            {
                var (hold,clock)=DeliveryTiming;
                Line("NEXT LOAD",Join("+",OrderCost(Game.Own.NextSupplies,Game.Own.NextRecruits),
                    hold==null?Join("    ",clock):null),83);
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
                Line("DELIVERY",incoming,Outpost!=null?86:83);
                StockBar(bar,stop);
            }
            if (Outpost!=null)
            {
                int inside=Known(Station.Host).held, free=Game.PostVacancies(Game.Own,Station);
                int reserved=Station.Host.Capacity-free-inside;
                FortifyButton(new Rect(x,y+104,179,28),Station.Host);
                Text(Join(Phrase("{0} inside",inside),reserved>0?Phrase(" · {0} reserved",reserved):null,
                    Phrase(" · {0} free",free)),right,y+118,14,paper,align:Align.Right,max:right-x-188);
            }
            else if (Game.Own.Depot!=Station)
            {
                if (StationPending) Line("ACTIVE BASE",Game.DepotName,118);
                else StationButton(new Rect(x,y+103,right-x,30),
                    Game.HasRally?DeployHere+"  ·  Clears your rally point":DeployHere,Action.Muster,stop.Id,amber,
                    Join("New units currently deploy at ",Game.DepotName,". Queued orders stay at their original base."));
            }
            else if (home)
            {
                Line("CONVOY",Phrase("Every {0}s",inbound.Interval),118);
                bool ordered=queued.ContainsKey((Profile.Roster[(int)Role.Hauler],true));
                for (int i=0;i<DeliverySchedule.FleetLimit;i++)
                {
                    var center=new Vector2(right-150+i*17,y+118);
                    bool pending=ordered && i==inbound.Fleet;
                    Dot(center,11,i<inbound.Fleet?white:quiet,ring:i>=inbound.Fleet);
                    if (pending) Dot(center,5,amber);
                }
            }
            else Line("NEW UNITS",Join(Pair(Game.Own.QueueDepth(Station),Production.QueueLimit)," queued"),118);
        }

        void StationRow(Rect row,string name,Action action,int id,string help,int cost,int people,
            string status,string command,bool ready,Group team=null,MissingResource missing=MissingResource.None,
            Production refund=null)
        {
            // A newly reported team must not turn part of the order target into Find.
            if (Outpost!=null && action!=Action.HireRunner)
            {
                row.width-=52;
                if (team is { ReportedAt:>=0, LostAt:<0, Safe:false })
                    TextLink(new Rect(row.xMax,row.y,52,row.height),"Find",Action.LocateTeam,team.Id,paper,team.Call);
            }
            if (StationPending) { action=Action.Block; ready=false; command=null; help=WaitingForHost; }
            bool hot=Hitbox(row,action,help,id);
            if (hot)
            {
                Paint(row,Fade(paper,.10f));
                Block(row.x,row.y+4,2,row.height-8,amber);
            }
            float left=row.x+9, right=row.xMax-9;
            float offset=Outpost==null?18:9;
            float y=row.center.y-offset;
            Block(left,row.yMax-1,right-left,1,steel);
            float end=right;
            if (refund!=null)
            {
                cost=refund.Cost;
                people=refund.Staff;
                missing=MissingResource.None;
            }
            if (people>0)
            {
                string supplies=Phrase("{0} supplies",cost);
                string staff=PeopleCount(people);
                if (refund!=null) { supplies=Join("+",supplies); staff=Join("+",staff); }
                // Reserve the + sign and three digits even before a purchase.
                const float peopleWidth=70, supplyWidth=96, gap=8;
                float split=right-peopleWidth-gap;
                end=split-supplyWidth-gap;
                Text(supplies,split,y,15,missing==MissingResource.Supplies?accent:paper,align:Align.Right,max:supplyWidth);
                Text(staff,right,y,15,missing==MissingResource.Personnel?accent:paper,align:Align.Right,max:peopleWidth);
            }
            Text(name,left,y,16,hot?white:paper,Type.Heavy,max:end-left);
            y=row.center.y+offset;
            Text(status,left,y,15,ready?paper:amber,max:right-left-Length(command,15,Type.Heavy)-12);
            Text(command,right,y,15,!ready?quiet:hot?white:amber,Type.Heavy,Align.Right);
        }

        void StationVehicle(Rect row,Action action,SupplyPoint stop)
        {
            const Role role=Role.Hauler;
            bool fleet=action==Action.Fleet, automatic=action==Action.AddSupplyTruck;
            var unit=Profile.Roster[(int)role];
            string name=automatic?AddSupplyTruck:fleet?"Convoy truck":"Manual truck";
            queued.TryGetValue((unit,fleet),out var entry);
            if (automatic) entry=supplyOrders;
            var first=entry.first;
            var quote=RecruitQuote(unit,fleet:fleet,ordered:first!=null,supplyTo:automatic?Station:null);
            bool here=automatic || quote.source==Station;
            string error=here?quote.result.Error:"Queued here";
            string order=fleet ? Phrase("{0}s to upgrade · Uses no slots",Production.ConvoySeconds) :
                Phrase("{0}s to prepare · 1 unit slot",Skirmish.Duration(role));
            string help=error ?? (automatic?Join("Buy a truck at ",quote.source.Name,". It resupplies this FOB whenever supplies run low.") :
                    fleet?ConvoyHint():Join("Order at ",Station.Name,"  /  ",order));
            string queue=null;
            if (first!=null)
            {
                var (seconds,blocked)=Game.Own.DispatchEstimate(first);
                queue=first.Left>0 && blocked!=null ? Join(Phrase("{0} · ",entry.count),blocked) :
                    Join(Phrase("{0} queued · ",entry.count),first.Left<=0?BlockClock(first):Minutes(seconds));
                help=Join(first.Left<=0?BlockReason(first):help," / Right-click to refund ",RefundAmount(entry.last));
            }
            // A teammate can move muster while this base still has orders.
            if (!here || quote.complete || automatic && stop.Paused) action=first==null ? Action.Block : Action.RefundOnly;
            int id=action==Action.RefundOnly ? entry.last.Ticket : automatic?stop.Id:unit.OrderId;
            var refund=action==Action.RefundOnly || fleet ? entry.last : null;
            string command=refund!=null?"Right-click to cancel":quote.complete?"Max":error!=null?null:
                automatic?"Order":fleet?"Upgrade convoy":"Order truck";
            string status=!here && StationPending ? order : error??order;
            StationRow(row,name,action,id,help,
                quote.price,quote.staff,status,command,refund!=null || error==null,
                missing:here?quote.result.Missing:MissingResource.None,refund:refund);

            string purpose=automatic ? "Keeps this FOB supplied" : !fleet ? "You choose its orders" : quote.complete ? Phrase("Deliveries every {0}s",Game.Inbound.Interval) :
                Join(Phrase("Deliveries {0}s → ",Game.Inbound.Interval),Phrase("{0}s",Game.Inbound.UpgradedInterval));
            if (automatic && queue==null && stop.Assigned>0) queue=Phrase("{0} assigned",stop.Assigned);
            const float queueWidth=132;
            Text(purpose,row.x+9,row.center.y,14,quiet,max:row.width-28-queueWidth);
            Text(queue,row.xMax-9,row.center.y,14,amber,Type.Heavy,Align.Right,max:queueWidth);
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
            Paint(new Rect(x,y+41,r.width,81),slate);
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
