using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void StationButton(Rect r,string label,Action action,int id,Color32 color,string help=null)
        {
            bool over=Hitbox(r,action,help,id);
            ControlFace(r,over);
            Text(label,r.center.x,r.center.y,15,over?white:color,Type.Heavy,Align.Center,max:r.width-10);
        }

        void StationHeader(Rect r,string title,string state,Color32 tint)
        {
            Text(title,r.x+4,r.y+17,20,white,Type.Heavy,max:134);
            Text(state,r.xMax-77,r.y+17,14,tint,Type.Heavy,Align.Right,max:93);
            StationButton(new Rect(r.xMax-70,r.y+1,70,31),"Back",Action.Back,0,paper,"Back to orders   Esc");
        }

        // Only plans use the drawer. Opening the completed station does not
        // change the camera inset or the selected groups for right-click orders.
        internal bool StationAvailable => Game.CanSupplyTo(Station) && Station.Side==Game.Viewer &&
            (Station.Type==Works.ForwardBase || Outpost?.Host?.Service==Station);
        internal ILanOrder StationRequest;
        internal bool StationPending => StationRequest?.State==LanOrderState.Pending;
        Site dockedStation;
        bool stationLeft;
        Rect stationPanel;
        Rect BesideStation => stationLeft ? new Rect(stationPanel.xMax,0,w-stationPanel.xMax,h) :
            new Rect(0,0,stationPanel.x,h);

        const int StationTop=144, StationFoot=48;
        static readonly Role[] stationVehicles={ Role.Hauler, Role.Mole, Role.Workshop };
        int StationRows => Outpost!=null ? Skirmish.WatchRoles.Length :
            stationVehicles.Length+(Station==Game.Sites[0]?1:0);

        void MeasureStation()
        {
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
            float top=stationLeft ? BarHeight+152 : DrawerTop+44;
            float available=h-top-(stationLeft?margin:36);
            float height=Mathf.Min(available,StationTop+StationFoot+StationRows*(Outpost==null?64:46));
            stationPanel=new Rect(stationLeft?margin:w-margin-width,top,width,height);
        }

        void StationPanel()
        {
            var r=stationPanel;
            PanelPlate(r,Fade(ink,.92f));
            float x=r.x+20, right=r.xMax-20;
            Text(Upper(Station.Name),x,r.y+26,18,white,Type.Heavy,spacing:1.6f,max:158);
            var close=new Rect(r.xMax-38,r.y+6,38,38);
            bool hot=Hitbox(close,Action.Back,"Close   Esc");
            Icon(15,close.center.x-8,close.center.y-8,16,hot?white:quiet);

            ReadNetwork(Station);
            if (Outpost==null) ReadProduction();
            var stop=FindStop(Station,null);
            var (state,dot)=SupplyStatus(stop);
            if (StationPending) (state,dot)=("Waiting for host",amber);
            float labelEnd=right-28;
            Text(state,labelEnd,r.y+26,15,paper,Type.Book,Align.Right,max:118);
            Dot(new Vector2(labelEnd-Mathf.Min(118,Length(state,15))-11,r.y+26),8,dot);
            StationReport(stop,x,right,r.y);
            Block(x,r.y+StationTop-8,right-x,1,steel);
            float pitch=(r.height-StationTop-StationFoot)/StationRows;
            var row=new Rect(x-9,r.y+StationTop,right-x+18,pitch);
            if (Outpost!=null)
            {
                foreach (var role in Skirmish.WatchRoles)
                {
                    StationTeam(row,role);
                    row.y+=pitch;
                }
            }
            else
            {
                foreach (var role in stationVehicles)
                {
                    StationVehicle(row,role);
                    row.y+=pitch;
                }
                if (Station==Game.Sites[0]) StationVehicle(row,Role.Hauler,true);
            }
            var foot=new Rect(x-9,r.yMax-StationFoot+3,right-x+18,38);
            if (Station!=Game.Sites[0])
            {
                TextLink(new Rect(foot.x,foot.y,99,38),stop.Paused?"Resume road":"Pause road",
                    Action.Route,stop.Id,paper,PriorityHelp(stop));
                var supply=TruckAction(Station,null);
                TextLink(new Rect(foot.x+99,foot.y,94,38),supply.label,stop.Paused?Action.Block:Action.SupplyPost,
                    stop.Id,stop.Paused?quiet:paper,supply.help);
                foot.xMin+=193;
            }
            float half=foot.width*.5f;
            TextLink(new Rect(foot.x,foot.y,half,38),"Control",Action.MapLayer,(int)MapLayer.Control,paper);
            TextLink(new Rect(foot.xMax-half,foot.y,half,38),"Supply",Action.MapLayer,(int)MapLayer.Supply,paper,
                "Open the supply map at this site");
        }

        (string state,Color32 dot) SupplyStatus(SupplyPoint stop)
        {
            if (Station.Capture>0) return ("Contested",accent);
            if (stop.Paused) return ("Paused",amber);
            if (stop.Interrupted || stop.Service?.Blocked==true) return ("Blocked",accent);
            if (Station==Game.Sites[0]) return DeliveryTiming.hold is string hold ? (hold,accent) :
                (Game.Inbound.State==Freight.Unloading?"Unloading":"Scheduled",calm);
            if (Game.RadioCut(Station)) return ("Radio cut",amber);
            if (Station.Parent==null) return ("No link",amber);
            if (stop.Stock<0) return ("Awaiting report",quiet);
            if (stop.Covered) return ("Active",calm);
            return stop.Missing==0 ? ("Stocked",calm) : ("Waiting",amber);
        }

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
            if (!home && stop.Stock>=0 && Game.Ticks-Station.ReportedAt>=Production.TicksPerSecond)
                stock=Join(ReportLabel(Station.ReportedAt),"    ",stock);
            Line("STORES",stock,58);
            var bar=new Rect(x,y+98,right-x,3);
            var inbound=Game.Inbound;
            if (home)
            {
                var (hold,clock)=DeliveryTiming;
                Line("NEXT LOAD",Join("+",OrderCost(Game.Own.NextStores,Game.Own.NextRecruits),
                    hold==null?Join("    ",clock):null),83);
                Paint(bar,steel);
                Block(x,bar.y,bar.width*inbound.CycleProgress,bar.height,paper);
            }
            else
            {
                string incoming=ServiceText(stop);
                if (stop.Road is { State:Freight.Unloading } road && stop.Inbound>0)
                    incoming=Join(Phrase("+{0} · unloading  ",stop.Inbound),Minutes(Mathf.CeilToInt(road.HandlingLeft)));
                else if (stop.Inbound>0 && (stop.Service!=null || stop.Road?.State==Freight.Loading))
                    incoming=Join(Phrase("+{0} · ",stop.Inbound),incoming);
                Line("DELIVERY",incoming,83);
                StockBar(bar,stop);
            }
            if (Outpost!=null)
            {
                int inside=Known(Station.Host).held, free=Game.PostVacancies(Game.Own,Station);
                int reserved=Station.Host.Capacity-free-inside;
                Line("SEATS",Join(Phrase("{0} inside",inside),reserved>0?Phrase(" · {0} reserved",reserved):null,
                    Phrase(" · {0} free",free)),118);
            }
            else if (Game.Own.Depot!=Station && !StationPending)
                TextLink(new Rect(x,y+103,right-x,30),"Muster here",Action.Base,stop.Id,amber,"Select this FOB and clear the rally point");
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
            else Line("DISPATCH",Join(Pair(Game.Own.QueueDepth(Station),Game.Own.QueueLimit)," queued"),118);
        }

        void StationRow(Rect row,string name,Action action,int id,string help,int cost,int people,
            string status,string command,bool ready,Group team=null,MissingResource missing=MissingResource.None)
        {
            // A newly reported team must not turn part of the order target into Find.
            if (Outpost!=null)
            {
                row.width-=52;
                if (team is { ReportedAt:>=0, LostAt:<0, Safe:false })
                    TextLink(new Rect(row.xMax,row.y,52,row.height),"Find",Action.LocateTeam,team.Id,paper,team.Call);
            }
            string supplies=Phrase("{0} supplies",cost);
            string staff=people==1?"1 person":Phrase("{0} people",people);
            if (people>0) help=Join(supplies," · ",staff,Join("  /  ",help));
            if (StationPending) { ready=false; help="Waiting for host"; }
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
            Text(Upper(name),left,y,16,hot?white:paper,Type.Heavy,spacing:.5f,max:right-left-170);
            if (people>0)
            {
                Text(supplies,right-72,y,15,missing==MissingResource.Supplies?accent:paper,align:Align.Right);
                Text(staff,right,y,15,missing==MissingResource.Personnel?accent:paper,align:Align.Right);
            }
            y=row.center.y+offset;
            Text(status,left,y,15,ready?paper:amber,max:right-left-Length(command,15,Type.Heavy)-12);
            Text(command,right,y,15,!ready?quiet:hot?white:amber,Type.Heavy,Align.Right);
        }

        void StationVehicle(Rect row,Role role,bool fleet=false)
        {
            var unit=Profile.Roster[(int)role];
            queued.TryGetValue((unit,fleet),out var entry);
            var first=entry.first;
            var quote=RecruitQuote(unit,fleet:fleet,ordered:first!=null);
            bool here=quote.source==Station;
            string error=here?quote.result.Error:"Muster here first";
            string order=fleet ? Phrase("{0}s preparation · No unit slot",Game.Own.ConvoySeconds) :
                Phrase("{0}s preparation · 1 unit slot",Game.Own.DispatchSeconds(role));
            string help=error ?? (fleet?ConvoyHint():Join(Station.Name,"  /  ",order));
            string queue=null;
            if (first!=null)
            {
                var (seconds,blocked)=Game.Own.DispatchEstimate(first);
                string eta=first.Left<=0 ? BlockClock(first) : blocked ?? Minutes(seconds);
                queue=Join(Phrase("{0} queued · ",entry.count),eta);
                help=Join(first.Left<=0?BlockReason(first):help,"  /  Right-click cancels last",
                    entry.last.Cost==quote.price?null:Phrase(" (+{0} supplies)",entry.last.Cost));
            }
            // A teammate can move muster while this base still has orders.
            var action=fleet ? Action.Fleet : Action.Buy;
            if (!here || quote.complete) action=first==null ? Action.Block : Action.RefundOnly;
            int id=action==Action.RefundOnly ? entry.last.Ticket : unit.OrderId;
            var refund=action==Action.RefundOnly || fleet ? entry.last : null;
            string command=quote.next!=null?"Research":"Order";
            if (action==Action.Block) command=quote.complete?"Max":null;
            if (refund!=null) command="Right-click to cancel";
            string status=here && quote.next!=null ? quote.unlock : error ?? order;
            StationRow(row,fleet?"Convoy truck":Game.Own.UnitName(unit),action,id,help,
                refund?.Cost??quote.price,refund?.Staff??quote.staff,
                status,command,refund!=null || error==null || here && quote.next!=null,
                missing:here?quote.result.Missing:MissingResource.None);

            string purpose=!fleet ? VehiclePurpose(unit) : quote.complete ? Phrase("Deliveries every {0}s",Game.Inbound.Interval) :
                Join(Phrase("Deliveries {0}s → ",Game.Inbound.Interval),Phrase("{0}s",Game.Inbound.UpgradedInterval));
            Text(purpose,row.x+9,row.center.y,14,quiet,max:row.width-30-Length(queue,14,Type.Heavy));
            Text(queue,row.xMax-9,row.center.y,14,amber,Type.Heavy,Align.Right);
        }

        void StationTeam(Rect row,Role role)
        {
            var unit=Profile.Roster[(int)role];
            bool requested=Game.PostRequested(Station,role);
            var team=Game.PostGroup(Station,role);
            int cost=Game.Own.UnitCost(role);
            string state=UnlockNote(role,out var next);
            OrderCheck dispatch=default;
            string command;
            string help;
            if (next!=null)
            {
                command="Research";
                help=Join("Open research for ",next.Name);
            }
            else
            {
                state=Game.PostStatus(Station,role);
                // A standing request can wait through a shortage. Only quote a new dispatch.
                if (state==null)
                {
                    dispatch=Game.CheckRecruit(Game.Own,role,false,Station,out var order);
                    state=dispatch.Error ?? Join("From ",order.source.Name,Phrase(" · {0}s",Game.Own.DispatchSeconds(role)));
                }
                int eta=Game.PostEta(Station,role);
                if (eta>0) state=Join(state,"  ",Minutes(eta));
                command=!requested?"Request":team==null?"Cancel":"Stop";
                help=requested?"Stop replacements, refund queued orders and recall only teams sent by the FOB.":
                    team!=null?"Keep this post staffed. Replacements cost full price and use 1 unit slot.":
                    Join(dispatch.Success?Join("Request from ",Station.Parent?.Name??"the supply base"):"Request now, dispatch when ready",
                        " · 1 unit slot. Replacements cost full price.");
            }
            StationRow(row,Game.Own.UnitName(unit),Action.PostTeam,(int)role,help,cost,unit.Personnel,state,command,true,team,dispatch.Missing);
        }

        void PostOrders(Rect r)
        {
            var watch=WatchJob?.Watch ?? play.Watch;
            int free=PostRoster.Capacity-watch.Seats;
            string seats=free==1 ? "1 seat free" : Phrase("{0} seats free",free);
            StationHeader(r,PlanningWatch?"Outpost plan":"Building outpost",seats,free==0?amber:ice);
            StationButton(new Rect(r.x,r.y+40,104,31),"Clear teams",Action.WatchPreset,0,paper);
            if (PlanningWatch)
                StationButton(new Rect(r.x+108,r.y+40,r.width-108,31),"Find open ground",Action.FindGround,0,ice);
            else
            {
                Text(WorkLabel(WatchJob),r.xMax-4,r.y+54,14,ice,Type.Heavy,Align.Right,max:r.width-116);
                Block(r.x+110,r.y+68,(r.width-110)*WatchJob.Progress,3,calm);
            }

            var roles=Skirmish.WatchRoles;
            float pitch=Mathf.Min(60,(r.height-80-54)/roles.Length);
            for (int i=0;i<roles.Length;i++)
            {
                var role=roles[i];
                var unit=Profile.Roster[(int)role];
                var row=new Rect(r.x,r.y+80+i*pitch,r.width,pitch);
                bool requested=watch.Has(role);
                string cost=OrderCost(Game.Own.UnitCost(role),unit.Personnel);
                string state=UnlockNote(role,out var next);
                string error=requested ? null : next!=null ? Join("Requires ",next.Name) : Game.WatchError(watch.With(role,true));
                string help=error ?? (requested?"Remove this team from the plan":
                    Join(cost," and 1 unit slot. Replacements cost the same."));
                float y=row.center.y, height=Mathf.Min(32,row.height-4);
                var button=new Rect(row.xMax-84,y-height/2,84,height);
                float offset=Mathf.Min(9,row.height*.23f);
                float left=row.x+8, right=button.x-8;
                if (requested) Block(row.x,row.y+2,3,row.height-5,calm);
                Text(Game.Own.UnitName(unit),left,y-offset,15,error!=null?quiet:paper,Type.Heavy,max:104);
                Text(state??Phrase("{0} seats",unit.Members),right,y-offset,14,error!=null?amber:quiet,align:Align.Right,max:right-left-110);
                Text(cost,left,y+offset,14,requested?calm:paper,max:right-left);
                StationButton(button,requested?"Remove":next!=null?"Locked":error!=null?"No room":"Add",
                    Action.PostTeam,(int)role,error!=null?quiet:requested?calm:ice,help);
                Block(row.x,row.yMax-1,row.width,1,steel);
            }
            float end=r.y+80+roles.Length*pitch;
            string bill=watch.Slots==0 ? "No teams requested" :
                Join("Teams · ",OrderCost(watch.Cost(Game.Own),watch.Personnel),
                    watch.Slots==1?" · 1 slot":Phrase(" · {0} slots",watch.Slots));
            Text(bill,r.x+4,end+15,15,paper,Type.Heavy,max:r.width-8);
            Text(watch.Slots==0?"Send your own teams when the outpost opens.":"You pay when each team enters the queue.",
                r.x+4,end+35,14,quiet,max:r.width-8);
        }

        string RunnerStatus(Site post)
        {
            var trip=post.Runners;
            if (trip.problem!=null) return trip.problem;
            if (trip.fetching>0 && trip.returning>0)
                return Join(Phrase("{0} heading out, ",trip.fetching),Phrase("{0} returning",trip.returning));
            if (trip.carry>0) return Phrase("Runner bringing {0} supplies",trip.carry);
            if (trip.fetching>0) return trip.fetching==1 ? Join("Runner going to ",trip.source.Name) :
                Phrase("{0} runners collecting supplies",trip.fetching);
            if (trip.returning>0) return trip.returning==1 ? "Runner returning" : Phrase("{0} runners returning",trip.returning);
            return null;
        }

        internal int CarePage;
        readonly List<(Group group,int hurt,float distance)> wounded=new();

        // Sort only reported groups. A distant injury is a navigation aid,
        // not evidence that someone has already reached treatment.
        void MedbayOrders(Rect r)
        {
            var ward=Game.Medbay(Clinic);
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
            Portrait(Bust(Role.Medic),x,y+131,48);
            Text(Game.Own.FreeTowns?medic.NameFor(Game.Own.Faction):"Medic team",x+54,y+144,17,white,Type.Heavy);
            var order=ward.Order;
            string status=ward.Status;
            if (order!=null && !order.Waiting)
                status=order.Left<=0 ? BlockReason(order) : Join(status,"  /  ",Minutes(order.Seconds));
            Text(status,x+54,y+165,14,order?.Left<=0?accent:ward.Requested?ice:quiet,max:r.width-58);
            if (ward.Team!=null)
                StationButton(new Rect(r.xMax-110,y+127,110,29),ward.Team.Call,Action.LocateTeam,ward.Team.Id,ice,"Locate team");
            if (order!=null) Block(x+54,y+176,(r.width-60)*order.Progress,3,calm);
            var b=new Rect(x,y+185,r.width,37);
            StationButton(b,ward.Requested?order!=null?"Cancel and refund":"End automatic cover":
                Game.Own.FreeTowns?"Request rescue crew":"Request medic team",
                Action.CareTeam,0,ward.Requested?amber:calm,
                ward.Requested?"Stop replacement orders and release this squad":"Train a squad at the FOB and send it here");
            Text(Join(Phrase("{0} supplies",Game.Own.UnitCost(Role.Medic)),Phrase("   /   {0} people",medic.Personnel),"   /   1 slot per team"),
                x+4,y+239,14,paper,Type.Heavy,max:r.width-8);
            Text("Move wounded here. Medics carry those who can't walk.",x+4,y+260,14,quiet,max:r.width-8);
            Text("Losses trigger a new order. Manual orders end cover.",x+4,y+279,14,quiet,max:r.width-8);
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
            if (wounded.Count==0) Text("No wounded reported outside the ring",x+5,y+340,15,quiet);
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
