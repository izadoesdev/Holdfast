using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        // Quantities are reports, not live inventories. A truck's load is not
        // stock at its destination until the simulation unloads it.
        readonly struct SupplyPoint
        {
            public readonly Site Site;
            public readonly Group Group;
            public readonly int Stock, Goal, Inbound, Id, Assigned;
            readonly int rank;
            public readonly SupplyLine Service;
            public bool Valid => Site!=null || Group!=null;
            public bool Truck => Group?.Role==Role.Hauler;
            public bool Low => Site!=null?Siltline.Site.LowSupply(Stock,Goal):AmmoShort(Group) || Siltline.Group.LowSupply(Stock,Goal);
            public bool Paused => Site?.Priority==Urgency.Paused;
            public bool Standby => Group!=null && !Skirmish.NeedsStores(Group);
            // A base's own truck covers its shortage with what it carries or goes to fetch, not while it drives out empty to open the road.
            public bool Covered => Inbound>0 || Service!=null && (!Service.Convoy || Service.Loading && Service.Stage!=SupplyStage.Waiting);
            public int Missing => Stock<0 ? 0 : Mathf.Max(0,(Group?.ReportedShortage ?? Goal-Stock)-Inbound);
            public string Name => Site?.Name??Group?.Call;
            public Vector2 Position => Site?.Position??Group.Position;
            public Action Command => Site!=null?Action.SupplySite:Action.SupplyUnit;
            public bool Same(SupplyPoint p) => Site==p.Site && Group==p.Group;

            public SupplyPoint(Site site,Group group,int id,int stock,int goal,int inbound,SupplyLine service,int assigned=0)
            {
                Site=site; Group=group; Id=id; Stock=stock; Goal=goal; Inbound=inbound; Service=service; Assigned=assigned;
                // Snapshot priority with the report. The separate truck roster is never sorted.
                rank=0;
                if (Truck) return;
                rank=Stock<0 ? 4 : Standby || Missing==0 && Inbound==0 ? 5 :
                    Low && !Covered && !Paused ? 0 :
                    Paused || Service?.Blocked==true ? 1 :
                    !Covered ? 2 : 3;
            }

            // Unserved shortages first. A paused or blocked route still needs attention.
            public static int Compare(SupplyPoint a,SupplyPoint b)
            {
                int order=a.rank.CompareTo(b.rank);
                if (order==0) order=(a.Stock*b.Goal).CompareTo(b.Stock*a.Goal);
                if (order==0) order=((int)a.Command).CompareTo((int)b.Command);
                return order!=0?order:a.Id.CompareTo(b.Id);
            }
        }

        const int Trucks=0,Destinations=2;
        static readonly Comparer<SupplyPoint> stopOrder=Comparer<SupplyPoint>.Create(SupplyPoint.Compare);
        readonly List<SupplyPoint> stops=new(48),fleet=new(12);
        readonly List<SupplyLine> shuttles=new(12);
        readonly List<(BattleOrder order,bool fromRoster)> offers=new(12);
        SupplyPoint destination;
        Group truck;
        Site draftPickup;
        SupplyLine editing,recent;
        bool pickedTruck,hasRoadTruck;
        int routeStep,routePage,available,manual;
        string routeNotice;
        readonly List<(Request request,OrderBatch order)> pendingSupply=new();
        Skirmish supplyGame;
        bool TruckOrderPending => SupplyPending(Request.Recruit) || SupplyPending(Request.Refund);
        Production truckOrder;
        Site truckBase;
        string truckWait;
        (int cost,int staff) truckPrice;
        BattleOrder? TruckPurchase => truckOrder==null && truckBase!=null && truckWait==null ?
            BattleOrder.Recruit(Profile.Roster[(int)Role.Hauler],truckBase,supplyMap:true) : null;
        // A local menu covers the survey. Keep its lens until the player leaves Supply.
        internal bool SupplyOpen => ExpandedMap && layer==MapLayer.Supply && !play.Minimal && play.Root==Panel.Field;
        SupplyLine Operating => editing==null?Game.SupplyFor(truck):null;
        Site Pickup
        {
            get
            {
                var source=Operating?.Source??draftPickup;
                return Game.CanSupplyFrom(source)?source:null;
            }
        }
        bool ChangedTrip => editing==null || editing.Destination!=destination.Site || editing.Target!=destination.Group;
        bool DraftReady => ChangedTrip && destination.Valid && !destination.Paused && draftPickup!=null &&
            (editing!=null ? Game.SupplyFor(truck)==editing :
                (pickedTruck || !destination.Covered) && Game.AvailableTruck(truck,pickedTruck));

        static bool AmmoShort(Group g) => ReportsAmmo(g) && (g.LowAmmo || g.EmptyAmmo);

        static (int stock,int capacity) VisibleSupply(Group g)
        {
            // An order in flight does not invalidate the last stock report.
            var supply=!g.Stats.Human && g.Stats.Cargo==0 ? g.ReportedAmmo : g.ReportedSupply;
            return g.ReportedAt<0 || g.Stats.DirectArmor && !g.Ready ? (-1,supply.capacity) : supply;
        }

        static string StockUnit(Group g,bool ammoIcon=false) =>
            g.Stats.Cargo>0 && g.Role!=Role.Hauler?" cargo":ammoIcon?null:" ammo";

        string UnitStores(Group g)
        {
            var (stock,capacity)=VisibleSupply(g);
            if (stock<0) return "No report yet";
            string ammo=AmmoReadout(g);
            if (ammo!=null && !g.Stats.Human && g.Stats.Cargo==0) return ammo;
            string total=Join(Pair(stock,capacity),StockUnit(g));
            return ammo==null ? total : Join(ammo," · ",total);
        }

        // The visible station or unit card owns one shortcut. A route or unavailable
        // click still inspects if a truck becomes available before the click.
        internal bool DisplayedDispatch { get; private set; }

        (string label,string state,string help) TruckAction(Site site,Group group)
        {
            DisplayedDispatch=false;
            string total=group?.Stats.Human==true?" Shows what they carry and have in store.":
                group!=null && group.Stats.Cargo>0?" Shows what is loaded.":group!=null?" Shows its ammunition.":null;
            if (site?.Priority==Urgency.Paused) return ("Road paused",null,"Open Supply to let trucks drive here again.");
            if (Game.Serving(site,group) is SupplyLine line)
            {
                var report=Report(line.Truck);
                return (line.Truck.Call,report.State,Join("See its trip · ",report.Why,".",total));
            }
            var source=Game.SupplyPickup(site,group);
            if (source==null) return ("No pickup",null,Join("There is no base or depot to load from.",total));
            var driver=Game.SupplyTruck(source,site,group);
            if (driver==null) return (group==null?"No free truck":"Supply",null,Join(Skirmish.NoFreeTruckHelp,total));
            DisplayedDispatch=true;
            var trip=Shipment(site,group,source,driver);
            if (trip.wait!=null)
                return ("Give it a truck",trip.reason,Join("Assign ",driver.Call," now. ",Join(trip.wait,".",total)));
            string task=site==null?" to keep this unit supplied.":Join(" to keep ",site.Name," stocked.");
            return ("Send truck",null,Join("Send ",driver.Call,task,Join(" It loads at ",source.Name,".",total)));
        }

        Color32 PointTint(SupplyPoint p) => p.Stock<0 || p.Paused?muted:p.Truck?white:p.Low?white:p.Site!=null?friendlyMark:paper;
        bool IdleTruck(Group g) => Game.AvailableTruck(g,selected:true);

        // The one next step that clears a truck's wait. The board and the map
        // both offer it; None means the truck is doing its job.
        internal enum TruckFix : byte { None, Send, ResumeRoad, Reassign }

        // What a field truck is doing, in the player's words: a short state,
        // the reason naming the place or group involved, and its cargo.
        // Every view of a truck reads this, so one stage never reads two ways.
        internal readonly struct TruckReport
        {
            public readonly string State, Why;
            public readonly int Cargo, Capacity;
            public readonly bool Waiting;
            public readonly TruckFix Fix;
            public readonly Vector2? NextStop;
            public TruckReport(string state,string why,int cargo,int capacity,bool waiting,TruckFix fix,Vector2? nextStop=null)
            {
                State=state; Why=why; Cargo=cargo; Capacity=capacity; Waiting=waiting; Fix=fix; NextStop=nextStop;
            }
        }

        TruckReport Report(Group g)
        {
            var (cargo,capacity)=g.ReportedSupply;
            var line=Game.SupplyFor(g);
            if (line==null)
            {
                if (IdleTruck(g))
                {
                    if (g.Holding) return new("Held","Holds until you send it",cargo,capacity,true,TruckFix.Send);
                    return new("Free","Ready for a delivery",cargo,capacity,true,TruckFix.Send);
                }
                if (g.Order==Intent.Hold)
                    return new("Hold sent","Waiting for driver",cargo,capacity,true,TruckFix.None);
                if (g.Order==Intent.SupplyWait && g.ActiveOrder)
                    return new("Stopping","Delivery ended",cargo,capacity,true,TruckFix.None);
                return new("On orders","Busy with another order",cargo,capacity,false,TruckFix.None,
                    g.Order==Intent.Move && g.ActiveOrder ? g.Destination : null);
            }
            string to=line.Recipient, from=line.Source?.Name;
            if (line.Done && line.Wait!=SupplyWait.Contact && !line.Blocked)
                return new("Returning",Join("To ",from),cargo,capacity,false,TruckFix.None,line.Bay??line.Source?.Position);
            // Priority changes take effect on the board even with the clock stopped.
            if (line.Destination!=null && !Game.CanSupplyTo(line.Destination))
                return new("Destination lost",Join(to," unavailable"),cargo,capacity,true,TruckFix.Reassign);
            if (line.Destination?.Priority==Urgency.Paused)
                return new("Paused",Join("Road paused to ",to),cargo,capacity,true,TruckFix.ResumeRoad);
            if (line.Wait==SupplyWait.Paused)
                return new("Resuming",Join("Checking route to ",to),cargo,capacity,true,TruckFix.None);
            if (line.Target is { Ready:false } target)
                return new("Waiting",Join(to," · ",target.Activity),cargo,capacity,true,TruckFix.Reassign);
            // The driver can stop before the runner's stock report reaches HQ.
            if (line.Wait==SupplyWait.Stocked && Game.DispatchWait(line.Destination,line.Target,line.Loading)!=SupplyWait.Stocked)
                return new("Waiting",Join("No report yet · ",to),cargo,capacity,true,TruckFix.None);
            if (line.Loading && (line.Wait==SupplyWait.NoStores || line.WaitSite==line.Source || line.Stage==SupplyStage.Loading)
                && !Game.CanSupplyFrom(line.Source))
                return new("Pickup lost",Join(from," unavailable"),cargo,capacity,true,TruckFix.None,
                    line.Wait==SupplyWait.Contact ? line.Bay : null);
            if (line.Wait==SupplyWait.Contact && line.ClearAt>Game.Ticks)
                return new("Waiting",Join("All clear in ",TimeLabel.Seconds(SecondsUntil(line.ClearAt))),
                    cargo,capacity,true,TruckFix.None,line.Bay);
            if (line.Blocked)
                return new(line.Status,Join(line.Why??Join("No route to ",to),line.RetryAt>Game.Ticks ?
                    Join(" · Retry in ",TimeLabel.Seconds(SecondsUntil(line.RetryAt))) : " · Retrying"),cargo,capacity,true,TruckFix.Reassign);
            if (g is { Pending:false, Order:Intent.Supply, Reply:OrderReply.HeldUp } &&
                line.Stage is SupplyStage.Loading or SupplyStage.Delivering)
                return new("Held up",g.Feedback??"Waiting for a clear route",cargo,capacity,true,TruckFix.None,line.Bay);
            // A confirmed assignment can still be waiting for its first dispatch tick.
            if (line.Bay==null && line.Why==null && line.Stage is (SupplyStage.Loading or SupplyStage.Delivering) &&
                Shipment(line.Destination,line.Target,line.Source,g).wait is string wait)
                return new("Waiting",wait,cargo,capacity,true,TruckFix.None);
            TruckReport Describe(string state,string fallback,bool waiting=false,TruckFix fix=TruckFix.None,Vector2? stop=null) =>
                new(state,line.Why??fallback,cargo,capacity,waiting,fix,stop);
            // The simulation names the cause; these words only cover a
            // stage it has not explained yet.
            return line.Stage switch
            {
                SupplyStage.Loading when line.Loading && (line.Bay==null || g.ActiveOrder || g.Reports.IsEmpty || !g.Reports[0].Transferring)
                    => Describe("Pickup",Join("To ",from),stop:line.Bay??line.Source?.Position),
                SupplyStage.Loading => Describe(line.Status,Join("At ",from)),
                SupplyStage.Delivering => Describe(line.Status,Join("To ",to),stop:line.Bay??Skirmish.SupplyHalt(line.Destination,line.Target)),
                SupplyStage.Unloading => Describe(line.Status,Join("At ",to)),
                _ => Describe(line.Status,Join("Waiting for ",to),true,
                    line.Wait==SupplyWait.Stocked ? TruckFix.Reassign : TruckFix.None,line.Bay)
            };
        }

        internal void ReadNetwork(Site only=null)
        {
            stops.Clear();
            fleet.Clear();
            shuttles.Clear();
            available=manual=0;
            hasRoadTruck=Game.Own.SupplyRoot!=null && Game.Sites.Exists(static site => !site.Lost && site.Truck!=null);
            foreach (var g in Units)
            {
                if (!Game.CanHaul(g)) continue;
                var route=Game.SupplyFor(g);
                if (route!=null) shuttles.Add(route);
                else if (Game.AvailableTruck(g)) available++;
                else if (IdleTruck(g)) manual++;
                var (stock,capacity)=VisibleSupply(g);
                fleet.Add(new SupplyPoint(null,g,g.Id,stock,capacity,0,route));
            }
            if (only==null) ReadTruckOrder();
            SupplyLine Serving(Site site,Group group,out int count,out int coming)
            {
                count=0;
                coming=0;
                SupplyLine selected=null;
                foreach (var route in shuttles)
                {
                    if (route.Done || route.Destination!=site || route.Target!=group) continue;
                    count++;
                    if (site!=null && !route.Loading && !Report(route.Truck).Waiting)
                        coming+=Mathf.Max(0,route.Truck.ReportedSupply.stock);
                    if (selected==null || route.Truck==truck) selected=route;
                }
                return selected;
            }
            for (int i=0;i<Game.Sites.Count;i++)
            {
                var site=Game.Sites[i];
                if (only!=null && site!=only || !Game.CanSupplyTo(i)) continue;
                var service=Serving(site,null,out int count,out int coming);
                coming+=site.RunnerCarry;
                int stock=Game.ReportedStores(site);
                // Spare cargo stays aboard once the receiving site is full.
                if (stock>=0) coming=Mathf.Min(coming,Mathf.Max(0,site.Goal-stock));
                var point=new SupplyPoint(site,null,i,stock,site.Goal,coming,service,count);
                stops.Add(point);
            }
            if (only!=null) return;
            foreach (var g in Units)
                if (Game.CanSupplyGroup(g) && !g.Reports.IsEmpty && g.ReportedAt>=0 && g.LostAt<0)
                {
                    var (stock,capacity)=VisibleSupply(g);
                    stops.Add(new SupplyPoint(null,g,g.Id,stock,capacity,0,Serving(null,g,out int count,out _),assigned:count));
                }
            stops.Sort(stopOrder);
        }

        // FOBs dispatch independently. Show the next field truck that can
        // leave, or the first blocked order if every queue is stalled.
        void ReadTruckOrder()
        {
            truckOrder=null;
            truckBase=null;
            truckWait=null;
            int soonest=-1;
            foreach (var job in Game.Own.Queue)
            {
                if (!job.FieldTruck) continue;
                var (seconds,blocked)=Game.Own.DispatchEstimate(job);
                if (truckOrder!=null && (seconds<0 || soonest>=0 && seconds>=soonest)) continue;
                truckOrder=job;
                soonest=seconds;
                truckWait=blocked;
            }
            if (truckOrder!=null)
            {
                truckBase=truckOrder.Source;
                truckWait??=Minutes(soonest);
                if (truckOrder.Waiting) truckWait=Join("Queued · ",truckWait);
                if (truckBase.Lost) truckWait=Join(truckWait," · Refunding");
                else if (truckOrder.BlockReason!=null)
                    truckWait=Join(truckWait," · Refund in ",TimeLabel.Seconds(truckOrder.RefundIn(Game.Ticks)));
                return;
            }
            if (available!=0 || TruckOrderPending) return;
            truckWait=Game.RecruitBill(Game.Own,Profile.Find(Role.Hauler),false,null,out var quote).Error;
            truckBase=quote.source;
            truckPrice=(quote.cost,quote.staff);
        }

        SupplyPoint FindStop(Site site,Group group)
        {
            foreach (var stop in stops)
                if (stop.Site==site && stop.Group==group) return stop;
            return default;
        }

        // Escape cancels the gesture or draft. The existing assignment stays
        // visible, and detaching a truck always requires an explicit click.
        internal bool BackFromSupply()
        {
            if (!SupplyOpen) return false;
            if (dragTruck!=null) { CancelTruckDrag(); return true; }
            if (editing==null) return false;
            InspectTruck(truck);
            routeNotice=null;
            return true;
        }

        void ResetSupply()
        {
            CancelTruckDrag();
            tracking=false;
            destination=default;
            truck=null;
            draftPickup=null;
            editing=null;
            recent=null;
            if (supplyGame!=Game) { pendingSupply.Clear(); supplyGame=null; }
            pickedTruck=false;
            routeStep=Destinations;
            routePage=0;
            routeNotice=null;
        }

        bool NeedsTruck(SupplyPoint stop) => stop.Site!=Game.Sites[0] && !stop.Covered && !stop.Standby && stop.Missing>0;

        SupplyPoint FirstNeed(bool includePaused=false)
        {
            foreach (var stop in stops)
                if (NeedsTruck(stop) && (includePaused || !stop.Paused)) return stop;
            return default;
        }

        SupplyPoint FirstStop()
        {
            foreach (var stop in stops) if (stop.Site!=Game.Sites[0]) return stop;
            return stops.Count==0?default:stops[0];
        }

        void OpenSupply()
        {
            ReadNetwork();
            FitNetwork();
            var need=FirstNeed(includePaused:true);
            if (need.Valid) InspectStop(need);
            else if (Game.CanHaul(play.First)) InspectTruck(play.First);
            else if (stops.Count!=0) InspectStop(FirstStop());
        }

        internal void SuggestDelivery(Site site,Group group)
        {
            InspectStop(FindStop(site,group));
            if (!destination.Valid) return;
            // If the sole field truck is busy, preview the new destination in
            // one step. The original route keeps running until confirmation.
            if (truck==null && manual==0 && !destination.Paused && shuttles.Count==1)
            {
                editing=shuttles[0];
                truck=editing.Truck;
            }
            FitNetwork(true);
        }

        void InspectTruck(Group g)
        {
            if (!Game.CanHaul(g)) { routeNotice="Truck no longer available"; return; }
            recent=null;
            truck=g;
            editing=null;
            var line=Game.SupplyFor(g);
            pickedTruck=line==null;
            if (line!=null)
            {
                destination=FindStop(line.Destination,line.Target);
                draftPickup=null;
                if (!destination.Valid) routeStep=Trucks;
            }
            else if (!destination.Valid && stops.Count>0) InspectStop(FirstStop(),true);
            if (routeStep!=Trucks) { routeStep=Destinations; routePage=0; }
        }

        void InspectStop(SupplyPoint next,bool keepTruck=false)
        {
            if (!next.Valid) { routeNotice="That place can't take supplies"; return; }
            recent=null;
            routeStep=Destinations;
            destination=next;
            // A truck that does not cover the shortage must not stand in the way of one that could.
            if (!keepTruck && next.Service!=null && next.Covered) { InspectTruck(next.Service.Truck); return; }
            if (!keepTruck) { editing=null; truck=null; pickedTruck=false; }
            // Every trip loads at the best FOB or depot for it. The
            // simulation picks again on each trip; this is the first.
            draftPickup=Game.SupplyPickup(next.Site,next.Group);
            if (truck==null) SuggestTruck();
        }

        void SuggestTruck()
        {
            if (!destination.Valid || draftPickup==null) return;
            truck=Game.SupplyTruck(draftPickup,destination.Site,destination.Group);
        }

        // Route changes can overlap a purchase. Keep each guest submission
        // until its own verdict, even while the board is closed.
        bool SupplyAccepted(Request request,Receipt receipt)
        {
            routeNotice=receipt.Error;
            if (!receipt.Pending) return receipt.Ok;
            var pending=(request,receipt.Reply);
            pendingSupply.Add(pending);
            receipt.Reply.Resolved+=answer=>
            {
                if (pendingSupply.Remove(pending) && !answer.Ok) routeNotice=answer.Error;
            };
            supplyGame=Game;
            return false;
        }

        bool SupplyPending(Request request)
        {
            foreach (var pending in pendingSupply)
                if (pending.request==request && pending.order.Pending) return true;
            return false;
        }

        void AssignTruck(BattleOrder order)
        {
            if (!SupplyAccepted(order.Kind,play.Order(order))) return;
            tracking=false;
            routeStep=Destinations;
            routePage=0;
            ReadNetwork();
            var next=FirstNeed(includePaused:true);
            if (!next.Valid) { InspectTruck(order.Unit); return; }
            InspectStop(next);
            recent=Game.SupplyFor(order.Unit);
        }

        // A stock report or another shipment may have covered the shortage
        // since the button was drawn. Explicit Follow and Replace remain valid.
        internal bool CurrentOffer(int id)
        {
            if ((uint)id>=offers.Count) return false;
            var (order,fromRoster)=offers[id];
            return order.CurrentTruck && Game.AvailableTruck(order.Unit,fromRoster) &&
                Game.CurrentDelivery(order.Source,order.Site,order.Target);
        }

        internal void RouteAction(Action action,int id)
        {
            if (action==Action.SupplyView)
            {
                if (id==0) allLabels=!allLabels;
                if (id==1) showCoverage=!showCoverage;
                if (id==2 && truck!=null) tracking=!tracking;
                return;
            }
            if (action is Action.SupplyUnit or Action.SupplySite or Action.SupplyZoom or Action.CancelSupply or Action.EditSupply)
                tracking=false;
            routeNotice=null;
            // Zero addresses the open card. Roster buttons carry the truck
            // id plus one, including when two trucks serve the same site.
            if (id>0 && action==Action.EditSupply)
            {
                var driver=Game.OwnGroups[id-1];
                if (!Game.CanHaul(driver) || Game.SupplyFor(driver)==null)
                { routeNotice="Truck orders changed"; return; }
                tracking=false;
                InspectTruck(driver);
            }
            var line=Operating;
            switch (action)
            {
                case Action.Halt:
                    if (routeStep!=Trucks || truck==null) { routeNotice="Select a truck to hold"; return; }
                    if (!Game.CanHaul(truck)) { routeNotice="Truck no longer available"; return; }
                    SupplyAccepted(Request.Hold,play.Order(new(Request.Hold,truck)));
                    return;
                case Action.SupplyZoom:
                    if (id==0) FitNetwork();
                    else if (id==2) FitNetwork(true);
                    else if (id==3) SetSupplyZoom(supplyWindow.center,1);
                    else SetSupplyZoom(supplyWindow.center,supplyZoom*(id>0?1.6f:.625f));
                    return;
                case Action.SupplyPage: routePage=Mathf.Max(0,routePage+id); return;
                case Action.SupplyStep: routeStep=id; routePage=0; return;
                case Action.SupplyOrder:
                    if (TruckOrderPending) return;
                    if (id==0)
                    {
                        if (TruckPurchase is BattleOrder purchase) SupplyAccepted(Request.Recruit,play.Order(purchase));
                        else routeNotice=truckOrder==null && truckWait!=null ? truckWait : BattleOrder.Stale;
                    }
                    else if (truckOrder?.Ticket!=id) routeNotice=BattleOrder.Stale;
                    else if (SupplyAccepted(Request.Refund,play.Order(new(Request.Refund){Ticket=id})))
                        routeNotice=Join("Refunded · ",OrderCost(truckOrder.Cost,truckOrder.Staff));
                    return;
                case Action.CancelSupply:
                    if (BackFromSupply()) return;
                    var detach=line?.Truck.SupplyTicket==id ? line : recent;
                    if (detach?.Truck.SupplyTicket!=id || Game.SupplyFor(detach.Truck)!=detach)
                    { routeNotice="Truck orders changed"; return; }
                    if (!SupplyAccepted(Request.Detach,play.Order(new(Request.Detach,detach.Truck)))) return;
                    if (detach==line) { truck=null; pickedTruck=false; }
                    recent=null;
                    routeNotice="The truck is free. Its load stays on board.";
                    return;
                case Action.EditSupply:
                    editing=line;
                    routeStep=Destinations;
                    routePage=0;
                    return;
                case Action.SendSupply:
                    // Use exactly the truck, pickup and destination on the
                    // button, even if the list has since changed order.
                    if (!CurrentOffer(id))
                    { routeNotice="The delivery has changed. Have another look."; return; }
                    AssignTruck(offers[id].order);
                    return;
                case Action.QuickSupply:
                    // Selecting a map point only previews a line. Replacing an
                    // old line always takes an explicit second action.
                    if (!DraftReady)
                    { routeNotice="Choose an available truck"; return; }
                    AssignTruck(new(Request.Assign,truck){Source=draftPickup,Site=destination.Site,Target=destination.Group});
                    return;
                case Action.SupplyUnit:
                    if (Game.OwnGroups[id].Role==Role.Hauler) { routeStep=Trucks; InspectTruck(Game.OwnGroups[id]); }
                    else InspectStop(FindStop(null,Game.OwnGroups[id]),editing!=null || pickedTruck);
                    break;
                case Action.SupplySite:
                    InspectStop(FindStop(Game.Sites[id],null),editing!=null || pickedTruck);
                    break;
            }
            if (destination.Valid) FitNetwork(true,onlyIfOutside:true);
        }

        void RefreshRoute()
        {
            ReadNetwork();
            var line=Game.SupplyFor(truck);
            if (recent!=null && Game.SupplyFor(recent.Truck)!=recent) recent=null;
            // Keep the inspected truck when Hold ends its route, including after a host reply.
            if (routeStep==Trucks && line==null && truck?.Order==Intent.Hold)
            {
                pickedTruck=true;
                editing=null;
            }
            if (truck!=null && (!Game.CanHaul(truck) || editing!=null && line==null))
            {
                routeNotice=Join(truck.Call,editing!=null && line==null?" · Delivery ended":" unavailable");
                truck=null;
                pickedTruck=false;
                tracking=false;
                editing=null;
            }
            else if (line!=null && editing!=null && line!=editing) InspectTruck(truck);
            // A recipient can temporarily drop off the list. Keep the truck
            // and its Detach and Reroute controls while the job still exists.
            if (truck!=null && line!=null && editing==null && !destination.Valid)
                destination=FindStop(line.Destination,line.Target);
            else if (destination.Valid)
            {
                destination=FindStop(destination.Site,destination.Group);
                if (!destination.Valid)
                {
                    if (truck!=null && line!=null) InspectTruck(truck);
                    else ResetSupply();
                    routeNotice="Destination no longer available";
                }
            }
            // A suggestion is not a reservation. If it received another order
            // while the map was open, offer the next available truck instead.
            if (truck!=null && editing==null && (line!=null ?
                destination.Valid && (line.Destination!=destination.Site || line.Target!=destination.Group) :
                !pickedTruck && !Game.AvailableTruck(truck)))
            {
                truck=null;
                pickedTruck=false;
                tracking=false;
            }
            // Stay with a delivery when another truck takes it over.
            if (truck==null && destination.Service!=null) InspectTruck(destination.Service.Truck);
            if (Operating!=null) { draftPickup=null; pickedTruck=false; }
            else if (destination.Valid)
                draftPickup=Game.SupplyPickup(destination.Site,destination.Group);
            if (truck==null) SuggestTruck();
            if (truck==null) tracking=false;
        }

        // Site and truck amounts already sit beside the ammunition symbol.
        string StockText(SupplyPoint stop)
        {
            if (stop.Stock<0) return "No report";
            return stop.Stock>stop.Goal || stop.Site==Game.Sites[0]?Number(stop.Stock):Pair(stop.Stock,stop.Goal);
        }

        void AmmoLabel(string value,float x,float y,float width,Color32 tint)
        {
            Sign("ammo",new Vector2(x+8,y),Signs.Small,tint);
            Text(value,x+20,y,Letters.Body,tint,Type.Heavy,max:width-20);
        }

        string NextLoadText => Join(OrderCost(Game.Own.NextSupplies,Game.Own.NextRecruits),Phrase(" · {0} ammo",Game.Own.NextAmmo));

        void NextLoad(float x,float y,float right)
        {
            var force=Game.Own;
            void Part(string sign,int count)
            {
                string amount=Dense ? Number(count) : Phrase("+{0}",count);
                Sign(sign,new Vector2(x+8,y),Signs.Small,paper);
                Text(amount,x+19,y,Letters.Body,paper,Type.Heavy);
                x+=24+Length(amount,Letters.Body,Type.Heavy);
            }
            Part("box",force.NextSupplies);
            Part("ammo",force.NextAmmo);
            if (force.NextRecruits>0) Part("people",force.NextRecruits);
            Debug.Assert(x-5<=right);
        }

        string TruckSummary(Group g)
        {
            var report=Report(g);
            if (report.Waiting && Game.SupplyFor(g)!=null) return Join(g.Call," · ",report.Why);
            return Join(g.Call," · ",report.State,report.Cargo<0?null:Phrase(" · {0} ammo",report.Cargo));
        }

        string FleetSummary() => fleet.Count==0?"No supply trucks":
            Join(Phrase("Trucks · {0} free",available),Phrase(" · {0} manual",manual),Phrase(" · {0} busy",fleet.Count-available-manual));

        string ServiceText(SupplyPoint p,bool includeRunner=true)
        {
            if (p.Truck) return Report(p.Group).Why;
            if (p.Service!=null) return Join(TruckSummary(p.Service.Truck),
                p.Assigned>1?Phrase(" +{0} more",p.Assigned-1):null);
            if (includeRunner && p.Site!=null && RunnerStatus(p.Site) is string trip)
                return p.Paused?Join("Road paused · ",trip):trip;
            if (p.Paused) return p.Inbound>0?Phrase("Road paused · {0} inbound",p.Inbound):"Road paused";
            if (p.Inbound>0) return Phrase("{0} inbound",p.Inbound);
            if (p.Stock<0) return "No report yet";
            if (p.Site==Game.Sites[0]) return DeliveryTiming.hold ?? Join("Next HQ delivery in ",TimeLabel.Seconds(Game.Inbound.Remaining));
            if (AmmoShort(p.Group)) return p.Group.EmptyAmmo?"Out of ammo":"Low ammo";
            if (p.Missing==0) return "Full";
            return Phrase("Needs {0} ammo",p.Missing);
        }

        string PriorityHelp(SupplyPoint stop)
        {
            const string help="Pausing stops new trips. Trucks already on the way still arrive.";
            if (stop.Service is { Convoy:false } || !hasRoadTruck || stop.Site.Parent==null) return help;
            return Join("Trucks come here by themselves from ",stop.Site.Parent.Name,". ",help);
        }

        void StockBar(Rect r,SupplyPoint stop) => StockBar(r,stop.Stock,stop.Goal,PointTint(stop),stop.Inbound);

        void StockBar(Rect r,int stock,int goal,Color32 tint,int inbound=0)
        {
            Paint(r,steel);
            if (stock<0 || goal<=0) return;
            float width=r.width*Mathf.Min(1,(float)stock/goal);
            if (width>0) Block(r.x,r.y,width,r.height,tint);
            float extra=Mathf.Min(r.width-width,r.width*inbound/goal);
            if (extra>1) Block(r.x+width+1,r.y,extra-1,r.height,paper);
        }

        void SupplyArt(SupplyPoint stop,Vector2 center,float size)
        {
            if (stop.Site?.Plan.Ring==true)
            {
                Plate(new Rect(center.x-size*.5f,center.y-size*.5f,size,size),tileFace,tileRim);
                RingPortrait(center,size);
            }
            else if (stop.Group?.Stats.Human==true) UnitSign(stop.Group.Stats,center,Signs.Large,friendlyMark);
            else Portrait(stop.Site!=null?stop.Site.Plan.Picture:Picture(stop.Group.Stats),
                center.x-size*.5f,center.y-size*.5f,size,stop.Group?.Equipment);
        }

        readonly struct SupplyChoice
        {
            public readonly string Label,Help,Short;
            public readonly Action Command;
            public readonly int Id;
            public SupplyChoice(string label,Action command,int id=0,string help=null,string compact=null)
            {
                Label=label; Command=command; Id=id; Help=help; Short=compact;
            }
        }

        SupplyChoice SendChoice(SupplyPoint stop,Site source,Group driver,bool fromRoster,out string wait)
        {
            var order=new BattleOrder(Request.Assign,driver,flag:true){Source=source,Site=stop.Site,Target=stop.Group};
            offers.Add((order,fromRoster));
            wait=Shipment(stop.Site,stop.Group,source,driver).wait;
            if (wait!=null)
                return new(fromRoster?Join("Drive for ",stop.Name):Join("Assign ",driver.Call),Action.SendSupply,offers.Count-1,
                    Join(driver.Holding?"End hold · ":null,driver.Call,Join(" to ",stop.Name," · ",wait)),"Assign");
            string label=fromRoster?Join("Send to ",stop.Name):Join("Send ",driver.Call);
            return new(label,Action.SendSupply,offers.Count-1,
                Join(driver.Order==Intent.Hold?"End hold and send ":"Send ",driver.Call,Join(" from ",source.Name," to ",stop.Name)),"Send");
        }

        SupplyChoice TruckChoice(Group driver,TruckReport report,bool selected)
        {
            int id=selected?0:driver.Id+1;
            switch (report.Fix)
            {
                case TruckFix.ResumeRoad:
                    var site=Game.SupplyFor(driver)?.Destination;
                    return site?.Priority==Urgency.Paused?new("Resume road",Action.Route,Game.Sites.IndexOf(site),compact:"Resume"):default;
                case TruckFix.Reassign: return new("Reroute",Action.EditSupply,id,"Plan another trip. This one goes on until you confirm");
                case TruckFix.Send:
                    var need=destination.Valid && !destination.Paused && NeedsTruck(destination) ? destination : FirstNeed();
                    if (need.Valid && Game.SupplyPickup(need.Site,need.Group) is Site source)
                        return SendChoice(need,source,driver,true,out _);
                    break;
            }
            return default;
        }

        const string NoPickup="There is no other base or depot to load from";
        SupplyChoice StopChoice(SupplyPoint stop,bool selected,out string detail)
        {
            detail=ServiceText(stop);
            if (stop.Paused && (selected || stop.Missing>0))
                return new("Resume road",Action.Route,stop.Id,compact:"Resume");
            if (selected && Operating!=null) return TruckChoice(truck,Report(truck),true);
            if (selected && pickedTruck && DraftReady)
            {
                string wait=Draft.wait;
                return new(Join(wait==null?"Send ":"Assign ",truck.Call),Action.QuickSupply,help:wait);
            }
            if (!NeedsTruck(stop))
            {
                if (!selected && stop.Service!=null && stop.Missing>0)
                    return TruckChoice(stop.Service.Truck,Report(stop.Service.Truck),false);
                return default;
            }
            var source=selected?draftPickup:Game.SupplyPickup(stop.Site,stop.Group);
            if (source==null) { detail=NoPickup; return default; }
            var driver=selected?truck:Game.SupplyTruck(source,stop.Site,stop.Group);
            if (driver!=null)
            {
                if (!IdleTruck(driver)) { detail=Report(driver).Why; return new("Choose truck",Action.SupplyStep,Trucks,compact:"Trucks"); }
                var choice=SendChoice(stop,source,driver,false,out var wait);
                if (selected) detail=TruckSummary(driver);
                else detail=wait??detail;
                return choice;
            }
            detail=NoFreeTruck;
            return selected && manual>0 ? new("Choose truck",Action.SupplyStep,Trucks) : default;
        }

        string NoFreeTruck => manual>0 ? "Choose a truck to send" : TruckOrderPending ? WaitingForHost :
            truckOrder!=null ? Join("Truck · ",truckWait) : truckWait??(fleet.Count==0?"No trucks yet":"All trucks busy");

        string PeopleCount(int count) => count==1 ? "1 person" : Phrase("{0} people",count);

        string OrderCost(int cost,int staff) => staff==0 ? Phrase("{0} supplies",cost) : Join(Phrase("{0} supplies · ",cost),PeopleCount(staff));

        void SupplyButton(Rect r,SupplyChoice choice,bool primary)
        {
            float width=r.width-(primary?56:10);
            string label=choice.Short!=null && Length(choice.Label,Letters.Body,Type.Heavy)>width ?
                choice.Short : choice.Label;
            if (!primary)
            {
                StationButton(r,label,choice.Command,choice.Id,paper,choice.Help??choice.Label);
                return;
            }
            bool hot=Hitbox(r,choice.Command,choice.Help??choice.Label,choice.Id);
            Paint(r,hot?white:paper);
            Sign("route",new Vector2(r.x+20,r.center.y),Signs.Middle,ink);
            Text(label,r.center.x+9,r.center.y,Letters.Body,ink,Type.Heavy,Align.Center,max:width);
        }

        string CargoText(TruckReport report) => report.Cargo<0?"No report":Pair(report.Cargo,report.Capacity);

        string TruckTrip(SupplyLine line,TruckReport report) =>
            line==null || report.Why.Contains(line.Recipient) ? report.State :
                Join(report.State,line.Stage==SupplyStage.Loading?" for ":" · ",line.Recipient);

        void TruckOrderRow(Rect r)
        {
            if (TruckOrderPending)
            {
                Text(SupplyPending(Request.Recruit)?"Truck order sent to host":"Cancellation sent to host",
                    r.center.x,r.center.y,Letters.Body,white,Type.Heavy,Align.Center,max:r.width-10);
                return;
            }
            if (truckOrder==null)
            {
                string hint=truckBase==null ? truckWait : Join(truckBase.Name," · ",OrderCost(truckPrice.cost,truckPrice.staff),
                    truckWait==null ? null : Join(" · ",truckWait));
                if (truckWait==null)
                {
                    bool hot=Hitbox(r,Action.SupplyOrder,hint);
                    ControlFace(r,hot);
                    Text("Order truck",r.x+Gap,r.center.y,Letters.Body,hot?white:paper,Type.Heavy);
                    OrderPrice(r.xMax-132,r.center.y,Number(truckPrice.cost),truckPrice.staff,MissingResource.None,r.xMax-Gap);
                }
                else
                {
                    var label=Join("Truck · ",truckWait);
                    StationButton(r,Length(label,Letters.Body,Type.Heavy)<=r.width-10?label:"Order truck",Action.SupplyOrder,0,muted,hint);
                }
                return;
            }
            float width=r.width*.32f;
            bool blocked=truckOrder.BlockReason!=null && !truckBase.Lost;
            string detail=blocked ? truckWait : Join(truckWait," · ",truckBase.Name);
            string status=blocked ? BlockReason(truckOrder) : truckWait;
            var row=new Rect(r.x,r.y,r.width-width,r.height);
            Hitbox(row,Action.Block,Join(truckOrder.Name," · ",truckBase.Name,Join(" · ",status)));
            Text(detail,r.x+4,r.center.y-2,Letters.Body,blocked?white:paper,Type.Heavy,max:row.width-14);
            Block(r.x+4,r.yMax-5,row.width-14,3,steel);
            float progress=blocked ? truckOrder.RefundIn(Game.Ticks)/(float)Production.RefundSeconds : truckOrder.Progress;
            Block(r.x+4,r.yMax-5,(row.width-14)*progress,3,blocked?white:white);
            string help=RefundHint(truckOrder);
            StationButton(new Rect(r.xMax-width,r.y,width,r.height),"Cancel",Action.SupplyOrder,truckOrder.Ticket,white,help);
        }

        void DeliveryReceipt(SupplyLine line)
        {
            var driver=line.Truck;
            var report=Report(driver);
            float wide=Points(460,300);
            var r=new Rect(card.width>0?card.x:(w-wide)*.5f,(card.width>0?card.y:h-78)-112,wide,104);
            Plate(r,smoke,rim);
            reserved.Add(r);
            Portrait(Picture(driver.Stats),r.x+10,r.y+3,70,driver.Equipment);
            Sign("ack",new Vector2(r.x+93,r.y+21),Signs.Small,friendlyMark);
            Text(Join(driver.Call," assigned"),r.x+110,r.y+21,Letters.Body,white,Type.Heavy,max:237);
            if (report.NextStop is Vector2 next)
                Text(Metres(Vector2.Distance(driver.Position,next)),r.xMax-14,r.y+21,Letters.Body,muted,Type.Book,Align.Right);
            AmmoLabel(CargoText(report),r.x+85,r.y+49,150,paper);
            if (line.Source!=null) Text(Join("Refill at ",line.Source.Name),r.x+241,r.y+49,Letters.Body,paper,Type.Heavy,max:r.width-255);
            Block(r.x+14,r.y+70,r.width-28,Hairline,fieldRule);
            Sign(report.Waiting?"pause":"route",new Vector2(r.x+23,r.y+86),Signs.Small,report.Waiting?white:paper);
            Text(Join(TruckTrip(line,report)," · ",report.Why),r.x+40,r.y+86,Letters.Body,report.Waiting?white:paper,Type.Heavy,max:r.width-52);
        }

        void RoutePanel(Rect r)
        {
            RefreshRoute();
            offers.Clear();
            float x=r.x,y=r.y,width=r.width;
            bool compact=Dense;
            float split=width*(compact?.34f:.43f),bar=width*.105f;
            Block(x,y+bar-Hairline,width,Hairline,fieldRule);
            LineTab(new Rect(x,y,split,bar),compact?"Stops":"Destinations",Action.SupplyStep,Destinations,routeStep==Destinations);
            LineTab(new Rect(x+split,y,width-split,bar),Phrase("Trucks · {0} free",available),
                Action.SupplyStep,Trucks,routeStep==Trucks,FleetSummary());
            y+=bar+5;

            bool roster=routeStep==Trucks;
            if (roster?truck!=null:destination.Valid)
            {
                var line=Operating;
                var report=truck!=null?Report(truck):default;
                string detail=null;
                SupplyChoice next=default;
                if (editing==null)
                    next=roster?TruckChoice(truck,report,true):StopChoice(destination,true,out detail);
                var head=new Rect(x,y,width,width*.30f);
                SelectionCard(head,roster,detail,line,report);
                y=head.yMax+4;

                if (editing!=null)
                {
                    float cancel=width*.27f;
                    StationButton(new Rect(x,y,cancel,bar),"Keep",Action.CancelSupply,0,paper,"Keep the trip as it is");
                    var replace=new Rect(x+cancel+4,y,width-cancel-4,bar);
                    if (DraftReady) SupplyButton(replace,new("Use the new trip",Action.QuickSupply,help:Draft.wait),true);
                    else if (destination.Paused) StationButton(replace,"Resume road",Action.Route,destination.Id,paper);
                    else if (routeStep!=Destinations) StationButton(replace,"Choose destination",Action.SupplyStep,Destinations,paper);
                    else Text(draftPickup==null?"No base or depot to load from":"Choose where it should go",
                        replace.center.x,replace.center.y,Letters.Body,paper,Type.Heavy,Align.Center,max:replace.width-8);
                    y+=bar+4;
                }
                else if (next.Label!=null)
                {
                    SupplyButton(new Rect(x,y,width,bar+4),next,true);
                    y+=bar+8;
                }
                else if (!roster && destination.Site==Game.Sites[0] && line==null)
                {
                    var inbound=Game.Inbound;
                    string clock=DeliveryTiming.clock;
                    NextLoad(x+5,y+14,r.xMax-5-Gap-Length(clock,Letters.Body,Type.Book));
                    Text(clock,r.xMax-5,y+14,Letters.Body,white,Type.Book,Align.Right);
                    Block(x+5,y+29,width-10,3,steel);
                    Block(x+5,y+29,(width-10)*inbound.CycleProgress,3,white);
                    y+=39;
                }

                if (line!=null)
                {
                    bool reroute=next.Command!=Action.EditSupply;
                    float cell=width/(reroute?3:2);
                    float left=x;
                    void Control(string label,Action command,Color32 tint,int id=0,string help=null)
                    {
                        var b=new Rect(left,y,cell,bar);
                        bool over=Hitbox(b,command,help,id);
                        if (over) Paint(b,raised);
                        if (left>x) Block(left,y+7,1,bar-14,steel);
                        Text(label,b.center.x,b.center.y,Letters.Body,over?white:tint,Type.Heavy,Align.Center,max:cell-8);
                        left+=cell;
                    }
                    Control(tracking?"Tracking":"Track",Action.SupplyView,tracking?white:paper,2);
                    if (reroute) Control("Reroute",Action.EditSupply,paper);
                    Control("Detach",Action.CancelSupply,white,line.Truck.SupplyTicket,"Stop the deliveries. The load stays on the truck");
                    y+=bar+4;
                }
                if (destination.Valid)
                    y=DeliveryOptions(new Rect(x,y,width,bar),next,roster);
                if (recent!=null && !roster)
                {
                    float size=Mathf.Max(width*.24f,Length("Detach",Letters.Body,Type.Heavy)+12);
                    string trip=Join(recent.Truck.Call," assigned to ",recent.Recipient);
                    if (Length(trip,Letters.Body,Type.Heavy)>width-size-12) trip=recent.Truck.Call;
                    Text(trip,x+5,y+bar*.5f,Letters.Body,friendlyMark,Type.Heavy,max:width-size-12);
                    StationButton(new Rect(r.xMax-size,y,size,bar),"Detach",Action.CancelSupply,recent.Truck.SupplyTicket,muted,"Stop the delivery you just started");
                    y+=bar+4;
                }
            }

            void Notice(string text)
            {
                float pitch=Mathf.Max(23,Tall(Letters.Body)+4);
                Text(text,x+4,y+pitch*.5f,Letters.Body,white,Type.Heavy,max:width-8);
                y+=pitch;
            }
            if (routeNotice!=null) Notice(routeNotice);
            if (SupplyPending(Request.Assign) || SupplyPending(Request.Detach)) Notice("Order sent to host");
            float bottom=r.yMax-44;
            if (TruckOrderPending || truckOrder!=null || available==0 && editing==null)
            {
                TruckOrderRow(new Rect(x,bottom-bar,width,bar));
                bottom-=bar+5;
            }
            StockList(new Rect(x,y,width,bottom-y));
            PinButton(r);
        }

        void SelectionCard(Rect r,bool roster,string detail,SupplyLine line,in TruckReport report)
        {
            var stop=destination;
            bool compact=4*Tall(Letters.Body)+Gap>r.height;
            float art=r.width*.205f,left=r.x+art+9,space=r.xMax-left-8;
            float step=compact?(r.height-Gap)/3:r.height*.21f;
            Paint(r,slate);
            bool focus=Hitbox(r,Action.SupplyZoom,null,2);
            if (focus) hint=Join(roster?TruckHint(truck,report):SupplyHint(stop)," · Show the whole trip");
            if (focus) Border(r,paper);
            Block(r.x,r.y,3,r.height,roster?white:PointTint(stop));
            if (roster)
            {
                var portrait=new Rect(r.x+4,r.center.y-art*.5f,art,art);
                Portrait(Picture(truck.Stats),portrait.x,portrait.y,art,truck.Equipment);
                Hitbox(portrait,Action.SupplyUnit,Join(Shortcut(Action.Halt)," to hold this truck · Drag it to a place to plan a trip"),truck.Id);
            }
            else SupplyArt(stop,new Vector2(r.x+4+art*.5f,r.center.y),art);
            float y=r.y+(compact?step*.5f+2:step);
            Text(roster?truck.Call:editing==null?stop.Name:Join("Preview · ",stop.Name),left,y,editing==null?Letters.Head:Letters.Body,white,Type.Heavy,max:space-28);
            Sign("locate",new Vector2(r.xMax-18,y),Signs.Small,focus?white:muted);
            y+=step;
            if (roster)
            {
                AmmoLabel(CargoText(report),left,y,space,white);
                Text(compact?report.State:TruckTrip(line,report),left,y+step,Letters.Body,paper,Type.Heavy,max:space);
                if (!compact) Text(report.Why,left,y+step*2,Letters.Body,report.Waiting?white:muted,max:space);
                return;
            }
            string quantity=StockText(stop);
            if (stop.Stock>=0 && stop.Group!=null && StockUnit(stop.Group,ammoIcon:true) is string unit)
                quantity=Join(quantity,unit);
            int stamp=stop.Site!=null?stop.Site.ReportedAt:stop.Group.ReportedAt;
            bool remote=stop.Site!=Game.Sites[0] && stamp>=0 && stop.Stock>=0;
            string age=!remote?null:ReportAge(stamp)==0?(compact?"Now":"Just now"):
                Join(TimeLabel.Seconds(ReportAge(stamp)),compact?null:" ago");
            float amount=Length(quantity,Letters.Body,Type.Heavy)+20;
            if (amount+Gap+Length(age,Letters.Body)>space) age=null;
            AmmoLabel(quantity,left,y,space,PointTint(stop));
            if (age!=null) Text(age,r.xMax-8,y,Letters.Body,muted,align:Align.Right);
            string note=null;
            if (editing!=null)
            {
                detail=Join(truck.Call,"  ·  Still drives for ",editing.Recipient);
                note=DraftReady?Draft.wait??Join("Refill at ",draftPickup.Name):"Choose a new destination";
            }
            else if (line!=null)
            {
                detail=Join(truck.Call," · ",TruckCaption(report));
                note=report.Why;
            }
            else if (DraftReady)
            {
                var draft=Draft;
                note=draft.wait ?? (truck.Holding ? report.Why : ShipmentEstimate(draft.load));
            }
            if (note==null && stop.Group!=null) note=AmmoReadout(stop.Group);
            if (compact && Length(detail,Letters.Body,Type.Heavy)>space)
                detail=line!=null?truck.Call:note;
            Text(detail,left,y+step,Letters.Body,paper,Type.Heavy,max:space);
            if (!compact) Text(note,left,y+step*2,Letters.Body,line!=null && report.Waiting?white:muted,max:space);
            StockBar(new Rect(r.x+8,r.yMax-6,r.width-16,3),stop);
        }

        // Secondary controls for the selection, one row of equal buttons.
        float DeliveryOptions(Rect r,SupplyChoice next,bool roster)
        {
            bool road=destination.Site!=null && destination.Site!=Game.Sites[0] && next.Command!=Action.Route &&
                !(editing!=null && destination.Paused);
            bool track=truck!=null && Operating==null;
            bool send=!roster && editing==null && DraftReady && next.Label==null;
            int count=(road?1:0)+(track?1:0)+(send?1:0);
            if (count==0) return r.y;
            float cell=r.width/count,x=r.x;
            if (road)
            {
                StationButton(new Rect(x,r.y,cell-3,r.height),destination.Paused?"Resume road":"Pause road",Action.Route,destination.Id,paper,PriorityHelp(destination));
                x+=cell;
            }
            if (track)
            {
                StationButton(new Rect(x,r.y,cell-3,r.height),tracking?"Tracking":"Track",Action.SupplyView,2,tracking?white:paper);
                x+=cell;
            }
            if (send) StationButton(new Rect(x,r.y,cell,r.height),destination.Group!=null?"Follow":"Assign",Action.QuickSupply,0,paper,
                Draft.wait??Join("Send ",truck.Call," to ",destination.Name));
            return r.yMax+5;
        }

        // Only reported stock goes into a draft. The quoted load and the
        // map arrow must agree even when a pickup cannot supply a full round.
        (Vector2? next,int load,string wait,string reason) Draft => Shipment(destination.Site,destination.Group,draftPickup,truck);

        (Vector2? next,int load,string wait,string reason) Shipment(Site site,Group target,Site source,Group driver)
        {
            var (stock,capacity)=driver.ReportedSupply;
            if (stock<0) return (null,0,"Nobody has said yet what is loaded","No report");
            int minimum=Skirmish.MinimumLoad(target);
            bool pickup=Game.PickupFirst(stock,capacity,driver.Position,source,target);
            if (pickup && stock>=minimum && (Game.ReportedSurplus(source)==0 || Game.Contested(source)))
                pickup=false;
            if (Game.DispatchWait(site,target,pickup)!=SupplyWait.None)
                return target!=null && Profile.Battery(target.Role) ?
                    (null,0,"The truck waits until the crew has fired something","On report") :
                    (null,0,"The truck waits until ammunition runs low","Stocked");
            var anchor=Skirmish.SupplyHalt(site,target);
            if (Game.ContactAtStop(site,target,pickup?source:null,anchor,out var danger))
                return (null,0,Join("Contact near ",danger?.Name??target?.Call),"Contact");
            if (!pickup) return (anchor,stock,null,null);
            if (Game.ReportedStores(source)<0) return (null,0,"The base hasn't said yet what it has","No report");
            int load=Mathf.Min(capacity,stock+Game.ReportedSurplus(source));
            return load<minimum ? (null,0,"The base has no ammunition to load yet","Nothing to load") : (source.Position,load,null,null);
        }

        string ShipmentEstimate(int load)
        {
            if (destination.Standby) return "Loads now and drives when it is needed";
            if (destination.Stock<0) return "No report yet";
            if (destination.Missing==0) return "What is on its way is enough";
            int needed=destination.Missing;
            if (load>=needed) return Phrase("One trip · {0} ammo",needed);
            return Join(Phrase("Load {0} ammo",load),Phrase(" · {0} needed",needed));
        }

        void StockList(Rect r)
        {
            var list=routeStep==Destinations?stops:fleet;
            // The expanded selection already occupies the first row. Exclude
            // it from both the visible rows and the page count.
            int skip=-1;
            for (int i=0;i<list.Count;i++)
                    if (routeStep==Trucks?list[i].Group==truck:list[i].Same(destination)) { skip=i; break; }
            int count=list.Count-(skip<0?0:1);
            if (count==0)
            {
                if (list.Count==0)
                    Text(routeStep==Trucks?"No supply trucks yet":"Waiting for reports",
                        r.center.x,r.y+24,Letters.Body,muted,Type.Heavy,Align.Center,max:r.width-8);
                return;
            }
            float height=r.width*(routeStep==Trucks?.219f:.155f),pager=r.width*.11f;
            bool paging=count*height>r.height;
            float space=r.height-(paging?pager:0);
            int rows=Mathf.Max(1,Mathf.FloorToInt(space/height));
            int pages=(count+rows-1)/rows;
            routePage=Mathf.Min(routePage,pages-1);
            float pitch=Mathf.Min(height*1.14f,space/Mathf.Min(count,rows));
            for (int i=0;i<rows && i+rows*routePage<count;i++)
            {
                int index=i+rows*routePage;
                if (skip>=0 && index>=skip) index++;
                StockRow(new Rect(r.x,r.y+i*pitch,r.width,pitch-1),list[index]);
            }
            if (pages<=1) return;
            float button=Mathf.Max(r.width*.29f,Length("Previous",Letters.Body,Type.Heavy)+12);
            Code(Pair(routePage+1,pages),r.center.x,r.yMax-pager*.5f,muted,Letters.Body,Align.Center);
            if (routePage>0) StationButton(new Rect(r.x,r.yMax-pager,button,pager-2),"Previous",Action.SupplyPage,-1,paper);
            if (routePage+1<pages) StationButton(new Rect(r.xMax-button,r.yMax-pager,button,pager-2),"Next",Action.SupplyPage,1,paper);
        }

        void StockRow(Rect r,SupplyPoint stop)
        {
            var report=stop.Truck?Report(stop.Group):default;
            SupplyChoice next=default;
            string detail;
            if (stop.Truck)
            {
                detail=TruckTrip(stop.Service,report);
                if (editing==null) next=TruckChoice(stop.Group,report,false);
            }
            else if (editing!=null) detail=ServiceText(stop);
            else next=StopChoice(stop,false,out detail);

            float button=next.Label==null?0:Mathf.Clamp(Length(next.Label,Letters.Body,Type.Heavy)+18,r.width*.24f,r.width*.41f);
            var inspect=new Rect(r.x,r.y,r.width-button,r.height);
            bool hot=Hitbox(inspect,stop.Command,null,stop.Id);
            if (hot) hint=SupplyHint(stop);
            if (hot) Paint(r,raised);
            float art=Mathf.Min(r.width*.14f,r.height-3),x=r.x+art+7;
            float textWidth=inspect.xMax-x-6;
            bool compact=Tall(Letters.Body)>18;
            float y=compact?r.center.y-2:r.center.y-(stop.Truck?18:10);
            bool quietStop=!stop.Truck && stop.Stock>=stop.Goal && stop.Missing==0 && routeStep==Destinations;
            string stock=StockText(stop);
            bool ammo=stop.Truck || stop.Site!=null;
            float amount=Length(stock,Letters.Body,Type.Heavy)+(ammo?20:0);
            // The name identifies the click target. Keep the capacity in the
            // expanded card and hover if it would displace the call sign.
            float nameWidth=Length(stop.Name,Letters.Body,Type.Heavy);
            if (nameWidth+amount+Gap>textWidth && stop.Stock>=0)
            {
                stock=Number(stop.Stock);
                amount=Length(stock,Letters.Body,Type.Heavy)+(ammo?20:0);
            }
            if (nameWidth+amount+Gap>textWidth)
            {
                textWidth+=art;
                x-=art;
            }
            else SupplyArt(stop,new Vector2(r.x+art*.5f+4,r.center.y),art);
            Text(stop.Name,x,y,Letters.Body,quietStop?paper:white,Type.Heavy,max:textWidth-amount-5);
            var color=quietStop?muted:PointTint(stop);
            if (ammo) AmmoLabel(stock,inspect.xMax-6-amount,y,amount,color);
            else Text(stock,inspect.xMax-6,y,Letters.Body,color,Type.Heavy,Align.Right);
            if (!compact) Text(detail,x,y+18,Letters.Body,stop.Low && !stop.Covered && !stop.Truck && !quietStop?white:muted,max:textWidth);
            if (!compact && stop.Truck)
                Text(report.Why,x,y+36,Letters.Body,report.Waiting?paper:muted,max:r.xMax-x-6);
            if (!quietStop) StockBar(new Rect(x,r.yMax-3,r.xMax-x-6,2),stop);
            if (button>0)
            {
                float height=Mathf.Min(r.width*.107f,r.height-10);
                SupplyButton(new Rect(r.xMax-button,r.center.y-height*.5f-(!compact && stop.Truck?8:0),button,height),next,false);
            }
        }
    }
}
