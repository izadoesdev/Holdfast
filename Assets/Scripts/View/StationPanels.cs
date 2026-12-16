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
        Rect stationPanel;
        Rect BesideStation => stationPanel.center.x<w*.5f ? new Rect(stationPanel.xMax,0,w-stationPanel.xMax,h) :
            new Rect(0,0,stationPanel.x,h);

        const int StationTop=170, StationFoot=52;
        static readonly Role[] stationVehicles={ Role.Hauler, Role.Mole, Role.Workshop };
        int StationRows => Outpost!=null ? Skirmish.WatchRoles.Length :
            stationVehicles.Length+(Station==Game.Sites[0]?1:0);

        void MeasureStation()
        {
            const float width=354, margin=12;
            var position=Station.Position;
            Place(position.World(Game.Map.Natural(position)),out var at);
            float gap=Mathf.Clamp(Station.Plan.Radius*h/play.Rig.Span+16,54,180);
            float x=at.x+gap;
            if (x+width>w-margin) x=at.x-gap-width;
            x=Mathf.Clamp(x,margin,w-margin-width);
            float top=BarHeight+margin;
            if (x+width>fieldControls.x) top=fieldControls.yMax+8;
            if (x<366 && ShowsTraining && (play.Training.Active || play.Training.Finished)) top=BarHeight+152;
            // Reserve the whole caption lane so a new radio line can't move a button.
            if (x<ObjectiveCenter+220 && x+width>ObjectiveCenter-220 && play.Prefs.Radio.Enabled)
                top=Mathf.Max(top,BarHeight+FollowSpace+84);
            float height=Mathf.Min(h-top-margin,StationTop+StationFoot+StationRows*(Outpost==null?48:42));
            stationPanel=new Rect(x,Mathf.Clamp(at.y-height*.6f,top,h-margin-height),width,height);
        }

        void StationPanel()
        {
            var r=stationPanel;
            PanelPlate(r,Fade(ink,.91f));
            float x=r.x+15, right=r.xMax-15;
            Text(Upper(Station.Name),x,r.y+23,19,white,Type.Heavy,spacing:1.7f,max:r.width-172);
            if (StationPending) Text("Sent to host",right-57,r.y+23,14,amber,Type.Heavy,Align.Right);
            var close=new Rect(right-48,r.y+6,54,32);
            bool hot=Hitbox(close,Action.Back,"Close site orders   Esc");
            Code("ESC",close.x+2,close.center.y,hot?white:quiet);
            Icon(15,right-14,close.center.y-8,16,hot?white:quiet);

            ReadNetwork(Station);
            var stop=FindStop(Station,null);
            StationReport(stop,x,right,r.y);
            Block(x,r.y+140,right-x,1,steel);
            Text(Outpost==null?"ORDER HERE":"AUTO TEAMS",x,r.y+155,12,quiet,Type.Heavy,spacing:1.2f);
            Text("PEOPLE",right-78,r.y+155,12,quiet,Type.Heavy,Align.Right,.8f);
            Text("SUPPLIES",right-6,r.y+155,12,quiet,Type.Heavy,Align.Right,.8f);

            float pitch=(r.height-StationTop-StationFoot)/StationRows;
            var row=new Rect(x-3,r.y+StationTop,right-x+6,pitch-2);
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
                ReadProduction();
                foreach (var role in stationVehicles)
                {
                    StationVehicle(row,role);
                    row.y+=pitch;
                }
                if (Station==Game.Sites[0]) StationVehicle(row,Role.Hauler,true);
            }
            var foot=new Rect(x-3,r.yMax-42,right-x+6,32);
            if (Station!=Game.Sites[0])
            {
                StationButton(new Rect(foot.x,foot.y,95,32),stop.Paused?"Resume road":"Pause road",
                    Action.Route,stop.Id,stop.Paused?amber:paper,PriorityHelp(stop));
                var supply=TruckAction(Station,null);
                StationButton(new Rect(foot.x+98,foot.y,90,32),supply.label,Action.SupplyPost,stop.Id,ice,supply.help);
                foot.xMin+=191;
            }
            float half=(foot.width-3)*.5f;
            StationButton(new Rect(foot.x,foot.y,half,32),"Control",Action.MapLayer,(int)MapLayer.Control,paper);
            StationButton(new Rect(foot.xMax-half,foot.y,half,32),"Supply",Action.MapLayer,(int)MapLayer.Supply,ice,
                "Open the supply map at this site");
        }

        (string state,Color32 dot) SupplyStatus(SupplyPoint stop)
        {
            if (Station.Capture>0) return ("Contested",accent);
            if (stop.Paused) return ("Paused",amber);
            if (stop.Interrupted || stop.Service?.Blocked==true) return ("Blocked",accent);
            if (Station==Game.Sites[0]) return (Game.Inbound.State==Freight.Unloading?"Unloading":"Scheduled",calm);
            if (Game.RadioCut(Station)) return ("Radio cut",amber);
            if (Station.Parent==null) return ("No link",amber);
            if (stop.Stock<0) return ("Awaiting report",quiet);
            if (stop.Covered) return ("Active",calm);
            return stop.Missing==0 ? ("Stocked",calm) : ("Waiting",amber);
        }

        void StationReport(SupplyPoint stop,float x,float right,float y)
        {
            bool home=Station==Game.Sites[0];
            void Line(string label,string value,float offset,Color32 color,bool dot=false)
            {
                float width=right-x-Length(label,13,Type.Heavy,1.15f)-14-(dot?16:0);
                Text(label,x,y+offset,13,quiet,Type.Heavy,spacing:1.15f);
                Text(value,right,y+offset,16,dot?white:color,Type.Heavy,Align.Right,max:width);
                if (dot) Dot(new Vector2(right-Mathf.Min(width,Length(value,16,Type.Heavy))-13,y+offset),10,color);
            }

            var inbound=Game.Inbound;
            var (state,dot)=SupplyStatus(stop);
            Line("SUPPLY LINE",state,50,dot,true);
            string stock=StockText(stop);
            if (!home && stop.Stock>=0) stock=Join(ReportLabel(Station.ReportedAt),"    ",stock);
            Line("STORES",stock,73,stop.Low?amber:white);
            var bar=new Rect(x,y+109,right-x,4);
            if (home)
            {
                Line("NEXT LOAD",Join(Phrase("+{0} supplies",Game.Own.DeliveryStores),
                    Phrase(" · {0} people    ",Game.Own.NextRecruits),Minutes(inbound.Remaining)),96,white);
                Paint(bar,steel);
                Block(x,bar.y,bar.width*inbound.CycleProgress,bar.height,amber);
            }
            else
            {
                string incoming=ServiceText(stop);
                if (stop.Road is { State:Freight.Unloading } road && stop.Inbound>0)
                    incoming=Join(Phrase("+{0} · unloading  ",stop.Inbound),Minutes(Mathf.CeilToInt(road.HandlingLeft)));
                else if (stop.Inbound>0 && (stop.Service!=null || stop.Road?.State==Freight.Loading))
                    incoming=Join(Phrase("+{0} · ",stop.Inbound),incoming);
                Line("DELIVERY",incoming,96,white);
                StockBar(bar,stop);
            }
            if (Outpost!=null)
            {
                int inside=Known(Station.Host).held, free=Game.PostVacancies(Game.Own,Station);
                int reserved=Station.Host.Capacity-free-inside;
                Line("SEATS",Join(Phrase("{0} inside",inside),reserved>0?Phrase(" · {0} reserved",reserved):null,
                    Phrase(" · {0} free",free)),127,white);
            }
            else if (Game.Own.Depot!=Station && !StationPending)
                StationButton(new Rect(x,y+115,right-x,24),"Muster here",Action.Base,stop.Id,amber,"Select this FOB and clear the rally point");
            else
                Line("DISPATCH",Join(home?Phrase("Fleet {0}   ·   ",inbound.Fleet):null,
                    Pair(Game.Own.QueueDepth(Station),Game.Own.QueueLimit)," queued"),127,white);
        }

        void StationRow(Rect row,string name,Action action,int id,string help,int cost,int people,
            string note,bool active,Color32 tint,string command=null,Group team=null)
        {
            bool hot=Hitbox(row,action,help,id);
            if (hot || active)
            {
                Paint(row,Fade(raised,hot?.78f:.44f));
                Block(row.x,row.y,3,row.height,amber);
            }
            float right=row.xMax-9, y=row.center.y;
            float end=right-112;
            if (command==null)
            {
                Text(Number(people),right-72,y,16,tint,Type.Heavy,Align.Right);
                Text(Number(cost),right,y,18,tint,Type.Heavy,Align.Right);
            }
            else Text(command,right,y,15,tint,Type.Heavy,Align.Right,spacing:.6f);
            if (team!=null)
            {
                var find=new Rect(right-147,row.y+1,45,row.height-2);
                StationButton(find,"Find",Action.LocateTeam,team.Id,ice,team.Call);
                end=find.x-4;
            }
            float width=end-row.x-10;
            Text(Upper(name),row.x+10,y-(note==null?0:7),16,hot?white:tint,Type.Heavy,spacing:.85f,max:width);
            if (note!=null) Text(note,row.x+10,y+8,13,active?paper:quiet,max:width);
        }

        void StationVehicle(Rect row,Role role,bool fleet=false)
        {
            var unit=Profile.Roster[(int)role];
            queued.TryGetValue((unit,fleet),out var entry);
            var first=entry.first;
            var quote=RecruitQuote(unit,fleet:fleet,ordered:first!=null);
            bool here=quote.source==Station;
            string error=here?quote.result.Error:"Muster here first";
            string note=first==null ? error : first.Left<=0 ? BlockClock(first) :
                Join(Phrase("{0} ordered",entry.count),first.Waiting?" · waiting":" · ",first.Waiting?null:Minutes(first.Seconds));
            string help=error ?? (fleet?"Expand the main convoy. Shortens the next delivery cycle.":
                Join("Dispatch from ",Station.Name,Phrase(" in {0}s · 1 unit slot",Game.Own.DispatchSeconds(role))));
            if (first!=null) help=Join(first.Left<=0?BlockReason(first):help,"  /  Right-click cancels last");
            var action=!here || quote.complete ? Action.Block : fleet?Action.Fleet:Action.Buy;
            StationRow(row,fleet?"Convoy truck":unit.NameFor(Game.Own.Faction),action,unit.OrderId,help,
                quote.price,quote.staff,note,first!=null,quote.result.Shortage?amber:error!=null?quiet:white,quote.complete?"MAX":null);
        }

        void StationTeam(Rect row,Role role)
        {
            var unit=Profile.Roster[(int)role];
            bool requested=Game.PostRequested(Station,role);
            var team=Game.PostGroup(Station,role);
            int cost=Game.Own.UnitCost(role);
            string state=UnlockNote(role,out var next);
            string command=null;
            string help;
            if (next!=null)
            {
                state=Join("Research · ",state);
                help=Join("Open research for ",next.Name);
            }
            else
            {
                state=Game.PostStatus(Station,role);
                int eta=Game.PostEta(Station,role);
                if (eta>0) state=Join(state,"  ",Minutes(eta));
                if (requested) command=team==null?"CANCEL":"STOP";
                help=requested?"End replacements, refund any queued order and recall the team sent here.":
                    Join("Request from ",Station.Parent?.Name??"the supply base"," · 1 unit slot. Replacements cost full price.");
            }
            StationRow(row,unit.Name,Action.PostTeam,(int)role,help,cost,unit.Personnel,state,requested,
                next!=null?quiet:requested?amber:white,command,team);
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
                string cost=Join(Phrase("{0} supplies, ",Game.Own.UnitCost(role)),Phrase("{0} people",unit.Personnel));
                string state=UnlockNote(role,out var next);
                bool locked=next!=null;
                string help=locked?Join("Requires ",next.Name):requested?"Remove this team from the plan":
                    Join(cost," and 1 unit slot. Replacements cost the same.");
                float y=row.center.y, height=Mathf.Min(32,row.height-4);
                Text(unit.Name,row.x+4,y,15,locked?quiet:paper,Type.Heavy,max:84);
                Text(state??cost,row.x+88,y,14,requested?calm:quiet,max:132);
                StationButton(new Rect(row.xMax-84,y-height/2,84,height),locked?"Locked":requested?"Remove":"Add",
                    Action.PostTeam,(int)role,locked?quiet:requested?paper:ice,help);
                Block(row.x,row.yMax-1,row.width,1,steel);
            }
            float end=r.y+80+roles.Length*pitch;
            string bill=watch.Slots==0 ? "No teams requested" :
                Join(Phrase("{0} supplies, ",watch.Cost(Game.Own)),Phrase("{0} people, ",watch.Personnel),
                    watch.Slots==1?"1 slot":Phrase("{0} slots",watch.Slots));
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
            Text("Medic team",x+54,y+144,17,white,Type.Heavy);
            var order=ward.Order;
            string status=ward.Status;
            if (order!=null && !order.Waiting)
                status=order.Left<=0 ? BlockReason(order) : Join(status,"  /  ",Minutes(order.Seconds));
            Text(status,x+54,y+165,14,order?.Left<=0?accent:ward.Requested?ice:quiet,max:r.width-58);
            if (ward.Team!=null)
                StationButton(new Rect(r.xMax-110,y+127,110,29),ward.Team.Call,Action.LocateTeam,ward.Team.Id,ice,"Locate team");
            if (order!=null) Block(x+54,y+176,(r.width-60)*order.Progress,3,calm);
            var b=new Rect(x,y+185,r.width,37);
            StationButton(b,ward.Requested?order!=null?"Cancel and refund":"End automatic cover":"Request medic team",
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
