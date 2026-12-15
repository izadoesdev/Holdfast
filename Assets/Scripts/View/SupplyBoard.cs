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
            public readonly SupplyLine Service;
            public readonly SupplyRun Road;
            public bool Interrupted => Road!=null && (Road.TurnedBack || Road.State==Freight.Blocked);
            public bool Valid => Site!=null || Group!=null;
            public bool Truck => Group?.Role==Role.Hauler;
            public bool Low => Site!=null?Stock>=0 && Stock*4<=Goal:AmmoShort(Group) || Siltline.Group.LowSupply(Stock,Goal);
            public bool Paused => Site?.Priority==Urgency.Paused;
            public bool Covered => Inbound>0 || Service!=null || Road?.State==Freight.Loading;
            public int Missing
            {
                get
                {
                    if (Stock<0) return 0;
                    int missing=Mathf.Max(0,Goal-Stock-Inbound);
                    // Armed cargo carriers show freight on their bar. Add the
                    // separately reported personal deficit to the trip quote.
                    if (Group!=null && !Group.Stats.Human && Group.Stats.Cargo==0)
                        return missing*Group.Stats.RoundCost;
                    if (Group!=null && Group.Stats.Cargo>0 && ReportsAmmo(Group))
                    {
                        var (rounds,capacity)=Group.AmmoIn(Group.People);
                        if (rounds>=0) missing+=(capacity-rounds)*Group.Stats.RoundCost;
                    }
                    return missing;
                }
            }
            public string Name => Site?.Name??Group?.Call;
            public Vector2 Position => Site?.Position??Group.Position;
            public Action Command => Site!=null?Action.SupplySite:Action.SupplyUnit;
            public int Icon => Site!=null?Glyph(Site.Type):Insignia(Group.Role);
            public bool Same(SupplyPoint p) => Site==p.Site && Group==p.Group;

            public SupplyPoint(Site site,Group group,int id,int stock,int goal,int inbound,SupplyLine service,SupplyRun road=null,int assigned=0)
            {
                Site=site; Group=group; Id=id; Stock=stock; Goal=goal; Inbound=inbound; Service=service; Road=road; Assigned=assigned;
            }

            // Unserved shortages first. A paused or blocked route still needs attention.
            int Rank => Stock<0 ? 4 : Missing==0 && Inbound==0 ? 5 :
                Low && !Covered && !Paused ? 0 :
                Paused || Interrupted || Service?.Paused==true || Service?.Blocked==true ? 1 :
                !Covered ? 2 : 3;
            public static int Compare(SupplyPoint a,SupplyPoint b)
            {
                int order=a.Rank.CompareTo(b.Rank);
                if (order==0) order=(a.Stock*b.Goal).CompareTo(b.Stock*a.Goal);
                if (order==0) order=((int)a.Command).CompareTo((int)b.Command);
                return order!=0?order:a.Id.CompareTo(b.Id);
            }
        }

        const int Trucks=0,Origins=1,Destinations=2;
        readonly List<SupplyPoint> stops=new(48),fleet=new(12),origins=new(12);
        readonly List<SupplyLine> shuttles=new(12);
        readonly List<(SupplyPoint stop,Site source,Group driver)> offers=new(12);
        SupplyPoint destination;
        Group truck;
        Site pickup;
        SupplyLine editing,recent;
        bool pickedTruck,hasRoadTruck,sending;
        int routeStep,routePage,available,held;
        Group heldTruck;
        string routeNotice;
        Production truckOrder;
        internal bool SupplyOpen => ExpandedMap && layer==MapLayer.Supply && !play.Minimal && !play.Modal;
        SupplyLine Operating => editing==null?Game.SupplyFor(truck):null;
        bool ChangedTrip => editing==null || editing.Source!=pickup || editing.Destination!=destination.Site || editing.Target!=destination.Group;
        bool DraftReady => ChangedTrip && destination.Valid && !destination.Paused && pickup!=null &&
            (editing!=null?Game.SupplyFor(truck)==editing:Game.AvailableTruck(truck,pickedTruck));

        static bool AmmoShort(Group g) => ReportsAmmo(g) && (g.LowAmmo || g.EmptyAmmo);

        static (int stock,int capacity) VisibleSupply(Group g)
        {
            var supply=g.ReportedSupply;
            // A vehicle without cargo reports its rounds in the stock field too.
            if (g.ReportedAt<0 || Profile.Armored(g.Role) && !ReportsAmmo(g))
                return (-1,supply.capacity);
            return !g.Stats.Human && g.Stats.Cargo==0 ? g.AmmoIn(g.People) : supply;
        }

        static string StockUnit(Group g) => g.Stats.Cargo>0?" cargo":!g.Stats.Human?" rounds":" stores";

        string UnitStores(Group g)
        {
            var (stock,capacity)=VisibleSupply(g);
            if (stock<0) return "Awaiting report";
            string ammo=AmmoReadout(g);
            if (ammo!=null && !g.Stats.Human && g.Stats.Cargo==0) return ammo;
            string total=Join(Pair(stock,capacity),StockUnit(g));
            return ammo==null ? total : Join(ammo," / ",total);
        }

        Color32 StoreTint(Group g)
        {
            var (stock,capacity)=VisibleSupply(g);
            return stock<0?quiet:AmmoShort(g) || Group.LowSupply(stock,capacity)?accent:g.Role==Role.Hauler?amber:ice;
        }

        (string label,string help) TruckAction(Site site,Group group)
        {
            string total=group?.Stats.Human==true?" Carried + shared stores.":
                group!=null && group.Stats.Cargo>0?" Shows cargo.":group!=null?" Shows rounds.":null;
            if (site?.Priority==Urgency.Paused) return ("Road paused","Open Supply to resume road deliveries.");
            if (Game.Serving(site,group) is SupplyLine line)
            {
                var report=Report(line.Truck);
                return ("Route",Join(line.Truck.Call," · ",report.State,Join(" · ",report.Why,total)));
            }
            var to=site?.Position??group.Position;
            var source=Game.SupplyPickup(site,to,group);
            if (source==null) return ("Trucks",Join("A friendly FOB or depot is needed for pickup.",total));
            var driver=Game.SupplyTruck(source,to,group);
            if (driver==null) return ("Trucks",Join("No free truck. Open Supply to choose another route.",total));
            string task=site==null?" to follow this group.":" to keep this outpost stocked.";
            return ("Send truck",Join("Send ",driver.Call,task,Join(" Refills at ",source.Name,".",total)));
        }

        Color32 PointTint(SupplyPoint p) => p.Stock<0 || p.Paused?quiet:p.Truck?amber:p.Low?accent:p.Site!=null?calm:ice;
        bool IdleTruck(Group g) => Game.AvailableTruck(g,selected:true);

        // The one next step that clears a truck's wait. The board and the map
        // both offer it; None means the truck is doing its job.
        internal enum TruckFix : byte { None, Send, Resume, ResumeRoad, Pickup, Reassign }

        // What a field truck is doing, in the player's words: a short state,
        // the reason naming the place or group involved, and its cargo.
        // Every view of a truck reads this, so one stage never reads two ways.
        internal readonly struct TruckReport
        {
            public readonly string State, Why;
            public readonly int Cargo, Capacity;
            public readonly bool Waiting;
            public readonly TruckFix Fix;
            public TruckReport(string state,string why,int cargo,int capacity,bool waiting,TruckFix fix)
            {
                State=state; Why=why; Cargo=cargo; Capacity=capacity; Waiting=waiting; Fix=fix;
            }
        }

        TruckReport Report(Group g)
        {
            var (cargo,capacity)=g.ReportedSupply;
            var line=Game.SupplyFor(g);
            if (line==null)
                return !IdleTruck(g)?new("On orders","Finishing another order",cargo,capacity,false,TruckFix.None):
                    g.Holding?new("Held","Sending ends hold",cargo,capacity,true,TruckFix.Send):
                    new("Free","Ready for a delivery",cargo,capacity,true,TruckFix.Send);
            string to=line.Recipient, from=line.Source?.Name;
            TruckReport Describe(string state,string fallback,bool waiting=false,TruckFix fix=TruckFix.None) =>
                new(state,line.Why??fallback,cargo,capacity,waiting,fix);
            return line.Stage switch
            {
                SupplyStage.Paused => Describe(line.Status,line.Destination is Site site && Game.ReportedStores(site)>=site.Goal ?
                    Join("You paused it. ",to," is full"):"You paused it. Cargo stays aboard",true,TruckFix.Resume),
                SupplyStage.Resuming => Describe(line.Status,Join("Back on the run to ",to)),
                SupplyStage.RoadPaused => Describe("Waiting",Join("Road paused to ",to),true,TruckFix.ResumeRoad),
                SupplyStage.Stocked => Describe("Waiting",Join(to," is full"),true,TruckFix.Reassign),
                SupplyStage.Inbound => Describe("Waiting",Join("Stores already on the way cover ",to),true,TruckFix.Reassign),
                SupplyStage.Empty => Describe("Waiting",Join(from," has no stores to load"),true,TruckFix.Pickup),
                SupplyStage.Reserved => Describe("Waiting",Join(from," has only its own reserve"),true,TruckFix.Pickup),
                SupplyStage.Pickup => Describe("Driving",Join("To ",from," to load")),
                SupplyStage.Loading => Describe(line.Status,Join("At ",from)),
                SupplyStage.Delivery => Describe("Driving",Join("To ",to)),
                SupplyStage.Following => Describe(line.Status,Join("Catching up with ",to)),
                SupplyStage.Waiting => Describe("Waiting",Join(to," is out of reach"),true),
                SupplyStage.Station => Describe(line.Status,Join("Refilling ",to)),
                SupplyStage.Unloading => Describe(line.Status,Join("At ",to)),
                SupplyStage.Blocked => Describe("Stopped",Join("No clear road to ",line.Loading?from:to,". Retrying"),true,TruckFix.Reassign),
                SupplyStage.Holding => Describe(line.Status,"Waiting for the area to clear",true),
                SupplyStage.Handoff => Describe(line.Status,Join("Taking over deliveries to ",to)),
                SupplyStage.Standby => Describe(line.Status,Join(to," is stocked"),true,TruckFix.Reassign),
                _ => Describe("Starting",Join("Heading for ",line.Loading?from:to))
            };
        }

        void ReadNetwork()
        {
            stops.Clear();
            fleet.Clear();
            origins.Clear();
            shuttles.Clear();
            available=held=0;
            heldTruck=null;
            hasRoadTruck=false;
            foreach (var site in Game.Sites)
                if (!site.Lost && site.Run is { Wrecked:false }) { hasRoadTruck=true; break; }
            truckOrder=null;
            foreach (var job in Game.Company.Queue)
                if (job.Role==Role.Hauler && !job.Fleet) { truckOrder=job; break; }
            foreach (var g in Units)
            {
                if (!Game.CanHaul(g)) continue;
                var route=Game.SupplyFor(g);
                if (route!=null) shuttles.Add(route);
                else if (Game.AvailableTruck(g)) available++;
                else if (g.Holding && IdleTruck(g)) { held++; heldTruck??=g; }
                var (stock,capacity)=VisibleSupply(g);
                fleet.Add(new SupplyPoint(null,g,g.Id,stock,capacity,0,route));
            }
            SupplyLine Serving(Site site,Group group,out int count)
            {
                count=0;
                SupplyLine selected=null;
                foreach (var route in shuttles)
                {
                    if (route.Destination!=site || route.Target!=group) continue;
                    count++;
                    if (selected==null || route.Truck==truck) selected=route;
                }
                return selected;
            }
            for (int i=0;i<Game.Sites.Count;i++)
            {
                var site=Game.Sites[i];
                if (!Game.CanSupplyTo(site)) continue;
                int coming=site.RunnerCarry;
                foreach (var shuttle in shuttles)
                    if (shuttle.Destination==site && !shuttle.Loading && !shuttle.Paused && !shuttle.Blocked &&
                        shuttle.Stage!=SupplyStage.Holding && site.Priority!=Urgency.Paused)
                        coming+=Mathf.Max(0,shuttle.Truck.ReportedSupply.stock);
                SupplyRun assigned=null;
                // Automatic trucks can be reassigned away from their home site.
                foreach (var owner in Game.Sites)
                {
                    var run=owner.Run;
                    if (run==null || run.Destination!=site || owner.Lost || Game.Sites[0].Lost || run.Idle || run.Wrecked) continue;
                    assigned??=run;
                    if (!run.TurnedBack && run.State is Freight.Outbound or Freight.Unloading)
                    {
                        coming+=run.Cargo;
                        assigned=run;
                    }
                }
                int stock=Game.ReportedStores(site);
                // Spare cargo stays aboard once the receiving site is full.
                if (stock>=0) coming=Mathf.Min(coming,Mathf.Max(0,site.Goal-stock));
                var point=new SupplyPoint(site,null,i,stock,site.Goal,coming,Serving(site,null,out int count),assigned,count);
                stops.Add(point);
                if (Game.CanSupplyFrom(site)) origins.Add(point);
            }
            foreach (var g in Units)
                if (Game.CanSupplyGroup(g) && g.People is { Length:>0 } && g.ReportedAt>=0 && g.LostAt<0)
                {
                    var (stock,capacity)=VisibleSupply(g);
                    stops.Add(new SupplyPoint(null,g,g.Id,stock,capacity,0,Serving(null,g,out int count),assigned:count));
                }
            stops.Sort(SupplyPoint.Compare);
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
            pickup=null;
            editing=null;
            recent=null;
            sending=false;
            pickedTruck=false;
            routeStep=Destinations;
            routePage=0;
            routeNotice=null;
        }

        bool NeedsTruck(SupplyPoint stop) => stop.Site!=Game.Sites[0] && !stop.Covered && stop.Missing>0;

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
            if (truck==null && heldTruck==null && !destination.Paused && shuttles.Count==1 && !shuttles[0].Paused)
            {
                editing=shuttles[0];
                truck=editing.Truck;
            }
            FitNetwork(true);
        }

        void InspectTruck(Group g)
        {
            if (!Game.CanHaul(g)) { routeNotice="Truck no longer available"; return; }
            sending=false;
            recent=null;
            truck=g;
            editing=null;
            pickedTruck=Game.SupplyFor(g)==null;
            if (Game.SupplyFor(truck) is SupplyLine line)
            {
                destination=FindStop(line.Destination,line.Target);
                pickup=line.Source;
            }
            else if (!destination.Valid && stops.Count>0) InspectStop(FirstStop(),true);
            if (routeStep!=Trucks) { routeStep=Destinations; routePage=0; }
        }

        void InspectStop(SupplyPoint next,bool keepTruck=false)
        {
            if (!next.Valid) { routeNotice="Destination unavailable"; return; }
            sending=false;
            recent=null;
            routeStep=Destinations;
            destination=next;
            if (!keepTruck && next.Service!=null) { InspectTruck(next.Service.Truck); return; }
            if (!keepTruck) { editing=null; truck=null; pickedTruck=false; }
            if (!keepTruck || !Game.CanSupplyFrom(pickup) || pickup==next.Site)
                pickup=Game.SupplyPickup(next.Site,next.Position,next.Group);
            if (truck==null) SuggestTruck();
        }

        void SuggestTruck()
        {
            if (destination.Valid) truck=Game.SupplyTruck(pickup,destination.Position,destination.Group);
        }

        void AssignTruck(SupplyPoint stop,Site source,Group driver)
        {
            var receipt=play.Order(new(Request.Assign,driver){Source=source,Site=stop.Site,Target=stop.Group});
            routeNotice=receipt.Pending?"Order sent to host":receipt.Error;
            if (!receipt.Ok) return;
            truck=driver;
            destination=stop;
            pickup=source;
            editing=recent=null;
            pickedTruck=tracking=false;
            sending=true;
            routeStep=Destinations;
            routePage=0;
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
            if (action is Action.SupplyUnit or Action.SupplySite or Action.SupplyZoom or Action.CancelSupply or Action.EditSupply or Action.PickupSupply)
                tracking=false;
            routeNotice=null;
            // Zero addresses the open card. Roster buttons carry the truck
            // id plus one, including when two trucks serve the same site.
            if (id>0 && action is (Action.PauseSupply or Action.EditSupply or Action.PickupSupply))
            {
                var driver=Game.Groups[id-1];
                if (!Game.CanHaul(driver) || Game.SupplyFor(driver) is not SupplyLine route ||
                    action==Action.PauseSupply && !route.Paused)
                { routeNotice="Truck orders changed"; return; }
                tracking=false;
                InspectTruck(driver);
            }
            var line=Operating;
            switch (action)
            {
                case Action.SupplyZoom:
                    if (id==0) FitNetwork();
                    else if (id==2) FitNetwork(true);
                    else if (id==3) SetSupplyZoom(supplyWindow.center,1);
                    else SetSupplyZoom(supplyWindow.center,supplyZoom*(id>0?1.6f:.625f));
                    return;
                case Action.SupplyPage: routePage=Mathf.Max(0,routePage+id); return;
                case Action.PickupSupply:
                    routeStep=Origins;
                    routePage=0;
                    return;
                case Action.SupplyStep: routeStep=id; routePage=0; return;
                case Action.SupplyOrder:
                    if (truckOrder!=null) play.Refund(Game.Company.Queue.IndexOf(truckOrder));
                    else routeNotice=play.Order(new(Request.Recruit,value:(int)Role.Hauler)).Error;
                    return;
                case Action.PauseSupply:
                    if (line!=null) play.Order(new(Request.PauseRoute,truck,flag:!line.Paused));
                    return;
                case Action.CancelSupply:
                    if (BackFromSupply()) return;
                    var detach=line??recent;
                    if (detach==null || Game.SupplyFor(detach.Truck)!=detach) return;
                    var result=play.Order(new(Request.Detach,detach.Truck));
                    if (!result.Ok || result.Pending) { routeNotice=result.Error??"Order sent to host"; return; }
                    if (line!=null) { truck=null; pickedTruck=false; }
                    recent=null;
                    routeNotice="Truck detached. Cargo stays on board.";
                    return;
                case Action.EditSupply:
                    editing=line;
                    routeStep=Destinations;
                    routePage=0;
                    return;
                case Action.SendSupply:
                    // Use exactly the truck, pickup and destination on the
                    // button, even if the list has since changed order.
                    if (id<0 || id>=offers.Count) { routeNotice="Delivery changed. Check the new assignment."; return; }
                    var offer=offers[id];
                    if (!IdleTruck(offer.driver) || offer.stop.Paused || Game.Serving(offer.stop.Site,offer.stop.Group)!=null)
                    { routeNotice="Delivery changed. Check the new assignment."; return; }
                    AssignTruck(offer.stop,offer.source,offer.driver);
                    return;
                case Action.QuickSupply:
                    // Selecting a map point only previews a line. Replacing an
                    // old line always takes an explicit second action.
                    if (!DraftReady)
                    { routeNotice="Choose an available truck"; return; }
                    AssignTruck(destination,pickup,truck);
                    return;
                case Action.SupplyUnit:
                    if (Game.Groups[id].Role==Role.Hauler) { routeStep=Trucks; InspectTruck(Game.Groups[id]); }
                    else InspectStop(FindStop(null,Game.Groups[id]),editing!=null || pickedTruck);
                    break;
                case Action.SupplySite:
                    var site=Game.Sites[id];
                    if (routeStep==Origins)
                    {
                        if (!Game.CanSupplyFrom(site) || site==destination.Site)
                        { routeNotice="Choose a different FOB or depot"; return; }
                        if (line!=null) editing=line;
                        pickup=site;
                        routeStep=Destinations;
                        routePage=0;
                        if (!pickedTruck && editing==null) SuggestTruck();
                    }
                    else InspectStop(FindStop(site,null),editing!=null || pickedTruck);
                    break;
            }
            if (destination.Valid && (!supplyWindow.Contains(destination.Position) || truck!=null && !supplyWindow.Contains(truck.Position)
                || pickup!=null && !supplyWindow.Contains(pickup.Position))) FitNetwork(true);
        }

        void RefreshRoute()
        {
            ReadNetwork();
            // A LAN guest sees the new line only once the host commits it.
            var line=Game.SupplyFor(truck);
            bool matches=line!=null && line.Source==pickup && line.Destination==destination.Site && line.Target==destination.Group;
            if (sending && matches)
            {
                sending=false;
                routeNotice=null;
                var next=FirstNeed(includePaused:true);
                if (next.Valid)
                {
                    InspectStop(next);
                    recent=line;
                }
            }
            if (recent!=null && Game.SupplyFor(recent.Truck)!=recent) recent=null;
            if (truck!=null && (!Game.CanHaul(truck) || editing!=null && Game.SupplyFor(truck)!=editing))
            {
                truck=null;
                pickedTruck=false;
                tracking=false;
                editing=null;
                sending=false;
                routeNotice="Truck unavailable. Choose another truck.";
            }
            // A suggestion is not a reservation. If it received another order
            // while the map was open, offer the next available truck instead.
            if (truck!=null && !sending && editing==null && !matches && (line!=null || !pickedTruck && !Game.AvailableTruck(truck)))
            {
                truck=null;
                pickedTruck=false;
                tracking=false;
            }
            if (pickup!=null && !Game.CanSupplyFrom(pickup)) pickup=null;
            if (destination.Valid)
            {
                destination=FindStop(destination.Site,destination.Group);
                if (!destination.Valid) { ResetSupply(); routeNotice="Destination no longer available"; }
            }
            // Stay with a delivery when another truck takes it over.
            if (truck==null && destination.Service!=null)
            {
                InspectTruck(destination.Service.Truck);
                routeNotice=null;
            }
            if (truck==null) SuggestTruck();
            if (truck==null) tracking=false;
        }

        string StockText(SupplyPoint stop) => stop.Stock<0?"No report":
            stop.Stock>stop.Goal || stop.Site==Game.Sites[0]?Phrase("{0} stores",stop.Stock):Pair(stop.Stock,stop.Goal);

        string TruckSummary(Group g)
        {
            var report=Report(g);
            return Join(g.Call," · ",report.State,report.Cargo<0?null:Phrase(" · {0} aboard",report.Cargo));
        }

        string FleetSummary() => fleet.Count==0?"No field trucks":
            Join(Phrase("Trucks · {0} free",available),Phrase(" · {0} held",held),Phrase(" · {0} busy",fleet.Count-available-held));

        string ServiceText(SupplyPoint p)
        {
            if (p.Truck) return Report(p.Group).Why;
            if (p.Service!=null) return Join(TruckSummary(p.Service.Truck),
                p.Assigned>1?Phrase(" +{0} more",p.Assigned-1):null);
            if (p.Site!=null && RunnerStatus(p.Site) is string trip)
                return p.Paused?Join("Road paused / ",trip):trip;
            if (p.Paused) return p.Inbound>0?Phrase("Road paused · {0} inbound",p.Inbound):"Road paused";
            if (p.Inbound>0) return Phrase("{0} inbound",p.Inbound);
            if (p.Interrupted) return p.Road.TurnedBack?"Road blocked · Returning":"Road blocked";
            if (p.Road?.State==Freight.Loading) return p.Road.Cargo>0?Phrase("Loading {0} stores",p.Road.Cargo):"Truck at pickup";
            if (p.Stock<0) return "Awaiting stock report";
            if (p.Site==Game.Sites[0]) return Phrase("Next FOB delivery in {0}s",Game.Inbound.Remaining);
            if (AmmoShort(p.Group)) return p.Group.EmptyAmmo?"Out of ammo":"Low ammo";
            if (p.Missing==0) return "Fully stocked";
            return Phrase("Needs {0} stores",p.Missing);
        }

        string PriorityHelp(SupplyPoint stop)
        {
            const string help="Change road priority. Pausing stops all drops here.";
            if (stop.Service!=null || !hasRoadTruck || Game.Sites[0].Lost || stop.Site.Parent==null) return help;
            return Join("Automatic deliveries from ",stop.Site.Parent.Name,". ",help);
        }

        void StockBar(Rect r,SupplyPoint stop)
        {
            Paint(r,steel);
            if (stop.Stock<0 || stop.Goal<=0) return;
            float width=r.width*Mathf.Min(1,(float)stop.Stock/stop.Goal);
            if (width>0) Block(r.x,r.y,width,r.height,PointTint(stop));
            float extra=Mathf.Min(r.width-width,r.width*stop.Inbound/stop.Goal);
            if (extra>1) Block(r.x+width+1,r.y,extra-1,r.height,ice);
        }

        void SupplyArt(SupplyPoint stop,Vector2 center,float size)
        {
            if (stop.Site?.Type==Works.Outpost) RingPortrait(center,size);
            else Portrait(stop.Site!=null?Art(stop.Site.Type).picture:
                stop.Group.Stats.Human?Picture(stop.Group.Role):Picture(stop.Group.Stats),
                center.x-size*.5f,center.y-size*.5f,size);
        }

        readonly struct SupplyChoice
        {
            public readonly string Label,Help;
            public readonly Action Command;
            public readonly int Id;
            public SupplyChoice(string label,Action command,int id=0,string help=null)
            {
                Label=label; Command=command; Id=id; Help=help;
            }
        }

        SupplyChoice SendChoice(SupplyPoint stop,Site source,Group driver,bool fromRoster)
        {
            offers.Add((stop,source,driver));
            string label=fromRoster?Join("Send to ",stop.Name):Join("Send ",driver.Call);
            return new(label,Action.SendSupply,offers.Count-1,
                Join(driver.Holding?"End hold and send ":"Send ",driver.Call,Join(" from ",source.Name," to ",stop.Name)));
        }

        SupplyChoice TruckChoice(Group driver,TruckReport report,bool selected)
        {
            int id=selected?0:driver.Id+1;
            switch (report.Fix)
            {
                case TruckFix.Resume: return new("Resume",Action.PauseSupply,id);
                case TruckFix.ResumeRoad:
                    var site=Game.SupplyFor(driver)?.Destination;
                    return site?.Priority==Urgency.Paused?new("Resume road",Action.Route,Game.Sites.IndexOf(site)):default;
                case TruckFix.Pickup: return new("Change pickup",Action.PickupSupply,id);
                case TruckFix.Reassign: return new("Reroute",Action.EditSupply,id,"Preview a new delivery before replacing this one");
                case TruckFix.Send:
                    var need=FirstNeed();
                    if (need.Valid && Game.SupplyPickup(need.Site,need.Position,need.Group) is Site source)
                        return SendChoice(need,source,driver,true);
                    break;
            }
            return default;
        }

        SupplyChoice StopChoice(SupplyPoint stop,bool selected,out string detail)
        {
            detail=ServiceText(stop);
            if (stop.Paused && (selected || stop.Missing>0))
                return new("Resume road",Action.Route,stop.Id);
            if (selected && Operating!=null) return TruckChoice(truck,Report(truck),true);
            if (selected && pickedTruck && DraftReady) return new(Join("Send ",truck.Call),Action.QuickSupply);
            if (!NeedsTruck(stop))
            {
                if (!selected && stop.Service!=null && stop.Missing>0)
                    return TruckChoice(stop.Service.Truck,Report(stop.Service.Truck),false);
                return default;
            }
            var source=selected?pickup:Game.SupplyPickup(stop.Site,stop.Position,stop.Group);
            if (source==null) { detail="Needs a different FOB or depot"; return default; }
            var driver=(selected?truck:Game.SupplyTruck(source,stop.Position,stop.Group))??heldTruck;
            if (driver!=null)
            {
                if (!IdleTruck(driver)) { detail=Report(driver).Why; return new("Choose truck",Action.SupplyStep,Trucks); }
                if (driver.Holding) detail=Report(driver).Why;
                else if (selected) detail=TruckSummary(driver);
                if (selected && driver==truck) return new(Join("Send ",driver.Call),Action.QuickSupply);
                return SendChoice(stop,source,driver,false);
            }
            if (truckOrder!=null) { detail="Truck on order"; return default; }
            var error=Game.FieldTruckQuote(out var quote);
            detail=error??(fleet.Count==0?"No trucks yet":"All trucks busy");
            return new("Order truck",Action.SupplyOrder,help:error??OrderCost(quote.cost,quote.staff));
        }

        string OrderCost(int cost,int staff) => Join(Phrase("{0} supplies",cost),Phrase(" · {0} people",staff));

        void SupplyButton(Rect r,SupplyChoice choice,bool primary)
        {
            if (!primary)
            {
                StationButton(r,choice.Label,choice.Command,choice.Id,ice,choice.Help);
                return;
            }
            bool hot=Hitbox(r,choice.Command,choice.Help,choice.Id);
            Paint(r,hot?white:amber);
            Icon(9,r.x+10,r.center.y-10,20,ink);
            Text(choice.Label,r.center.x+9,r.center.y,17,ink,Type.Heavy,Align.Center,max:r.width-56);
        }

        string CargoText(TruckReport report) => report.Cargo<0?"No cargo report":Pair(report.Cargo,report.Capacity);

        string TruckTrip(SupplyLine line,TruckReport report) =>
            line==null?report.State:Join(report.State," · ",line.Recipient);

        void TruckOrderRow(Rect r)
        {
            if (truckOrder==null)
            {
                string error=Game.FieldTruckQuote(out var quote);
                string cost=quote.source==null?"Order truck":Join("Order truck · ",OrderCost(quote.cost,quote.staff));
                StationButton(r,cost,Action.SupplyOrder,0,error==null?ice:quiet,error??Join("Train a truck at ",quote.source.Name));
                return;
            }
            float width=r.width*.32f;
            string status=truckOrder.Left<=0?BlockReason(truckOrder):truckOrder.Waiting?"Queued":Minutes(truckOrder.Seconds);
            Text(Join("Truck at ",truckOrder.Source.Name," · ",status),r.x+4,r.center.y-2,15,paper,Type.Heavy,max:r.width-width-14);
            Block(r.x+4,r.yMax-5,r.width-width-14,3,steel);
            Block(r.x+4,r.yMax-5,(r.width-width-14)*truckOrder.Progress,3,amber);
            StationButton(new Rect(r.xMax-width,r.y,width,r.height),"Cancel order",Action.SupplyOrder,0,accent,"Cancel training and refund the truck");
        }

        void RoutePanel(Rect r)
        {
            RefreshRoute();
            offers.Clear();
            float x=r.x,y=r.y,width=r.width;
            float split=width*.36f,bar=width*.105f;
            PanelTab(new Rect(x,y,split,bar),"Destinations",Action.SupplyStep,Destinations,routeStep==Destinations);
            PanelTab(new Rect(x+split,y,width-split,bar),FleetSummary(),
                Action.SupplyStep,Trucks,routeStep==Trucks,"See trucks and their orders");
            y+=bar+5;

            bool roster=routeStep==Trucks;
            bool ordered=false;
            if (routeStep==Origins)
            {
                Text(Join("Choose pickup for ",destination.Name),x+4,y+17,18,white,Type.Heavy,max:width-8);
                y+=38;
            }
            else if (roster?truck!=null:destination.Valid)
            {
                var line=Operating;
                string detail=null;
                SupplyChoice next=default;
                if (editing==null)
                    next=roster?TruckChoice(truck,Report(truck),true):StopChoice(destination,true,out detail);
                var head=new Rect(x,y,width,width*.30f);
                SelectionCard(head,roster,detail);
                y=head.yMax+4;

                if (editing!=null)
                {
                    float cancel=width*.27f;
                    StationButton(new Rect(x,y,cancel,bar),"Cancel",Action.CancelSupply,0,quiet,"Discard the preview and keep the current route");
                    var replace=new Rect(x+cancel+4,y,width-cancel-4,bar);
                    if (DraftReady) SupplyButton(replace,new("Replace route",Action.QuickSupply),true);
                    else if (destination.Paused) StationButton(replace,"Resume road",Action.Route,destination.Id,ice);
                    else if (routeStep!=Destinations) StationButton(replace,"Choose destination",Action.SupplyStep,Destinations,ice);
                    else Text(pickup==null?"Pick a different FOB or depot":"Select a new stop or pickup",
                        replace.center.x,replace.center.y,15,paper,Type.Heavy,Align.Center,max:replace.width-8);
                    y+=bar+4;
                }
                else if (next.Label!=null)
                {
                    ordered=next.Command==Action.SupplyOrder;
                    if (ordered) TruckOrderRow(new Rect(x,y,width,bar));
                    else SupplyButton(new Rect(x,y,width,bar+4),next,true);
                    y+=bar+8;
                }
                else if (!roster && destination.Site==Game.Sites[0] && pickup==null && line==null)
                {
                    var inbound=Game.Inbound;
                    Text(Join(Phrase("{0} supplies · ",Game.Company.DeliveryStores),Phrase("{0} people",Game.Company.NextRecruits)),
                        x+5,y+14,16,paper,Type.Heavy,max:width-90);
                    Code(Minutes(inbound.Remaining),r.xMax-5,y+14,amber,16,Align.Right);
                    Block(x+5,y+29,width-10,3,steel);
                    Block(x+5,y+29,(width-10)*inbound.CycleProgress,3,amber);
                    y+=39;
                }

                if (line!=null)
                {
                    bool pause=next.Command!=Action.PauseSupply,reroute=next.Command!=Action.EditSupply;
                    float cell=width/(2+(pause?1:0)+(reroute?1:0));
                    float left=x;
                    void Control(string label,Action command,Color32 tint,int id=0,string help=null)
                    {
                        var b=new Rect(left,y,cell,bar);
                        bool over=Hitbox(b,command,help,id);
                        if (over) Paint(b,raised);
                        if (left>x) Block(left,y+7,1,bar-14,steel);
                        Text(label,b.center.x,b.center.y,15,over?white:tint,Type.Heavy,Align.Center,max:cell-8);
                        left+=cell;
                    }
                    Control(tracking?"Tracking":"Track",Action.SupplyView,tracking?amber:ice,2);
                    if (pause) Control(line.Paused?"Resume":"Pause",Action.PauseSupply,ice);
                    if (reroute) Control("Reroute",Action.EditSupply,paper);
                    Control("Detach",Action.CancelSupply,accent,help:"Stop deliveries and keep the cargo");
                    y+=bar+4;
                }
                if (destination.Valid)
                    y=DeliveryOptions(new Rect(x,y,width,bar),next,roster);
                if (recent!=null && !roster)
                {
                    float size=width*.24f;
                    Text(Join(recent.Truck.Call," sent to ",recent.Recipient),x+5,y+bar*.5f,14,calm,Type.Heavy,max:width-size-12);
                    StationButton(new Rect(r.xMax-size,y,size,bar),"Detach",Action.CancelSupply,0,quiet,"Stop the delivery you just started");
                    y+=bar+4;
                }
            }

            if (routeNotice!=null)
            {
                Text(routeNotice,x+4,y+10,14,amber,Type.Heavy,max:width-8);
                y+=23;
            }
            float bottom=r.yMax-44;
            if (!ordered && routeStep!=Origins && (truckOrder!=null || available==0 && editing==null))
            {
                TruckOrderRow(new Rect(x,bottom-bar,width,bar));
                bottom-=bar+5;
            }
            StockList(new Rect(x,y,width,bottom-y));
            PinButton(r);
        }

        void SelectionCard(Rect r,bool roster,string detail)
        {
            var stop=destination;
            var line=Operating;
            var report=truck!=null?Report(truck):default;
            float art=r.width*.205f,left=r.x+art+9,space=r.xMax-left-8,step=r.height*.21f;
            Shade(r,slate,new Color32(22,34,42,255));
            bool focus=Hitbox(r,Action.SupplyZoom,"Frame this delivery on the map",2);
            if (focus) Border(r,ice);
            Block(r.x,r.y,3,r.height,roster?amber:PointTint(stop));
            if (roster)
            {
                var portrait=new Rect(r.x+4,r.center.y-art*.5f,art,art);
                Portrait(Picture(truck.Stats),portrait.x,portrait.y,art);
                Hitbox(portrait,Action.SupplyUnit,"Drag onto a destination to preview a delivery",truck.Id);
            }
            else SupplyArt(stop,new Vector2(r.x+4+art*.5f,r.center.y),art);
            float y=r.y+step;
            Text(roster?truck.Call:stop.Name,left,y,21,white,Type.Heavy,max:space-28);
            Icon(18,r.xMax-27,y-9,18,focus?amber:quiet);
            y+=step;
            if (roster)
            {
                Text(Join(CargoText(report),report.Cargo<0?null:" cargo"),left,y,16,amber,Type.Heavy,max:space);
                Text(TruckTrip(line,report),left,y+step,16,paper,Type.Heavy,max:space);
                Text(report.Why,left,y+step*2,14,report.Waiting?amber:quiet,max:space);
                return;
            }
            string quantity=stop.Stock<0?"Stock unknown":stop.Site==Game.Sites[0]?StockText(stop):
                Join(Pair(stop.Stock,stop.Goal),stop.Site!=null?" stores":StockUnit(stop.Group));
            int stamp=stop.Site!=null?stop.Site.ReportedAt:stop.Group.ReportedAt;
            bool remote=stop.Site!=Game.Sites[0] && stamp>=0 && stop.Stock>=0;
            Text(quantity,left,y,16,PointTint(stop),Type.Heavy,max:space*(remote?.7f:1));
            if (remote) Text(ReportAge(stamp)==0?"Just now":Phrase("{0}s ago",ReportAge(stamp)),
                r.xMax-8,y,14,quiet,align:Align.Right,max:space*.28f);
            string note=null;
            if (editing!=null)
            {
                detail=Join(truck.Call," · ",report.State," · Preview");
                note=Join("Still serving ",editing.Recipient);
            }
            else if (line!=null)
            {
                detail=Join(truck.Call," · ",report.State,Join(" · ",CargoText(report),report.Cargo<0?null:" cargo"));
                note=report.Why;
            }
            else if (truck!=null && DraftReady)
                note=truck.Holding?report.Why:stop.Covered?"A delivery is already on the way":
                    stop.Missing>0?ShipmentEstimate():stop.Group!=null?"A truck can follow this group":null;
            else if (NeedsTruck(stop) && heldTruck!=null && pickup!=null) note=Phrase("Needs {0} stores",stop.Missing);
            if (stop.Group!=null && AmmoReadout(stop.Group) is string ammo)
            {
                if (focus) hint=UnitStores(stop.Group);
                if (note==null) note=ammo;
            }
            Text(detail,left,y+step,15,paper,Type.Heavy,max:space);
            Text(note,left,y+step*2,14,line!=null && report.Waiting?amber:quiet,max:space);
            StockBar(new Rect(r.x+8,r.yMax-6,r.width-16,3),stop);
        }

        float DeliveryOptions(Rect r,SupplyChoice next,bool roster)
        {
            bool road=destination.Site!=null && destination.Site!=Game.Sites[0] && next.Command!=Action.Route &&
                !(editing!=null && destination.Paused);
            bool load=next.Command!=Action.PickupSupply && (pickup!=null || destination.Site!=Game.Sites[0] || editing!=null);
            bool track=truck!=null && Operating==null;
            bool send=!roster && editing==null && DraftReady && next.Label==null;
            if (!load && !road && !track && !send) return r.y;
            float x=r.x;
            float trackWidth=track?r.width*.21f:0,sendWidth=send?r.width*.17f:0;
            float roadWidth=road?r.width*.33f:0;
            if (load)
            {
                float width=r.width-trackWidth-sendWidth-roadWidth;
                string label=pickup==null?"Choose pickup":Join("Load at ",pickup.Name);
                if (pickup!=null && Length(label,15,Type.Heavy)>width-13) label=pickup.Name;
                string help=pickup==null?"Choose a FOB or depot":Game.ReportedStores(pickup)<0?"No stock report":
                    Phrase("{0} available to load. Click to change pickup.",Game.ReportedSurplus(pickup));
                StationButton(new Rect(x,r.y,width-3,r.height),label,Action.SupplyStep,Origins,ice,help);
                x+=width;
            }
            if (road)
            {
                string priority=destination.Paused?"Resume road":destination.Site.Priority==Urgency.High?"High priority":"Normal priority";
                StationButton(new Rect(x,r.y,roadWidth-3,r.height),priority,Action.Route,destination.Id,ice,PriorityHelp(destination));
                x+=roadWidth;
            }
            if (track)
            {
                StationButton(new Rect(x,r.y,trackWidth-3,r.height),tracking?"Tracking":"Track",Action.SupplyView,2,tracking?amber:ice);
                x+=trackWidth;
            }
            if (send) StationButton(new Rect(x,r.y,sendWidth,r.height),destination.Group!=null?"Follow":"Send",Action.QuickSupply,0,ice,
                Join("Send ",truck.Call," to ",destination.Name));
            return r.yMax+5;
        }

        string ShipmentEstimate()
        {
            var (stock,capacity)=truck.ReportedSupply;
            if (stock<0 || Game.ReportedStores(pickup)<0) return "Waiting for a cargo report.";
            int load=Game.PickupFirst(stock,capacity,truck.Position,pickup,destination.Group)?
                Mathf.Min(capacity,stock+Game.ReportedSurplus(pickup)):stock;
            int first=Mathf.Min(destination.Missing,load);
            if (destination.Group is Group target && !target.Stats.Human && target.Stats.Cargo==0)
                first-=first%target.Stats.RoundCost;
            if (first<=0) return "The truck will wait at pickup for stores.";
            return first==destination.Missing?Phrase("One trip can cover the {0} missing stores.",first):
                Join(Phrase("{0} on the first trip",first),Phrase("  /  {0} still needed",destination.Missing-first));
        }

        void StockList(Rect r)
        {
            var list=routeStep==Destinations?stops:routeStep==Origins?origins:fleet;
            // The expanded selection already occupies the first row. Exclude
            // it from both the visible rows and the page count.
            int skip=-1;
            if (routeStep!=Origins)
                for (int i=0;i<list.Count;i++)
                    if (routeStep==Trucks?list[i].Group==truck:list[i].Same(destination)) { skip=i; break; }
            int count=list.Count-(skip<0?0:1);
            if (count==0)
            {
                if (list.Count==0)
                    Text(routeStep==Trucks?"No field trucks yet":routeStep==Origins?"No pickup site available":"Waiting for reports",
                        r.center.x,r.y+24,16,quiet,Type.Heavy,Align.Center,max:r.width-8);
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
            float button=r.width*.29f;
            Code(Pair(routePage+1,pages),r.center.x,r.yMax-pager*.5f,quiet,14,Align.Center);
            if (routePage>0) StationButton(new Rect(r.x,r.yMax-pager,button,pager-2),"Previous",Action.SupplyPage,-1,ice);
            if (routePage+1<pages) StationButton(new Rect(r.xMax-button,r.yMax-pager,button,pager-2),"Next",Action.SupplyPage,1,ice);
        }

        void StockRow(Rect r,SupplyPoint stop)
        {
            var report=stop.Truck?Report(stop.Group):default;
            SupplyChoice next=default;
            string detail;
            if (routeStep==Origins)
                detail=stop.Site==destination.Site?"Current destination":stop.Stock<0?"No stock report":
                    Phrase("{0} available to load",Game.ReportedSurplus(stop.Site));
            else if (stop.Truck)
            {
                detail=TruckTrip(stop.Service,report);
                if (editing==null) next=TruckChoice(stop.Group,report,false);
            }
            else if (editing!=null) detail=ServiceText(stop);
            else next=StopChoice(stop,false,out detail);

            float button=next.Label==null?0:Mathf.Clamp(Length(next.Label,15,Type.Heavy)+18,r.width*.24f,r.width*.41f);
            bool selected=routeStep==Origins && stop.Site==pickup;
            var inspect=new Rect(r.x,r.y,r.width-button,r.height);
            bool hot=Hitbox(inspect,stop.Command,routeStep==Origins?"Choose as pickup":stop.Truck?"Inspect or drag this truck":"Inspect delivery",stop.Id);
            if (hot && stop.Group!=null) hint=UnitStores(stop.Group);
            if (hot || selected) Paint(r,hot?raised:slate);
            if (selected) Block(r.x,r.y,3,r.height,amber);
            float art=Mathf.Min(r.width*.14f,r.height-3),x=r.x+art+7;
            float textWidth=inspect.xMax-x-6;
            float y=r.center.y-(stop.Truck?18:10);
            SupplyArt(stop,new Vector2(r.x+art*.5f+4,r.center.y),art);
            bool quietStop=!stop.Truck && stop.Stock>=stop.Goal && stop.Missing==0 && routeStep==Destinations;
            string stock=stop.Truck?CargoText(report):StockText(stop);
            float amount=Mathf.Min(textWidth*.47f,Length(stock,14,Type.Heavy));
            Text(stop.Name,x,y,16,quietStop?paper:white,Type.Heavy,max:textWidth-amount-5);
            Text(stock,inspect.xMax-6,y,14,quietStop?quiet:PointTint(stop),Type.Heavy,Align.Right,max:amount);
            Text(detail,x,y+18,14,stop.Low && !stop.Covered && !stop.Truck && !quietStop?accent:quiet,max:textWidth);
            if (stop.Truck)
                Text(report.Why,x,y+36,14,report.Waiting?paper:quiet,max:r.xMax-x-6);
            if (!quietStop) StockBar(new Rect(x,r.yMax-3,r.xMax-x-6,2),stop);
            if (button>0)
            {
                float height=Mathf.Min(r.width*.107f,r.height-10);
                SupplyButton(new Rect(r.xMax-button,r.center.y-height*.5f-(stop.Truck?8:0),button,height),next,false);
            }
        }
    }
}
