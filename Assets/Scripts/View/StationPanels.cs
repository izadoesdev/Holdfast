using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void StationButton(Rect r,string label,Action action,int id,Color32 color,string help=null,string key=null)
        {
            if (StationPending && (action is Action.CareTeam or Action.SendWorkers or Action.CancelWork ||
                WatchJob!=null && action is (Action.WatchPreset or Action.PostTeam)))
            {
                if (action==Action.CareTeam) label=WaitingForHost;
                action=Action.Block;
                color=muted;
                help=WaitingForHost;
                key=null;
            }
            bool over=Hitbox(r,action,help,id);
            ControlFace(r,over);
            KeyCaption(Grow(r,-5),label,key,Letters.Body,over?white:color);
        }

        void StationHeader(Rect r,string title,string state,Color32 tint)
        {
            Text(title,r.x+4,r.y+17,Letters.Head,white,Type.Heavy,max:134);
            Text(state,r.xMax-77,r.y+17,Letters.Body,tint,Type.Heavy,Align.Right,max:93);
            if (!PlanningWatch) ToolIcon(new Rect(r.xMax-38,r.y+1,38,31),"close",Action.Back,"Close");
        }

        // Only plans use the drawer. A completed station keeps the selected groups for orders.
        internal bool StationAvailable => Game.CanSupplyTo(Station) && Station.Side==Game.Viewer &&
            (Station.Plan.Base || SupplyDepot || Outpost?.Host?.Service==Station);
        internal OrderBatch StationRequest;
        internal bool StationPending => StationRequest?.Pending==true;
        // LAN orders can arrive between drawing a button and handling its click.
        internal PostRoster DisplayedWatch { get; private set; }
        internal bool DisplayedMedic { get; private set; }
        internal const string WaitingForHost="Waiting for host";
        const string DeployHere="Start new units here";
        const string AddSupplyTruck="Add supply truck";
        Site dockedStation;
        bool stationLeft;
        internal Rect stationPanel;
        Rect BesideStation => stationLeft ? new Rect(stationPanel.xMax,0,w-stationPanel.xMax,h) :
            new Rect(0,0,stationPanel.x,h);

        const int StationFoot=44, ExtensionHeight=72, StationPitch=54, WatchColumns=4;
        static int WatchRows=>(Skirmish.WatchRoles.Length+WatchColumns-1)/WatchColumns;
        int StationTop => Outpost==null ? 90 : 128;
        // Keep a manual order refundable here after a teammate switches deployment.
        bool ShowManualTruck => Game.Own.Depot==Station || queued.ContainsKey((Profile.Roster[(int)Role.Hauler],false,false));

        void MeasureStation()
        {
            if (Station.Plan.Base) ReadProduction();
            const float width=510, margin=18;
            // Panning and zooming must not move a button under the pointer.
            if (dockedStation!=Station)
            {
                float gap=Mathf.Clamp(Station.Plan.Radius*h/play.Rig.Span+16,54,180);
                stationLeft=SiteScreen(Station.Position).x+gap>w-margin-width;
            }
            float height=SupplyDepot ? StationTop+StationFoot : StationTop+ExtensionHeight+StationFoot+
                (Outpost!=null ? StationPitch+WatchRows*86 : ShowManualTruck?StationPitch*2:StationPitch);
            float leftMin=Mathf.Max(HeaderBottom+Gap,TrainingVisible?TrainingBounds.yMax+Gap:0);
            float top=Mathf.Max((h-height)*.5f,leftMin);
            height=Mathf.Min(height,h-top-Edge);
            stationPanel=new Rect(stationLeft?margin:InsetFrame.x-Gap-width,top,width,height);
            Debug.Assert(!stationPanel.Overlaps(InsetFrame));
        }

        void Extensions(Rect row)
        {
            var cell=new Rect(row.x,row.y,row.width/4,row.height);
            void Link(string sign,string label,Action action,int id,string help,string price)
            {
                bool hot=Hitbox(cell,action,help,id);
                if (hot) Paint(cell,raised);
                var tint=action==Action.Block ? muted : hot ? white : friendlyMark;
                Sign(sign,cell.center+Vector2.down*21,Signs.Middle,tint);
                Text(label,cell.center.x,cell.center.y+4,Letters.Body,tint,Type.Heavy,Align.Center,max:cell.width-8);
                Text(price,cell.center.x,cell.center.y+21,Letters.Body,muted,Type.Book,Align.Center);
                cell.x+=cell.width;
            }
            void Plan(Works type,string label,string tip)
            {
                var plan=Blueprint.Of(type);
                string error=StationPending ? WaitingForHost : Game.BuildError(type);
                string price=plan.Cost==0 ? "Free" : Phrase(plan.Line ? "{0} supplies/m" : "{0} supplies",plan.Cost);
                Link(plan.Icon,label,error==null?Action.Extend:Action.Block,(int)type,Join(error??tip,"  ·  ",price),
                    plan.Cost==0?"Free":plan.Line?Phrase("{0}/m",plan.Cost):Number(plan.Cost));
            }
            Plan(Works.Trench,"Trench","Drag a trench from this base. Your digger digs it");
            Plan(Works.MGNest,"MG nest","Build a machine gun nest joined to it");
            Plan(Works.Bunker,"Bunker","Build a bunker joined to it");
            if (Outpost==null)
            {
                Plan(Works.Sandbags,"Sandbags","Drag sandbags around the base. Leave the road free.");
                return;
            }
            // A garrison detail is an explicit alternative to sending a machine.
            Group Available(Role role)
            {
                var g=Game.PostGroup(Outpost,role);
                return Game.BuildsByHand(Works.Trench,g) && g.Garrison==Outpost.Host.Id ? g : null;
            }
            var squad=Available(Role.Engineer) ?? Available(Role.Line) ?? Available(Role.Guard);
            bool ready=!StationPending && squad!=null;
            Link("hammer","By hand",ready?Action.SapPost:Action.Block,
                squad?.Id ?? -1,StationPending ? WaitingForHost : squad==null ?
                "Put engineers, infantry or gunners in here first. They dig from inside." : Join("Dig on with ",squad.Call,". They come back when it is done."),"Free");
        }

        void StationPanel()
        {
            var r=stationPanel;
            PanelPlate(r,smoke);
            float x=r.x+20, right=r.xMax-20;
            float nameWidth=186;
            Sign(Station.Plan.Icon,new Vector2(x+11,r.y+20),Signs.Middle,friendlyMark);
            Text(Upper(Station.Name),x+34,r.y+20,Letters.Body,white,Type.Heavy,spacing:.8f,max:nameWidth);
            var close=new Rect(r.xMax-38,r.y,38,34);
            ToolIcon(close,"close",Action.Back,"Close");

            ReadNetwork(Station);
            var stop=FindStop(Station,null);
            var (state,dot)=StationStatus(stop);
            float labelEnd=right-28, statusWidth=labelEnd-x-nameWidth-48;
            Text(state,labelEnd,r.y+20,Letters.Body,paper,Type.Book,Align.Right,max:statusWidth);
            Dot(new Vector2(labelEnd-Mathf.Min(statusWidth,Length(state,Letters.Body))-11,r.y+20),8,dot);
            StationReport(stop,x,right,r.y);
            if (!SupplyDepot) StationOrders(r,x,right,stop);
            var foot=new Rect(x-9,r.yMax-StationFoot+3,right-x+18,38);
            StationFooter(foot,stop);
        }

        void StationOrders(Rect r,float x,float right,SupplyPoint stop)
        {
            float top=r.y+StationTop;
            float bottom=r.yMax-StationFoot-ExtensionHeight;
            Extensions(new Rect(x-9,bottom,right-x+18,ExtensionHeight));
            Block(x,bottom-1,right-x,1,steel);
            float pitch=Outpost!=null ? StationPitch : (bottom-top)/(ShowManualTruck?2:1);
            var row=new Rect(x-9,top,right-x+18,pitch);
            if (Outpost!=null)
            {
                var runner=Profile.Runner;
                bool hired=Station.Courier!=null;
                var price=Game.RunnerQuote(Station);
                string capacity=Phrase("{0} ammo per trip",Skirmish.RunnerLoad);
                string title=hired?Join("Runner   ",Pair(Station.RunnerCarry,Skirmish.RunnerLoad)," ammo · ",
                    Phrase("{0} delivered",Station.RunnerStores)):"Runner";
                StationRow(row,title,hired?Action.Block:Action.HireRunner,0,
                    hired || price.Success ? Join(capacity,Phrase(". Fetches it from bases within {0} m and uses the trenches.",Skirmish.RunnerReach)) : price.Error,
                    runner.Cost,hired?0:runner.Personnel,hired?RunnerStatus(Station)??"Waiting at the outpost":price.Error??capacity,
                    hired?"Hired":"Hire",hired || price.Success,hired?Game.OwnGroups[Station.Courier.Team.Id]:null,price.Missing);
                row.y+=pitch;
                float across=row.width/WatchColumns, down=(bottom-row.y)/WatchRows;
                for (int i=0;i<Skirmish.WatchRoles.Length;i++)
                {
                    var cell=new Rect(row.x+i%WatchColumns*across,row.y+i/WatchColumns*down,across,down);
                    StationTeam(cell,Skirmish.WatchRoles[i]);
                }
                row.y+=WatchRows*down;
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
            Debug.Assert(Mathf.Abs(row.y-bottom)<.01f,"Station orders must stay above the extensions");
        }

        void StationFooter(Rect foot,SupplyPoint stop)
        {
            if (Station!=Game.Sites[0])
            {
                // Right-click dispatch reads the displayed hit directly, even if the host just replied.
                TextLink(new Rect(foot.x,foot.y,99,38),stop.Paused?"Resume road":"Pause road",
                    StationPending?Action.Block:Action.Route,stop.Id,StationPending?muted:paper,
                    StationPending?WaitingForHost:PriorityHelp(stop));
                var supply=TruckAction(Station,null);
                bool paused=stop.Paused || StationPending;
                var truck=new Rect(foot.x+99,foot.y,116,38);
                bool hover=Hitbox(truck,paused?Action.Block:Action.SupplyPost,StationPending?WaitingForHost:supply.help,stop.Id);
                if (hover) Paint(truck,raised);
                Text(supply.label,truck.center.x,supply.state==null?truck.center.y:truck.y+11,Letters.Body,paused?muted:hover?white:paper,
                    Type.Heavy,Align.Center,max:truck.width-6);
                if (supply.state!=null) Text(supply.state,truck.center.x,truck.y+27,Letters.Body,muted,align:Align.Center,max:truck.width-6);
                foot.xMin=truck.xMax;
            }
            if (Game.CanTakeDown(Game.Own,null,Station))
            {
                TextLink(new Rect(foot.xMax-100,foot.y,100,38),"Take down",StationPending?Action.Block:Action.TakeDown,
                    stop.Id,white,StationPending?WaitingForHost:Outpost!=null ?
                    "Release the garrison and stop deliveries. The trench stays. No refund." :
                    "Remove the depot and its stock. Stop deliveries. No refund.");
                foot.xMax-=100;
            }
            float half=foot.width*.5f;
            TextLink(new Rect(foot.x,foot.y,half,38),"Control",Action.MapLayer,(int)MapLayer.Control,paper,
                "Show this place on the map of who holds what");
            TextLink(new Rect(foot.xMax-half,foot.y,half,38),"Supply",Action.MapLayer,(int)MapLayer.Supply,paper,
                "Show this place on the supply map");
        }

        (string state,Color32 dot) StationStatus(SupplyPoint stop)
        {
            if (StationPending) return (WaitingForHost,white);
            if (Station.Capture>0) return ("Contested",white);
            if (stop.Paused) return ("Paused",white);
            if (stop.Service?.Blocked==true) return ("Blocked",white);
            if (Station==Game.Sites[0]) return DeliveryTiming.hold is string hold ? (hold,white) :
                (Game.Inbound.State==Freight.Unloading?"Unloading":"Scheduled",friendlyMark);
            if (Station.Parent==null && Station!=Game.Own.SupplyRoot) return ("No link",white);
            // Opening the dock hides the field label. Keep its live staffing reason here.
            if (Outpost!=null && Game.CrewStatus(Station.Host) is string crew) return (crew,white);
            if (stop.Stock<0) return ("No report yet",muted);
            // An assigned truck covers the request even while it waits for dispatch.
            if (stop.Service!=null)
            {
                var report=Report(stop.Service.Truck);
                return (report.State,report.Waiting?white:friendlyMark);
            }
            if (stop.Covered) return (stop.Inbound>0?"Ammo inbound":"Truck at pickup",friendlyMark);
            if (Station.Runners.fetching>0 && Station.Courier?.ErrandTo!=null) return ("Runner dispatched",friendlyMark);
            return stop.Missing==0 ? ("Stocked",friendlyMark) : Outpost!=null && Station.Courier==null ? ("No ammo on the way",white) : ("Waiting",white);
        }

        void FortifyButton(Rect rect,Structure b)
        {
            string error=Game.RefitError(b,Works.Fortify);
            string label=Join(b.Damaged?"Repair and fortify":"Fortify",Phrase("  ·  {0} supplies",Structure.Price));
            StationButton(rect,label,error==null?Action.Fortify:Action.Block,b.Id,error==null?paper:muted,
                error ?? Join(BuildTime(Works.Fortify,b)," on site"));
        }

        readonly Dictionary<Site,int> waitingOnStock=new();
        void StationReport(SupplyPoint stop,float x,float right,float y)
        {
            bool home=Station==Game.Sites[0];
            string stock=StockText(stop);
            if (!home && stop.Stock>=0 && Station.ReportedAt>=0 && (Outpost!=null || Game.Ticks-Station.ReportedAt>=Production.TicksPerSecond))
                stock=Join(stock," · ",TimeLabel.Seconds(ReportAge(Station.ReportedAt))," ago");
            AmmoLabel(stock,x,y+48,158,white);

            var inbound=Game.Inbound;
            // Keep the gauge between the stock report and the right-aligned caption.
            float gaugeEnd=right-94, gaugeWidth=gaugeEnd-(x+160);
            if (Outpost!=null)
            {
                bool cut=Game.RadioCut(Station);
                bool restored=!cut && waitingOnStock.ContainsKey(Station);
                string radio=cut?"Radio is jammed":restored?"Radio is back · No report yet":"Radio works";
                var tint=cut || restored?white:friendlyMark;
                if (cut || restored) Sign("radio",new Vector2(x+175,y+48),Signs.Small,tint);
                if (cut || restored) Text(radio,right,y+48,Letters.Body,tint,Type.Heavy,Align.Right,max:right-x-188);
                int inside=Known(Station.Host).held, free=Game.PostVacancies(Game.Own,Station);
                int reserved=Station.Host.Capacity-free-inside;
                FortifyButton(new Rect(x,y+97,179,28),Station.Host);
                Text(Join(Phrase("{0} inside",inside),reserved>0?Phrase(" · {0} reserved",reserved):null,
                    Phrase(" · {0} free",free)),right,y+111,Letters.Body,paper,align:Align.Right,max:right-x-188);
            }
            else if (SupplyDepot)
                Text("Supply depot",right,y+48,Letters.Body,muted,align:Align.Right,max:180);
            else if (Game.Own.Depot!=Station)
            {
                if (StationPending) Text(Join("New units start at ",Game.DepotName),right,y+48,Letters.Body,muted,align:Align.Right,max:180);
                else TextLink(new Rect(x+160,y+34,right-x-160,30),Game.HasRally?"Start here · No rally point":DeployHere,
                    Action.Muster,stop.Id,white,Join("New units start at ",Game.DepotName,
                        " now. Units already ordered stay where they are."));
            }
            else if (home)
            {
                Text(Join("Every ",TimeLabel.Seconds(inbound.Interval)),right,y+48,Letters.Body,paper,align:Align.Right,max:88);
            }
            else
            {
                int depth=Game.Own.QueueDepth(Station);
                float pitch=Mathf.Min(14,gaugeWidth/Mathf.Max(1,depth));
                for (int i=0;i<depth;i++) Block(gaugeEnd-(depth-i)*pitch,y+43,pitch-2,10,white);
                Text(Phrase("{0} queued",depth),right,y+48,Letters.Body,paper,align:Align.Right,max:86);
            }

            UnitSign(Profile.Roster[(int)Role.Hauler],new Vector2(x+10,y+71),Signs.Middle,paper);
            var bar=new Rect(x,y+83,right-x,4);
            if (home)
            {
                var (hold,clock)=DeliveryTiming;
                Text("Next load",x+25,y+71,Letters.Body,paper);
                NextLoad(x+96,y+71,right-60);
                if (hold==null) Text(clock,right,y+71,Letters.Body,paper,align:Align.Right,max:60);
                Paint(bar,steel);
                Block(x,bar.y,bar.width*inbound.CycleProgress,bar.height,paper);
            }
            else
            {
                string incoming=ServiceText(stop,includeRunner:false);
                if (stop.Inbound>0 && stop.Service!=null)
                    incoming=Join(Phrase("+{0} · ",stop.Inbound),incoming);
                Text(incoming,x+23,y+71,Letters.Body,paper,max:right-x-23);
                StockBar(bar,stop);
            }
        }

        void StationRow(Rect row,string name,Action action,int id,string help,int cost,int people,
            string status,string command,bool ready,Group team=null,MissingResource missing=MissingResource.None,
            Production refund=null,string icon=null)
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
                Block(row.x,row.y+4,2,row.height-8,white);
            }
            float left=row.x+9, right=row.xMax-9;
            Block(left,row.yMax-1,right-left,1,steel);
            if (icon!=null)
            {
                Sign(icon,new Vector2(left+22,row.center.y),Signs.Large,!ready?muted:hot?white:friendlyMark);
                left+=56;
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
                    var tint=missing==resource?shortfall:refund!=null?friendlyMark:paper;
                    Sign(glyph==11?"box":"people",new Vector2(edge-8,y),Signs.Small,tint);
                    Text(refund==null?Number(value):Phrase("+{0}",value),edge-20,y,Letters.Body,tint,Type.Heavy,Align.Right);
                }
                Amount(11,cost,right-46,MissingResource.Supplies);
                Amount(12,people,right,MissingResource.Personnel);
                end=right-110;
            }
            Text(name,left,y,Letters.Body,hot?white:paper,Type.Heavy,max:end-left);
            y=row.center.y+offset;
            float room=right-left;
            float commandWidth=Mathf.Min(Length(command,Letters.Body,Type.Heavy),room*.47f);
            Text(status,left,y,Letters.Body,ready?paper:white,max:room-commandWidth-8);
            Text(command,right,y,Letters.Body,icon!=null?white:!ready?muted:hot?white:paper,Type.Heavy,Align.Right,max:commandWidth);
        }

        void StationVehicle(Rect row,Action action,SupplyPoint stop)
        {
            const Role role=Role.Hauler;
            bool fleet=action==Action.Fleet, automatic=action==Action.AddSupplyTruck;
            var unit=Profile.Roster[(int)role];
            queued.TryGetValue((unit,fleet,false),out var entry);
            if (automatic) entry=supplyOrders;
            var first=entry.first;
            var quote=RecruitQuote(unit,fleet:fleet,ordered:first!=null,supplyTo:automatic?Station:null);
            bool here=automatic || quote.source==Station;
            string error=here?quote.result.Error:"Queued here";
            string order=fleet ? TimeLabel.Seconds(Production.ConvoySeconds) :
                Join(automatic?"Automatic · ":null,TimeLabel.Seconds(Skirmish.Duration(role)));
            string help=error ?? (automatic?Join("Buy at ",quote.source.Name,". It supplies this base by itself.") :
                fleet ? ConvoyHint() :
                Join(Station.Name," · You decide what this truck does"));
            string queue=null;
            if (first!=null)
            {
                var (seconds,blocked)=Game.Own.DispatchEstimate(first);
                queue=first.Left>0 && blocked!=null ? Join(Phrase("{0} · ",entry.count),blocked) :
                    Join(Phrase("{0} queued · ",entry.count),first.Left<=0?BlockClock(first):Minutes(seconds));
                help=Join(first.Left<=0?BlockReason(first):help,
                    entry.count>1?" · Right-click to cancel the last one · ":" · Right-click to cancel for ",RefundAmount(entry.last));
            }
            // A teammate can move muster while this base still has orders.
            if (!here) action=first==null ? Action.Block : Action.RefundOnly;
            int id=action==Action.RefundOnly ? entry.last.Ticket : automatic?stop.Id:unit.OrderId;
            var refund=action==Action.RefundOnly ? entry.last : null;
            bool buy=refund==null && error==null && !StationPending;
            string name=fleet ? "Add a convoy truck" :
                automatic ? (buy?AddSupplyTruck:"Supply truck") : buy?"Order your own truck":"Your own truck";
            string status=error??order;
            if (fleet)
            {
                var inbound=Game.Inbound;
                name=Join(name,Phrase(" · {0} now",inbound.Fleet));
                if (first==null)
                    queue=Join(TimeLabel.Seconds(inbound.Interval)," → ",TimeLabel.Seconds(inbound.IntervalFor(inbound.Fleet+1)));
            }
            if (refund!=null && !StationPending) status="Right-click to cancel";
            if (automatic && queue==null && stop.Assigned>0) queue=Phrase("{0} assigned",stop.Assigned);
            if (buy) help=RecruitHint(quote.result,help);
            StationRow(row,name,action,id,help,quote.price,quote.staff,status,queue,refund!=null || error==null,
                missing:here?quote.result.Missing:MissingResource.None,refund:refund,icon:Profile.Roster[(int)role].Sign);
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
                help=refund!=null ? Join("No more replacements. You get back ",RefundAmount(refund)) :
                    team==null?"Cancel the request. You have not paid anything yet.":
                    "No more replacements. A team that came by itself goes back.";
            }
            else if (state!=null)
            {
                command="Replace losses";
                help="Request replacements when you need them. Each costs the price shown.";
            }
            else
            {
                dispatch=Game.CheckRecruit(Game.Own,role,false,Station,out var recruit);
                state=dispatch.Error ?? Join("From ",recruit.source.Name," · ",TimeLabel.Seconds(Skirmish.Duration(role)));
                command=dispatch.Success?"Request":"Request & wait";
                help=Join(dispatch.Success?Join("Request from ",recruit.source.Name):"Request it now and pay when it can be trained",
                    " · A replacement costs the full price.");
            }
            int eta=Game.PostEta(Station,role);
            if (eta>0) state=Join(state,"  ",Minutes(eta));
            bool assigned=team is { ReportedAt:>=0, LostAt:<0, Safe:false };
            // The locate corner is always reserved, even while a replacement is en route.
            var order=new Rect(row.x+1,row.y+2,row.width-24,row.height-4);
            string name=role==Role.Engineer?"Engineers":Game.Own.UnitName(unit);
            if (StationPending) help=WaitingForHost;
            string tip=Join(name," · ",command,Join(" · ",state," · ",help));
            bool over=Hitbox(order,StationPending?Action.Block:Action.PostTeam,StationPending?tip:RecruitHint(dispatch,tip),(int)role);
            CommandState(order,over,requested);
            var tint=over?white:requested?friendlyMark:paper;
            float cx=order.center.x+6;
            UnitSign(unit,new Vector2(cx,order.y+order.height*.22f),Signs.Large,tint);
            Text(name,cx,order.y+order.height*.51f,Letters.Body,tint,Type.Heavy,Align.Center,max:order.width-5);
            if (assigned)
            {
                var find=new Rect(order.xMax,order.y,23,order.height);
                bool locate=Hitbox(find,Action.LocateTeam,team.Call,team.Id);
                Sign("locate",new Vector2(find.center.x,order.y+17),Signs.Small,locate?white:friendlyMark);
            }
            float y=order.y+order.height*.78f;
            if (refund is { Paid:true }) Text(Phrase("+{0} refund",refund.Cost),cx,y,Letters.Body,white,Type.Heavy,Align.Center);
            else if (assigned || requested) Text(state??command,cx,y,Letters.Body,muted,Type.Heavy,Align.Center,max:order.width-5);
            else OrderPrice(cx-34,y,Number(Game.Own.UnitCost(role)),Game.Own.UnitPersonnel(role),dispatch.Missing,cx+39);
        }

        void WorkOrders(Rect r,Assignment job)
        {
            DrawerHeading(r,job.Name);
            float x=r.x,y=r.y+49;
            Paint(new Rect(x,y,r.width,78),tileFace);
            Text(StationPending ? WaitingForHost : WorkLabel(job,r.width-20),x+10,y+18,Letters.Body,job.Stalled?white:paper,Type.Heavy,max:r.width-20);
            Block(x+10,y+34,r.width-20,4,steel);
            Block(x+10,y+34,(r.width-20)*job.Progress,4,friendlyMark);
            Text(Join(job.Funded ? "Paid   " : "You have not paid yet   ",OrderCost(job.Paid,job.Staff)),x+10,y+57,Letters.Body,paper,max:r.width-20);

            var crew=Game.AssignedExcavator(job);
            StationButton(new Rect(x,y+87,108,36),Join("Site   ",GridName(job.Focus)),Action.WorkSite,job.Ticket,paper,"Go to the work");
            bool known=crew is { ReportedAt:>=0,LostAt:<0,Safe:false };
            StationButton(new Rect(x+112,y+87,r.width-112,36),known?Join("Find ",crew.Call):"Nothing heard from the crew",
                known?Action.LocateTeam:Action.Block,crew?.Id ?? 0,known?paper:muted,"Where the crew was last heard from");
            string help=Game.HelpError(job,play.Selection);
            StationButton(new Rect(x,y+128,r.width,36),help ?? Join("Send to work",WorkSaving(job)),
                help==null?Action.SendWorkers:Action.Block,job.Ticket,help==null?paper:muted,help ?? "Send the selected crew to this site");
            var jobs=Game.WorksInProgress;
            if (jobs.Count>1)
            {
                var next=jobs[(jobs.IndexOf(job)+1)%jobs.Count];
                StationButton(new Rect(x,y+169,r.width,34),Join("Next   ",next.Name,"   ",GridName(next.Focus)),
                    next.Plan.Ring?Action.PlanWatch:Action.WorkSite,next.Ticket,paper);
            }
            float bottom=Mathf.Min(r.yMax,y+300);
            Text(Awaiting(job) is Production craft?Join(craft.Name," is cancelled too."):job.Hardening?"The nest and its crew stay.":job.Access!=null?"The trench to it is cancelled too.":
                job.Line?"What is finished stays.":"You get back what isn't built yet.",
                x+4,bottom-53,Letters.Body,muted,max:r.width-8);
            StationButton(new Rect(x,bottom-37,r.width,37),job.Funded ? Join("Cancel · Recover ",OrderCost(job.CancellationRefund,job.Staff)) : "Cancel",
                Action.CancelWork,job.Ticket,white);
        }

        void PostOrders(Rect r)
        {
            var watch=WatchJob?.Watch ?? play.Watch;
            DisplayedWatch=watch;
            int free=PostRoster.Capacity-watch.Seats;
            string seats=free==1 ? "1 seat free" : Phrase("{0} seats free",free);
            StationHeader(r,PlanningWatch?"Outpost":"Outpost build",seats,free==0?white:paper);
            float begin=PlanningWatch?145:80;
            if (PlanningWatch)
            {
                var plan=play.Plan;
                string action=watch.Slots==0?"Click the ground to build · No teams":"Click the ground to build · With teams";
                Text(action,r.x+4,r.y+85,Letters.Body,white,Type.Heavy,max:r.width-8);
                Text(Join("Build · ",OrderCost(plan.Cost,plan.Staff)),r.x+4,r.y+106,Letters.Body,white,max:r.width-8);
                bool covered=InStockRange(play.BuildPoint);
                string link=play.OverHud?"Point at the ground to check the radio there":covered?
                    "Radio reaches this place":"Out of radio range · It will need a runner";
                Text(link,r.x+4,r.y+127,Letters.Body,covered || play.OverHud?muted:white,max:r.width-8);
            }
            StationButton(new Rect(r.x,r.y+40,104,31),"Clear teams",Action.WatchPreset,0,paper);
            if (PlanningWatch)
                StationButton(new Rect(r.x+108,r.y+40,r.width-108,31),"Find site",Action.FindGround,0,paper);
            else
            {
                Text(StationPending?WaitingForHost:WorkLabel(WatchJob,r.width-116),r.xMax-4,r.y+54,Letters.Body,paper,Type.Heavy,Align.Right,max:r.width-116);
                Block(r.x+110,r.y+68,(r.width-110)*WatchJob.Progress,3,friendlyMark);
            }

            var roles=Skirmish.WatchRoles;
            float pitch=Mathf.Min(60,(r.height-begin-54)/roles.Length);
            for (int i=0;i<roles.Length;i++)
            {
                var role=roles[i];
                var unit=Profile.Roster[(int)role];
                var row=new Rect(r.x,r.y+begin+i*pitch,r.width,pitch);
                bool requested=watch.Has(role);
                string name=role==Role.Engineer?"Engineers":Game.Own.UnitName(unit);
                string cost=OrderCost(Game.Own.UnitCost(role),Game.Own.UnitPersonnel(role));
                string error=requested ? null : Game.WatchError(watch.With(role,true));
                string help=error ?? (requested?"Leave this team out":
                    Join(cost,". A replacement costs the full price."));
                float y=row.center.y, height=Mathf.Min(32,row.height-4);
                var button=new Rect(row.xMax-84,y-height/2,84,height);
                float offset=Mathf.Min(9,row.height*.23f);
                float left=row.x+8, right=button.x-8;
                if (requested) Block(row.x,row.y+2,3,row.height-5,friendlyMark);
                Text(name,left,y-offset,Letters.Body,error!=null?muted:paper,Type.Heavy,max:right-left);
                string need=Phrase("{0} seats",unit.Members);
                Text(cost,left,y+offset,Letters.Body,requested?friendlyMark:paper,max:right-left-Length(need,Letters.Body)-8);
                Text(need,right,y+offset,Letters.Body,error!=null?white:muted,align:Align.Right);
                if (hover.action==Action.Block && row.Contains(mouse)) hint=help;
                StationButton(button,requested?"Remove":error!=null?"No room":"Add",
                    Action.PostTeam,(int)role,error!=null?muted:requested?friendlyMark:paper,help);
                Block(row.x,row.yMax-1,row.width,1,steel);
            }
            float end=r.y+begin+roles.Length*pitch;
            string bill=watch.Slots==0 ? "It also works without a crew" :
                Join("Teams · ",OrderCost(watch.CostFor(Game.Own),watch.Personnel));
            Text(bill,r.x+4,end+15,Letters.Body,paper,Type.Heavy,max:r.width-8);
            Text(watch.Slots==0?"You can add teams now or later.":"You pay when they are trained. Replacements cost the same.",
                r.x+4,end+35,Letters.Body,muted,max:r.width-8);
        }

        string RunnerStatus(Site post)
        {
            var trip=post.Runners;
            if (trip.problem!=null) return trip.problem;
            bool trench=post.Courier?.FollowingTrench==true;
            if (trip.carry>0) return Phrase(trench?"Runner in trench · {0} ammo":"Runner bringing {0} ammo",trip.carry);
            if (trip.fetching>0) return Join(trench?"Trench to ":post.Courier?.ErrandTo==null?"Report to ":"Runner going to ",trip.source.Name);
            if (trip.returning>0) return trench?"Returning in trench":"Runner returning";
            return null;
        }

        // A radio station or bunkhouse in the open has no house panel. It opens in the drawer, to be taken down there.
        internal static bool PlainService(Site site) => site.Host==null && site.Type is Works.Relay or Works.Bunkhouse;

        void ServiceOrders(Rect r)
        {
            StationHeader(r,Clinic.Name,Clinic.Type==Works.Relay ? Phrase("{0} m radius",Game.Own.RadioReach(Clinic)) :
                Phrase("{0} beds",Clinic.Plan.Beds),paper);
            float y=r.y+48;
            y+=WrappedCopy(Clinic.Plan.Description,r.width-8,r.x+4,y+Tall(Letters.Body),paper);
            TakeDownButton(new Rect(r.x,y+16,r.width,37));
        }

        // Where the drawer's place can be taken down.
        bool TakeDownButton(Rect r)
        {
            if (!Game.CanTakeDown(Game.Own,null,Clinic)) return false;
            StationButton(r,"Take down",Action.TakeDown,Game.Sites.IndexOf(Clinic),paper,
                Clinic.Host==null ? "Its staff come back. No refund." : "Its staff come back. The building stays. No refund.");
            return true;
        }

        internal int CarePage;
        readonly List<(Group group,int hurt,int seconds,float distance)> wounded=new();

        // Sort only reported groups. A distant injury is a navigation aid,
        // not evidence that someone has already reached treatment.
        void MedbayOrders(Rect r)
        {
            var ward=Game.Wards.Of(Clinic);
            DisplayedMedic=ward.Requested;
            int reach=Game.Own.CareReach(Clinic);
            float x=r.x,y=r.y;
            StationHeader(r,Clinic.Name,Phrase("{0} m radius",reach),paper);
            Paint(new Rect(x,y+41,r.width,81),tileFace);
            Text(Clinic.Capture>0?"Care paused":ward.Treating==0?"Ready for patients":Phrase("{0} in care",ward.Treating),
                x+10,y+60,Letters.Body,Clinic.Capture>0?white:friendlyMark,Type.Heavy,max:172);
            Text(Phrase("{0} recovered",ward.Recovered),r.xMax-10,y+60,Letters.Body,paper,Type.Heavy,Align.Right,max:111);
            Text(ward.Patient??(Clinic.Capture>0?"Goes on when the enemy is gone.":"The wounded inside the ring get better."),
                x+10,y+87,Letters.Body,paper,max:ward.Patient==null?r.width-20:r.width-110);
            if (ward.Patient!=null)
                Text(Percent(ward.Progress),r.xMax-10,y+87,Letters.Body,paper,align:Align.Right);
            Block(x+10,y+106,r.width-20,5,steel);
            Block(x+10,y+106,(r.width-20)*Mathf.Clamp01(ward.Progress),5,friendlyMark);

            var medic=Profile.Roster[(int)Role.Medic];
            var quote=RecruitQuote(medic);
            Portrait(Bust(Role.Medic),x,y+131,48);
            Text(Game.Own.UnitName(medic),x+54,y+144,Letters.Body,white,Type.Heavy,max:r.width-170);
            var order=ward.Order;
            string status,command,help;
            if (order!=null)
            {
                var (seconds,blocked)=Game.Own.DispatchEstimate(order);
                status=order.Left<=0 ? BlockClock(order) : blocked ??
                    Join(order.Waiting?"Queued at ":"Training at ",order.Source.Name," · ",Minutes(seconds));
                command="Cancel and refund";
                help=Join("No more replacements. You get back ",RefundAmount(order));
                Block(x+54,y+176,(r.width-60)*order.Progress,3,friendlyMark);
            }
            else if (ward.Requested)
            {
                status=ward.Status;
                command=ward.Team==null?"Cancel request":"Release team";
                help=ward.Team==null?"Cancel the request. You have not paid yet":"No more replacements. The team is free for other orders";
                if (ward.Team is { ReportedAt:>=0, LostAt:<0, Safe:false } team)
                    StationButton(new Rect(r.xMax-110,y+127,110,29),team.Call,Action.LocateTeam,team.Id,paper,"Go to the team");
            }
            else
            {
                status=Clinic.Capture>0?"Care paused":quote.result.Error ??
                    Join("From ",quote.source.Name," · ",TimeLabel.Seconds(Skirmish.Duration(Role.Medic)));
                command=Game.Own.FreeTowns?"Request rescue crew":"Request medic team";
                help=RecruitHint(quote.result,"They come here from the base. You pay when they are trained.");
            }
            Text(status,x+54,y+165,Letters.Body,order?.Left<=0?white:ward.Requested?paper:muted,max:r.width-58);
            // Beside the order button: a low window has no line to spare above the wounded.
            float commandWidth=TakeDownButton(new Rect(r.xMax-88,y+185,88,37)) ? r.width-96 : r.width;
            StationButton(new Rect(x,y+185,commandWidth,37),command,Action.CareTeam,0,ward.Requested?white:friendlyMark,help);
            string price=order!=null ? Join("Refund · ",RefundAmount(order)) :
                Join(ward.Team==null?null:"Replacement · ",OrderCost(quote.price,quote.staff)," · 1 slot");
            Text(price,x+4,y+239,Letters.Body,!ward.Requested && quote.result.Shortage?white:paper,Type.Heavy,max:r.width-8);
            Text("Send the wounded here. Medics carry those who can't walk.",x+4,y+260,Letters.Body,muted,max:r.width-8);
            if (Clinic.Host!=null)
                FortifyButton(new Rect(x,y+266,r.width,26),Clinic.Host);
            else Text("If you give the team an order, no replacements come.",x+4,y+279,Letters.Body,muted,max:r.width-8);
            wounded.Clear();
            foreach (var g in Units)
            {
                if (!Current(g) || !g.HasReports || !g.Stats.Human) continue;
                int hurt=0,seconds=int.MaxValue;
                float distance=float.PositiveInfinity;
                foreach (ref readonly var p in g.Reports)
                {
                    if (p.Condition is not (Condition.Injured or Condition.Unable)) continue;
                    float away=Vector2.Distance(p.Position,Clinic.Position);
                    if (away<reach) continue;
                    ++hurt;
                    // Keep distance and remaining time from the same reported casualty.
                    int remaining=p.AidSeconds>0 ? p.AidSeconds : int.MaxValue;
                    if (remaining<seconds || remaining==seconds && away<distance)
                        (seconds,distance)=(remaining,away);
                }
                if (hurt>0) wounded.Add((g,hurt,seconds,distance));
            }
            wounded.Sort(static (a,b)=>(a.seconds,a.distance,a.group.Id).CompareTo((b.seconds,b.distance,b.group.Id)));
            Text("Too far to be treated",x+4,y+308,Letters.Body,paper,Type.Heavy);
            int rows=Mathf.Max(1,Mathf.FloorToInt((r.height-324)/36));
            int pages=Mathf.Max(1,(wounded.Count+rows-1)/rows);
            CarePage=Mathf.Clamp(CarePage,0,pages-1);
            if (pages>1)
            {
                Code(Pair(CarePage+1,pages),r.xMax-57,y+308,muted,Letters.Body,Align.Center);
                if (CarePage>0) StationButton(new Rect(r.xMax-112,y+293,32,30),"<",Action.CarePage,CarePage-1,paper);
                if (CarePage+1<pages) StationButton(new Rect(r.xMax-32,y+293,32,30),">",Action.CarePage,CarePage+1,paper);
            }
            else Text(wounded.Count==1?"1 squad":Phrase("{0} squads",wounded.Count),r.xMax-6,y+308,Letters.Body,muted,align:Align.Right);
            for (int i=0;i<rows && CarePage*rows+i<wounded.Count;i++)
            {
                var (group,hurt,seconds,distance)=wounded[CarePage*rows+i];
                bool urgent=seconds!=int.MaxValue;
                var row=new Rect(x,y+324+i*36,r.width,35);
                if (Hitbox(row,Action.LocateTeam,urgent ? Join("Go to the squad · They need help within ",TimeLabel.Seconds(seconds)," at last report") :
                    "Go to the squad",group.Id)) Paint(row,raised);
                Text(group.Call,x+5,row.center.y,Letters.Body,paper,Type.Heavy,max:105);
                Text(Phrase("{0} hurt",hurt),x+117,row.center.y,Letters.Body,white);
                Text(urgent ? TimeLabel.Seconds(seconds) : Phrase("{0} m",Mathf.CeilToInt(distance)),
                    r.xMax-88,row.center.y,Letters.Body,urgent?white:muted,align:Align.Right);
                if (Game.CanOrder(group))
                    StationButton(new Rect(r.xMax-80,row.y+2,80,31),"Send here",Action.SendToCare,group.Id,paper,
                        "Send the whole squad here. Those who can't walk have to be carried.");
                Block(x,row.yMax,r.width,1,steel);
            }
        }
    }
}
