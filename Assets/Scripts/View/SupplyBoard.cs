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
                return (report.State,Join(line.Truck.Call," · ",report.Why,total));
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
                    g.Holding?new("Held","On hold until you send it",cargo,capacity,true,TruckFix.Send):
                    new("Free","Ready for a delivery",cargo,capacity,true,TruckFix.Send);
            string to=line.Destination?.Name??line.Target.Call, from=line.Source?.Name;
            return line.Stage switch
            {
                SupplyStage.Paused => new("Paused",line.Destination is Site site && Game.ReportedStores(site)>=site.Goal ?
                    Join("You paused it. ",to," is full"):"You paused it. Cargo stays aboard",cargo,capacity,true,TruckFix.Resume),
                SupplyStage.Resuming => new("Resuming",Join("Back on the run to ",to),cargo,capacity,false,TruckFix.None),
                SupplyStage.RoadPaused => new("Waiting",Join("You paused the road to ",to),cargo,capacity,true,TruckFix.ResumeRoad),
                SupplyStage.Stocked => new("Waiting",Join(to," is full"),cargo,capacity,true,TruckFix.Reassign),
                SupplyStage.Inbound => new("Waiting",Join("Stores already on the way cover ",to),cargo,capacity,true,TruckFix.Reassign),
                SupplyStage.Empty => new("Waiting",Join(from," has no stores to load"),cargo,capacity,true,TruckFix.Pickup),
                SupplyStage.Reserved => new("Waiting",Join(from," has only its own reserve"),cargo,capacity,true,TruckFix.Pickup),
                SupplyStage.Pickup => new("Driving",Join("To ",from," to load"),cargo,capacity,false,TruckFix.None),
                SupplyStage.Loading => new("Loading",Join("At ",from),cargo,capacity,false,TruckFix.None),
                SupplyStage.Delivery => new("Driving",Join("To ",to),cargo,capacity,false,TruckFix.None),
                SupplyStage.Following => new("Following",Join("Catching up with ",to),cargo,capacity,false,TruckFix.None),
                SupplyStage.Waiting => new("Waiting",Join(to," is out of reach"),cargo,capacity,true,TruckFix.None),
                SupplyStage.Station => new("On station",Join("Refilling ",to),cargo,capacity,false,TruckFix.None),
                SupplyStage.Unloading => new("Unloading",Join("At ",to),cargo,capacity,false,TruckFix.None),
                SupplyStage.Blocked => new("Stopped",Join("No clear road to ",line.Loading?from:to,". Retrying"),cargo,capacity,true,TruckFix.Reassign),
                _ => new("Starting",Join("Heading for ",line.Loading?from:to),cargo,capacity,false,TruckFix.None)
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
                    if (shuttle.Destination==site && !shuttle.Loading && !shuttle.Paused && !shuttle.Blocked && site.Priority!=Urgency.Paused)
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

        SupplyPoint FirstNeed()
        {
            foreach (var stop in stops)
                if (NeedsTruck(stop) && !stop.Paused) return stop;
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
            var need=FirstNeed();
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
            if (truck==null && shuttles.Count==1 && !shuttles[0].Paused)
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
            if (id>0 && action is Action.PauseSupply or Action.EditSupply or Action.PickupSupply)
            {
                var driver=Game.Groups[id-1];
                if (!Game.CanHaul(driver) || Game.SupplyFor(driver)==null ||
                    action==Action.PauseSupply && !Game.SupplyFor(driver).Paused)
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
                    play.Order(new(Request.Detach,detach.Truck));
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
            if (sending && Game.SupplyFor(truck) is SupplyLine sent && sent.Source==pickup &&
                sent.Destination==destination.Site && sent.Target==destination.Group)
            {
                sending=false;
                routeNotice=null;
                var next=FirstNeed();
                if (next.Valid)
                {
                    InspectStop(next);
                    recent=sent;
                }
            }
            if (recent!=null && Game.SupplyFor(recent.Truck)!=recent) recent=null;
            if (truck!=null && (!Game.CanHaul(truck) || editing!=null && Game.SupplyFor(truck)!=editing))
            {
                truck=null;
                pickedTruck=false;
                tracking=false;
                editing=null;
                routeNotice="Truck unavailable. Choose another truck.";
            }
            // A suggestion is not a reservation. If it received another order
            // while the map was open, offer the next available truck instead.
            if (truck!=null && !pickedTruck && editing==null && Game.SupplyFor(truck)==null &&
                !Game.AvailableTruck(truck))
            {
                truck=null;
                tracking=false;
            }
            if (pickup!=null && !Game.CanSupplyFrom(pickup)) pickup=null;
            if (destination.Valid)
            {
                destination=FindStop(destination.Site,destination.Group);
                if (!destination.Valid) { ResetSupply(); routeNotice="Destination no longer available"; }
            }
            if (truck==null && routeNotice==null) SuggestTruck();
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
            Join(Phrase("{0} free",available),Phrase(" · {0} held",held),Phrase(" · {0} busy",fleet.Count-available-held));

        string ServiceText(SupplyPoint p,bool detail=false)
        {
            if (p.Truck) return Report(p.Group).Why;
            if (p.Service!=null) return Join(TruckSummary(p.Service.Truck),
                !detail && p.Assigned>1?Phrase(" +{0} more",p.Assigned-1):null);
            if (p.Site!=null && RunnerStatus(p.Site) is string trip)
                return p.Paused?Join("Road paused / ",trip):trip;
            if (p.Paused) return p.Inbound>0?Phrase("Road paused  /  {0} inbound",p.Inbound):"Road paused";
            if (p.Inbound>0) return Phrase("{0} inbound",p.Inbound);
            if (p.Interrupted) return p.Road.TurnedBack?"Road blocked  /  Returning":"Road blocked";
            if (p.Road?.State==Freight.Loading) return p.Road.Cargo>0?Phrase("Loading {0} stores",p.Road.Cargo):"Truck at pickup";
            if (p.Stock<0) return "Awaiting stock report";
            if (p.Site==Game.Sites[0]) return Phrase("Next FOB delivery in {0}s",Game.Inbound.Remaining);
            if (AmmoShort(p.Group)) return p.Group.EmptyAmmo?"Out of ammo":"Low ammo";
            if (p.Missing==0) return "Fully stocked";
            return Phrase("Needs {0} stores",p.Missing);
        }

        string RoadSummary(SupplyPoint stop)
        {
            if (stop.Service!=null || !hasRoadTruck || Game.Sites[0].Lost || stop.Site.Parent==null) return null;
            if (stop.Interrupted) return "Road deliveries blocked";
            return Join("Road from ",stop.Site.Parent.Name);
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

        void RoutePanel(Rect r)
        {
            RefreshRoute();
            float x=r.x,y=r.y;
            Text(routeStep==Trucks?"Trucks":routeStep==Origins?"Pickups":"Destinations",x+3,y+17,21,white,Type.Heavy,max:r.width-184);
            var summary=new Rect(r.xMax-176,y,176,34);
            if (Hitbox(summary,Action.SupplyStep,"See the truck roster",Trucks)) Paint(summary,slate);
            Icon(9,summary.x+12,y+7,20,available>0?calm:quiet);
            Text(FleetSummary(),r.xMax-5,y+17,15,available>0?calm:quiet,Type.Heavy,Align.Right,max:summary.width-41);
            y+=41;
            var header=new Rect(x,y,r.width,98);
            Shade(header,slate,new Color32(22,34,42,255));
            if (destination.Valid)
            {
                var stop=destination;
                bool focus=Hitbox(header,Action.SupplyZoom,"Frame this delivery on the map",2);
                if (focus)
                {
                    Border(header,ice);
                    if (stop.Group!=null) hint=Join(UnitStores(stop.Group),"  /  Frame delivery");
                }
                Block(x,y,3,header.height,PointTint(stop));
                SupplyArt(stop,new Vector2(x+44,y+43),78);
                Text(stop.Name,x+89,y+22,21,white,Type.Heavy,max:r.width-125);
                Icon(18,r.xMax-28,y+12,18,focus?amber:quiet);
                string quantity=stop.Stock<0?"Stock unknown":stop.Site==Game.Sites[0]?StockText(stop):
                    stop.Group!=null ? Join(Pair(stop.Stock,stop.Goal),StockUnit(stop.Group)) :
                    Join(Number(stop.Stock)," / ",Number(stop.Goal)," stores");
                int stamp=stop.Site!=null?stop.Site.ReportedAt:stop.Group.ReportedAt;
                bool remote=stop.Site!=Game.Sites[0] && stamp>=0 && stop.Stock>=0;
                Text(quantity,x+89,y+46,17,PointTint(stop),Type.Heavy,max:r.width-(remote?177:97));
                if (remote) Text(ReportAge(stamp)==0?"Just now":Phrase("{0}s ago",ReportAge(stamp)),
                    r.xMax-10,y+46,14,quiet,align:Align.Right,max:73);
                string status=stop.Site==Game.Sites[0]?"Main supply yard":ServiceText(stop,true);
                if (AmmoReadout(stop.Group) is string ammo && (stop.Group.Stats.Cargo>0 || stop.Group.Role is Role.AntiArmor or Role.Tank))
                    status=Join(ammo,"  /  ",status);
                Text(status,x+89,y+68,14,paper,max:r.width-97);
                StockBar(new Rect(x+10,y+85,r.width-20,5),stop);
            }
            else
            {
                Text("Choose a destination",x+13,y+28,20,white,Type.Heavy);
                Text("Select a group or site on the map or list.",x+13,y+59,15,quiet);
            }
            y+=104;
            var line=Operating;
            var site=destination.Site;
            bool road=site!=null && site!=Game.Sites[0];
            if (road)
            {
                string priority=site.Priority==Urgency.High?"High":site.Priority==Urgency.Paused?"Paused":"Normal";
                Hitbox(new Rect(x,y,r.width-130,30),Action.Block,hasRoadTruck?
                    "Automatic trucks serve sites by priority and demand. Field trucks run your assigned routes.":
                    "A forward base or depot adds an automatic truck. You can also dispatch a field truck.");
                Text(RoadSummary(destination),x+4,y+15,14,!hasRoadTruck || destination.Interrupted?amber:quiet,max:r.width-135);
                StationButton(new Rect(r.xMax-126,y,126,30),destination.Paused?"Resume road":Join(priority," priority"),Action.Route,destination.Id,
                    site.Priority==Urgency.Paused?amber:ice,"Change road priority. Pausing also stops truck drops here.");
                y+=37;
            }

            if (site==Game.Sites[0] && pickup==null && editing==null)
            {
                var inbound=Game.Inbound;
                Text("FOB deliveries",x+6,y+22,17,paper,Type.Heavy);
                Code(Minutes(inbound.Remaining),r.xMax-6,y+22,amber,16,Align.Right);
                Block(x+6,y+43,r.width-12,4,steel);
                Block(x+6,y+43,(r.width-12)*inbound.CycleProgress,4,amber);
                Text(Join(Phrase("{0} supplies   /   ",Game.Company.DeliveryStores),
                    Phrase("{0} people",Game.Company.NextRecruits)),
                    x+6,y+70,16,white,Type.Heavy);
                Text("Choose a group or site to send stores from here.",x+6,y+103,14,quiet,max:r.width-10);
                StockList(new Rect(x,y+133,r.width,r.yMax-177-y));
                PinButton(r);
                return;
            }

            // The same two rows work as selectors and as a live manifest.
            var originRow=new Rect(x,y,r.width,42);
            var truckRow=new Rect(x,y+44,r.width-(truck!=null?82:0),43);
            bool picking=Hitbox(originRow,Action.SupplyStep,"Choose a pickup site",Origins);
            bool choosing=Hitbox(truckRow,Action.SupplyStep,"Choose a truck or drag one onto the map",Trucks);
            if (picking) Paint(originRow,raised);
            if (choosing) Paint(truckRow,raised);
            if (pickup!=null) Portrait(Art(pickup.Type).picture,x+1,y-1,44);
            else Icon(10,x+11,y+10,22,quiet);
            Text("Load at",x+51,y+12,13,quiet);
            Text(pickup?.Name??"Choose pickup",x+51,y+30,17,paper,Type.Heavy,max:r.width-150);
            if (pickup!=null)
            {
                int free=Game.ReportedSurplus(pickup);
                string amount=Game.ReportedStores(pickup)<0?"No report":Phrase("{0} free",free);
                Text(amount,r.xMax-6,y+22,15,free>0?calm:amber,Type.Heavy,Align.Right,max:90);
            }
            Block(x+48,y+42,r.width-48,1,steel);
            Portrait(Picture(truck?.Stats ?? Profile.Roster[(int)Role.Hauler]),x-1,y+41,48,truck==null?.5f:1);
            Text(truck?.Call??(available>0?"Choose truck":"No free truck"),x+51,y+57,17,white,Type.Heavy,max:truckRow.width-54);
            string manifest=truck==null?"Field transport":truck.ReportedSupply.stock<0?"No cargo report":
                Join(Pair(truck.ReportedSupply.stock,truck.ReportedSupply.capacity)," on board");
            Text(manifest,x+51,y+76,14,truck==null?quiet:amber,Type.Heavy,max:truckRow.width-54);
            if (truck!=null)
                StationButton(new Rect(r.xMax-79,y+50,79,33),tracking?"Tracking":"Track",Action.SupplyView,2,tracking?amber:ice,
                    "Keep the overhead camera on this truck. Pan to stop following.");
            y+=94;
            var command=new Rect(x,y,r.width,39);
            string note=routeNotice;
            if (line!=null)
            {
                StationButton(new Rect(x,y,104,39),line.Paused?"Resume":"Pause",Action.PauseSupply,0,line.Paused?calm:ice);
                StationButton(new Rect(x+108,y,96,39),"Reroute",Action.EditSupply,0,paper);
                StationButton(new Rect(x+208,y,r.width-208,39),"Detach",Action.CancelSupply,0,accent,"Keep the cargo and stop the shuttle");
                note??=Report(truck).Why;
            }
            else if (editing!=null)
            {
                StationButton(new Rect(x,y,91,39),"Cancel",Action.CancelSupply,0,quiet);
                var replace=new Rect(x+96,y,r.width-96,39);
                if (DraftReady) DispatchButton(replace,"Replace route");
                else if (destination.Paused) StationButton(replace,"Resume road",Action.Route,destination.Id,amber);
                else StationButton(replace,pickup==null?"Choose pickup":"Choose destination",Action.SupplyStep,pickup==null?Origins:Destinations,ice);
                note??=destination.Paused?"This site has paused deliveries.":
                    Join("Currently serving ",editing.Destination?.Name??editing.Target.Call,". Replace to reroute.");
            }
            else if (truck==null && available==0)
            {
                if (truckOrder!=null)
                {
                    string status=truckOrder.Left<=0?BlockReason(truckOrder):truckOrder.Waiting?"Queued":Minutes(truckOrder.Seconds);
                    Text(Join("Truck  /  ",status),x+4,y+16,16,paper,Type.Heavy,max:r.width-108);
                    Block(x+4,y+33,r.width-110,4,steel);
                    Block(x+4,y+33,(r.width-110)*truckOrder.Progress,4,amber);
                    StationButton(new Rect(r.xMax-94,y,94,39),"Cancel",Action.SupplyOrder,0,accent,"Cancel training and refund the truck");
                    note??=Join(truckOrder.Waiting?"Queued at ":"Training at ",truckOrder.Source.Name);
                }
                else
                {
                    string error=Game.FieldTruckQuote(out var order);
                    string cost=order.source==null?"Order truck":Join(Phrase("Order truck   /   {0} supplies",order.cost),Phrase("   {0} people",order.staff));
                    StationButton(command,cost,Action.SupplyOrder,0,error==null?amber:quiet,error??Join("Train a supply truck at ",order.source.Name));
                    note??=heldTruck!=null?"Select a held truck in Trucks to reassign it.":error??(fleet.Count>0?"All trucks busy. Select one to see its orders.":
                        destination.Group!=null && destination.Missing==0?"Fully stocked. A truck can follow this group.":"Order a field truck to run a shuttle.");
                }
            }
            else if (!Game.AvailableTruck(truck,pickedTruck))
            {
                StationButton(command,"Choose a free truck",Action.SupplyStep,Trucks,ice);
                note??="Trucks on other orders stay on their current job.";
            }
            else if (pickup==null || !destination.Valid)
            {
                bool missing=!destination.Valid;
                StationButton(command,missing?"Choose a destination":"Choose another pickup",Action.SupplyStep,missing?Destinations:Origins,ice);
                note??=missing?"Select a group or site to supply.":"Pickup and destination must be different.";
            }
            else if (destination.Paused)
            {
                StationButton(command,"Resume road",Action.Route,destination.Id,amber);
                note??="This site has paused deliveries.";
            }
            else
            {
                DispatchButton(command,Join("Send ",truck.Call));
                note??=truck.Holding?"Dispatch ends this truck’s Hold.":destination.Service!=null?"Another truck is already assigned here.":
                    destination.Inbound>0?destination.Missing>0?Phrase("Still needs {0} after the delivery.",destination.Missing):
                        "The incoming load covers this shortage.":
                    Game.ReportedSurplus(pickup)==0 && truck.ReportedSupply.stock<=0?"No surplus reported. The truck may wait.":
                    destination.Road?.State==Freight.Loading?"An automatic truck is loading for this site.":
                    destination.Stock<0?"Current stock unknown. Delivery size may vary.":
                    destination.Group!=null && destination.Missing==0?"The truck follows this group and refills it.":
                    destination.Missing>0?ShipmentEstimate():"Truck will wait here for demand.";
            }
            Text(note,x+4,y+55,14,routeNotice==null?quiet:amber,max:r.width-8);
            y+=77;
            StockList(new Rect(x,y,r.width,r.yMax-44-y));
            PinButton(r);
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

        void DispatchButton(Rect r,string label)
        {
            bool hot=Hitbox(r,Action.QuickSupply,"Start a repeating supply line");
            Paint(r,hot?white:amber);
            Icon(9,r.x+12,r.center.y-11,22,ink);
            Text(label,r.center.x+8,r.center.y,17,ink,Type.Heavy,Align.Center,max:r.width-56);
        }

        void StockList(Rect r)
        {
            float width=r.width/3;
            for (int i=0;i<3;i++)
            {
                int step=(i+2)%3;
                var tab=new Rect(r.x+i*width,r.y,width,32);
                PanelTab(tab,i==0?"Destinations":i==1?"Trucks":"Pickups",Action.SupplyStep,step,routeStep==step);
            }
            var list=routeStep==Destinations?stops:routeStep==Origins?origins:fleet;
            float top=r.y+38;
            int rows=Mathf.Max(1,Mathf.FloorToInt((r.height-38)/48));
            if (list.Count>rows) rows=Mathf.Max(1,Mathf.FloorToInt((r.height-72)/48));
            int pages=Mathf.Max(1,(list.Count+rows-1)/rows);
            routePage=Mathf.Min(routePage,pages-1);
            float pitch=Mathf.Min(60,(r.height-(pages>1?72:38))/rows);
            if (list.Count==0)
                Text(routeStep==Trucks?"No field trucks yet":routeStep==Origins?"No active pickup site":"Waiting for reports",
                    r.center.x,top+22,16,quiet,Type.Heavy,Align.Center);
            for (int i=0;i<rows && i+rows*routePage<list.Count;i++)
            {
                var stop=list[i+rows*routePage];
                var row=new Rect(r.x,top+i*pitch,r.width,pitch-1);
                bool selected=routeStep==Origins?stop.Site==pickup:stop.Truck?stop.Group==truck:stop.Same(destination);
                bool hot=Hitbox(row,stop.Command,routeStep==Origins?"Choose as pickup":stop.Truck?"Inspect truck":"Inspect delivery",stop.Id);
                if (hot && stop.Group!=null) hint=UnitStores(stop.Group);
                if (hot || selected) Paint(row,hot?raised:slate);
                if (selected) Block(row.x,row.y,3,row.height,amber);
                float x=row.x,y=row.center.y;
                SupplyArt(stop,new Vector2(x+30,y),Mathf.Min(48,pitch));
                Text(stop.Name,x+59,y-9,16,white,Type.Heavy,max:r.width-166);
                Text(StockText(stop),row.xMax-6,y-9,14,PointTint(stop),Type.Heavy,Align.Right,max:100);
                string status=routeStep==Origins?stop.Site==destination.Site?"Current destination":
                    Phrase("{0} available to load",Game.ReportedSurplus(stop.Site)):ServiceText(stop);
                Text(status,x+59,y+8,13,stop.Low && !stop.Covered && !stop.Truck?accent:quiet,max:r.width-67);
                StockBar(new Rect(x+59,row.yMax-4,r.width-65,2),stop);
            }
            if (pages<=1) return;
            Code(Pair(routePage+1,pages),r.center.x,r.yMax-16,quiet,14,Align.Center);
            if (routePage>0) StationButton(new Rect(r.x,r.yMax-31,84,30),"Previous",Action.SupplyPage,-1,ice);
            if (routePage+1<pages) StationButton(new Rect(r.xMax-84,r.yMax-31,84,30),"Next",Action.SupplyPage,1,ice);
        }
    }
}
