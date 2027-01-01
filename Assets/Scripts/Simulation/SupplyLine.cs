using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The scheduled delivery at the edge of the map.
    public enum Freight { Loading, Outbound, Unloading, Homebound }

    // How a truck comes to a bay and backs in.
    internal static class BayApproach
    {
        // How near the middle of the bay counts as standing in it, and how far out he turns to back in.
        internal const float Reach=1.5f, Distance=8;

        // Keep the same turn-in geometry when the radio order reaches a field truck.
        internal static bool Route(Routes roads,Vector2 from,Site site,Vector2 bay,List<Vector2> path,VehicleSpec hull)
        {
            if (site==null) return roads.YardRoute(from,bay,path,hull);
            if (!roads.TurnFor(bay,out var turn) && !TurnIn(roads,from,site,bay,out turn)) return false;
            if (!roads.Cruise(turn,bay,avoidTrench:true) || !roads.YardRoute(from,turn,path,hull)) return false;
            path.Add(bay);
            return true;
        }

        static bool TurnIn(Routes roads,Vector2 from,Site site,Vector2 bay,out Vector2 turn)
        {
            var center=site.SupplyPoint;
            if (!roads.Face(bay,out var outward))
            {
                // Explicit stops supplied without an authored face.
                var local=Footprint.ToLocal(bay,center,site.Yaw);
                var axis=Mathf.Abs(local.x)>Mathf.Abs(local.y) ? Vector2.right*Mathf.Sign(local.x) : Vector2.up*Mathf.Sign(local.y);
                outward=Footprint.ToWorld(axis,Vector2.zero,site.Yaw);
            }
            // Stagger adjacent turns so the two trucks don't sweep their
            // tails through the same space. Keep the short approach as a fallback.
            var middle=center+outward*Vector2.Dot(bay-center,outward);
            bool stagger=(bay-middle).sqrMagnitude>1 && roads.BayTaken(middle,null);
            for (int i=stagger ? -1 : 0;i<5;i++)
            {
                float sign=i%2==0 ? 1 : -1;
                var axisOut=i<=0 ? outward : (outward+Vector2.Perpendicular(outward)*(sign*(i<=2 ? .75f : 1.5f))).normalized;
                turn=bay+axisOut*(i<0 ? Distance+WheelSteer.TruckRadius : Distance);
                // Backed in, the whole truck has to fit, not just its middle.
                if (!roads.Cruise(turn,bay,avoidTrench:true) || roads.Hits(bay,axisOut,Routes.WreckSize(Role.Hauler)+Vector2.one*.1f)) continue;
                // Pull out wider if a parked cab cuts across the drive into an otherwise open bay.
                if (!roads.ParkedClear(from,turn,Travel.Wheel))
                {
                    var wide=turn+axisOut*Distance;
                    if (roads.ParkedClear(from,wide,Travel.Wheel) && roads.ParkedClear(wide,turn,Travel.Wheel) &&
                        roads.Cruise(from,wide,avoidTrench:true) && roads.Cruise(wide,turn,avoidTrench:true)) turn=wide;
                }
                return true;
            }
            turn=default;
            return false;
        }

        internal static Vector2? Best(Routes roads,Vector2 from,Site site,List<Vector2> bays,
            object owner,RoadUser driver,List<Vector2> missed,List<Vector2> path,out bool busy)
        {
            Vector2? chosen=null;
            busy=false;
            // Sort the twelve possible stops by a lower bound on the whole drive, including backing in.
            System.Span<(Vector2 bay,Vector2 turn,float bound)> options=stackalloc (Vector2,Vector2,float)[bays.Count];
            int count=0;
            for (int slot=0;slot<bays.Count;slot++)
            {
                var bay=bays[slot];
                var turn=bay;
                if (!roads.Free(bay,Travel.Wheel) || site!=null && !TurnIn(roads,from,site,bay,out turn)) continue;
                if (roads.BayTaken(bay,owner,driver) || !roads.ParkedClear(bay,turn,Travel.Wheel,driver) ||
                    site!=null && roads.ApproachTaken(WheelSteer.DockSweep(bay,turn),owner))
                {
                    busy=true;
                    continue;
                }
                float bound=roads.Least(from,turn,driver?.Hull)+roads.Ride(turn,bay,driver?.Hull);
                // A driver who stopped short can retry that spot only if every alternative fails.
                foreach (var last in missed) if ((bay-last).sqrMagnitude<1) bound=float.MaxValue;
                int i=count++;
                while (i>0 && options[i-1].bound>bound) { options[i]=options[i-1]; --i; }
                options[i]=(bay,turn,bound);
            }

            float best=float.PositiveInfinity;
            Vector2 approach=default;
            for (int i=0;i<count && options[i].bound<best;i++)
            {
                var (bay,turn,_)=options[i];
                // After the first usable route, optional searches share the tick's route budget.
                if (!roads.YardRoute(from,turn,path,driver?.Hull,out float cost,optional:best<float.PositiveInfinity)) continue;
                cost+=roads.Ride(turn,bay,driver?.Hull);
                // At the end of it he still has to come round to the bay.
                var into=turn-(path.Count>1 ? path[^2] : from);
                var axis=bay-turn;
                if (axis!=default && into!=default)
                    cost+=WheelSteer.TruckRadius*Mathf.Abs(BattleMath.Atan2(Vector2.Dot(Vector2.Perpendicular(into),axis),Vector2.Dot(into,axis)))*
                        (driver?.Hull.OffRoadPrice ?? 100)/100;
                if (cost>=best) continue;
                // A narrow lane can take a straight truck but leave no room to swing the cab into reverse.
                var side=Vector2.Perpendicular((turn-bay).normalized)*RoadUser.HalfWidth;
                if (!roads.ParkedClear(from,path[0],Travel.Wheel,driver) ||
                    !roads.OpenSegment(turn+side,bay+side,Travel.Wheel,true) ||
                    !roads.OpenSegment(turn-side,bay-side,Travel.Wheel,true)) cost+=2*WheelSteer.TruckRadius;
                if (cost>=best) continue;
                best=cost;
                chosen=bay;
                approach=turn;
            }
            if (chosen is Vector2 pad && site!=null)
                roads.HoldBay(owner,pad,WheelSteer.DockSweep(pad,approach),approach);
            return chosen;
        }
    }

    internal enum SupplyStage : byte { Loading, Delivering, Unloading, Waiting, Blocked }
    internal enum SupplyWait : byte { None, Stocked, Paused, Inbound, Contact, Rendezvous, NoStores }

    // A truck with its own stores works a line, for a player or for the base it belongs to.
    [LanState]
    public sealed class SupplyLine
    {
        public readonly Group Truck, Target;
        public readonly Site Destination;
        // The network runs it with a base's own truck, and picks the next stop after every trip.
        internal readonly bool Convoy;
        // The network sent it for one load. Done, it drives back to where it loaded and is free again; a truck that
        // stayed would take the load straight back aboard.
        internal bool Once, Done;
        public Site Source { get; internal set; }
        internal SupplyStage Stage;
        internal string Why;
        internal Site WaitSite;
        internal Group WaitGroup;
        internal SupplyWait Wait { get; private set; }
        public string Status => Stage switch
        {
            SupplyStage.Loading => Done ? "Returning" : "Loading",
            SupplyStage.Delivering => "Delivering",
            SupplyStage.Unloading => "Unloading",
            SupplyStage.Blocked => "Road blocked",
            _ => "Waiting"
        };
        public int Delivered { get; internal set; }
        // The bay the truck was last sent to on this leg: where it will stop.
        public Vector2? Bay { get; internal set; }
        internal Site BaySite => Stage==SupplyStage.Waiting ? null : Loading ? Source : Destination;
        internal Vector2? Anchor, Apron;
        internal int ClearAt;
        internal string Recipient => Destination!=null ? Destination.Name : Target.Call;
        internal bool Loading;
        internal bool RoadDanger => Wait==SupplyWait.Contact && WaitSite==null && WaitGroup==null;
        internal bool Blocked => Stage==SupplyStage.Blocked;
        internal int RetryAt, BayAt;
        // The bays of this leg it was sent to and never reached, tried last from then on.
        internal readonly List<Vector2> Balked=new(2);
        internal SupplyStage BayLeg;

        // Map tags are short. Build the explanation once, on a change of state.
        static string Tag(string prefix,string name,string suffix="")
        {
            if (string.IsNullOrEmpty(name)) return null;
            int room=32-prefix.Length-suffix.Length;
            return prefix+(name.Length<=room ? name : name.Substring(0,room-1)+"…")+suffix;
        }

        internal bool Set(SupplyStage stage,Site site=null,Group group=null,SupplyWait wait=SupplyWait.None)
        {
            if (Stage==stage && WaitSite==site && WaitGroup==group && Wait==wait) return false;
            Stage=stage;
            WaitSite=site;
            WaitGroup=group;
            Wait=wait;
            string name=site?.Name ?? group?.Call;
            Why=stage switch
            {
                SupplyStage.Waiting => wait switch
                {
                    SupplyWait.Stocked => Tag("",name," stocked"),
                    SupplyWait.Paused => Tag("Road paused to ",name),
                    SupplyWait.Inbound => Tag("Ammo due at ",name),
                    SupplyWait.Contact when RoadDanger => "Enemy covers supply route",
                    SupplyWait.Contact => Tag(site==null ? "Contact near " : "Fighting at ",name),
                    SupplyWait.Rendezvous => Tag("Waiting for ",name),
                    SupplyWait.NoStores => "No spare ammo nearby",
                    _ => null
                },
                SupplyStage.Delivering when group!=null => Tag("Meeting ",name," at halt"),
                SupplyStage.Blocked => Tag("No route to ",name),
                _ => null
            };
            return true;
        }

        // The route passed to it from a truck that was lost.
        internal bool TookOver;
        internal void TakeOver(string call)
        {
            TookOver=true;
            Why??=Tag("Took over from ",call);
        }

        internal SupplyLine(Group truck,Site source,Site destination,Group target,bool loading,bool convoy=false)
        {
            Truck=truck;
            Convoy=convoy;
            Source=source;
            Destination=destination;
            Target=target;
            Loading=loading;
            Stage=loading ? SupplyStage.Loading : SupplyStage.Delivering;
        }
    }

    internal sealed partial class Person
    {
        // Spend the existing quiet period checking the road, a slice at a time. A new assignment or alarm cancels this review.
        internal bool ReviewSupply(Battlefield map,int ticket,int retryAt)
        {
            if (!Mobile || Team.Supply is not { RoadDanger:true, ClearAt:<0 } line ||
                line.Truck.SupplyTicket!=ticket || line.RetryAt!=retryAt) return true;
            var goal=line.Loading ? line.Source.SupplyPoint : Skirmish.SupplyHalt(line.Destination,line.Target);
            if (Fears(goal) is not { } fire || fire.Exposed(goal)) return true;
            // He can still be rolling into cover. Keep the origin of this search, then check the join from here.
            if (!map.Routes.Reviewing) footStart=Position;
            if (map.Routes.NearestReachable(footStart,goal,Travel.Wheel,out var to))
            {
                bypass??=new(12);
                var found=map.Routes.PlanRound(footStart,to,Travel.Wheel,bypass,fire,Driver);
                if (found==null) return false;
                if (!found.Value || !map.Routes.OpenSegment(Position,bypass[0],Travel.Wheel) || !fire.Quiet(Position,bypass,0)) return true;
            }
            line.ClearAt=retryAt;
            return true;
        }
    }

    internal sealed partial class Section
    {
        internal SupplyLine Supply;
    }

    public sealed partial class Skirmish
    {
        // Stores change hands every ten ticks.
        static int FreightRate => Mathf.RoundToInt(Profile.Roster[(int)Role.Hauler].Cargo*FreightInterval/Laws.LoadSeconds);
        internal const float FreightInterval=10*Step;
        internal static float FreightPerSecond => FreightRate/FreightInterval;
        const int TruckRate=15;
        // Who is at a place: whoever stands there makes out even a man lying still in the open.
        internal static float ContestRadius => Laws.Eye.Still;
        internal static bool At(Vector2 who,Vector2 place) => DistanceSquared(who,place)<ContestRadius*ContestRadius;
        internal const int ResumeTicks=200;

        // A fresh threat cancels the all-clear, including while the radio report is on the way.
        internal static int SupplyClearAt(int clearAt,bool danger,int tick)
        {
            if (danger) return -1;
            if (clearAt<0) return tick+ResumeTicks;
            return tick>=clearAt ? 0 : clearAt;
        }

        internal static bool Contested(CommandPost desk,Vector2 at,int tick,bool current=false)
        {
            if (desk.Contacts.Count==0) return false;
            foreach (var contact in desk.Contacts.Values)
                if (!contact.Stats.Unarmed && (!current || desk.IsContact(contact,tick)) && contact.CloseTo(at,tick)) return true;
            return false;
        }

        // A remembered position alone cannot keep a base closed after contact breaks.
        internal static bool Contested(CommandPost desk,Site site,int tick) =>
            site.Capture>0 || Contested(desk,site.Position,tick,current:true);

        internal static bool Contested(CommandPost desk,Group group,int tick) =>
            group.UnderFire || group.Contact || Contested(desk,group.Position,tick);

        public bool Contested(Site site) => Contested(Desk(site.Side),site,Ticks);
        public bool Contested(Group group) => Contested(Desk(group.Side),group,Ticks);

        // Sample the way back to friendly ground, using wheel connectivity
        // rather than planning a route to each candidate.
        internal static Vector2 Standoff(Force force,CommandPost desk,Battlefield map,int tick,
            Vector2 anchor,Vector2 truck,Vector2 pickup)
        {
            Vector2 rear=force.Yard;
            float best=float.PositiveInfinity;
            foreach (var site in force.Sites)
            {
                if (!site.Node || site.Lost || site.Side!=force.Side) continue;
                float distance=DistanceSquared(anchor,site.Position);
                if (distance>=best || Contested(desk,site,tick)) continue;
                best=distance;
                rear=site.Position;
            }
            // If even the yard is under capture, look back along the
            // truck's approach. The yard itself is no longer a refuge.
            bool refuge=best<float.PositiveInfinity;
            var back=((refuge ? rear : truck)-anchor).normalized;
            if (back==Vector2.zero) back=Vector2.left*force.Ahead;
            float length=Mathf.Sqrt(best);
            for (int i=0;i<5;i++)
            {
                float offset=refuge && i==4 ? length : Mathf.Min(length,ContestRadius+6+i*24);
                var point=anchor+back*offset;
                if ((map==null || map.Routes.NearestReachable(truck,point,Travel.Wheel,out point,6)) &&
                    (refuge || DistanceSquared(point,anchor)>=ContestRadius*ContestRadius) &&
                    !Contested(desk,point,tick)) return point;
                if (offset>=length) break;
                if (!refuge) back=Vector2.Perpendicular(back);
            }
            return !Contested(desk,truck,tick) ? truck : pickup;
        }

        public SupplyLine SupplyFor(Group truck) =>
            Registered(truck) ? truck.Supply : null;

        bool SupplyDriverReady(Group truck) => truck is { Role:Role.Hauler } && Orderable(truck) && !Evacuating(truck) &&
            truck.Stats.Cargo>0 && Team(truck) is { Wiped:false, Safe:false, Leader:{ Mobile:true } };

        bool AwaitingPassengers(Group truck) => transporting && SeatsReserved(truck)>0;

        public bool CanHaul(Group truck) => SupplyDriverReady(truck) && !AwaitingPassengers(truck);

        bool DispatchableTruck(Group truck,bool selected)
        {
            if (!SupplyDriverReady(truck) || truck.Supply!=null || truck.Busy) return false;
            // A supply order can supersede an automatic trip, even while it is on the radio.
            if (truck.ActiveOrder && truck.Purpose!=MovePurpose.Service) return false;
            return selected ? !AwaitingPassengers(truck) : !truck.Reserved && truck.Details.Pause!=OrderPause.Helping &&
                SeatsTaken(truck,reserved:transporting)==0 &&
                !Relaying(Desk(truck.Side),truck);
        }

        // Only an explicit assignment may divert a held truck or its passengers.
        internal bool AvailableTruck(Group truck,bool selected=false) =>
            DispatchableTruck(truck,selected) && (selected || !KeptForPickup(truck));

        public bool CanSupplyGroup(Group target)
        {
            if (!Orderable(target) || target.Role==Role.Hauler || target.Stats.Helicopter) return false;
            var team=Team(target);
            return (team.Capacity>0 || target.Stats.StoresFor(target.Equipment)>0) && !team.Wiped && !team.Safe;
        }

        public bool CanSupplyFrom(Site site) => CanSupply(site,pickup:true);

        public bool CanSupplyTo(Site site) => CanSupply(site,pickup:false);

        internal bool CanSupplyTo(int index) => (uint)index<(uint)Sites.Count &&
            CanSupply(Sites[index],pickup:false,listedBy:Own);

        // Pickup and map passes walk the owner's list. Orders still need a membership check.
        bool CanSupply(Site site,bool pickup,Force listedBy=null) => site!=null && site.Node && !site.Lost && site.Host?.Collapsed!=true &&
            (!pickup || !site.Plan.Ring || ReportedStores(site)>Floor(Of(site.Side),site)) &&
            (Of(site.Side)==listedBy || Of(site.Side).Sites.Contains(site));

        // A partly loaded truck already in reach tops up before starting the trip.
        // A shared reserve takes single stores. A missile, a launcher or a charge has to arrive whole.
        internal static int MinimumLoad(Group target)
        {
            if (target is { Stats:{ Raid:true }, ChargeSpent:true }) return DemolitionCost;
            if (target?.Role==Role.AirDefense)
            {
                var (stock,capacity)=target.ReportedAmmo;
                if (stock>=0 && stock<capacity) return target.Stats.RoundCost;
            }
            return target!=null && !target.Stats.Human && target.Stats.Cargo==0
                ? target.ReportedRefillCost>0 ? target.ReportedRefillCost : target.Stats.RoundCost : 1;
        }

        internal bool PickupFirst(int cargo,int capacity,Vector2 at,Site source,Group target) =>
            cargo<MinimumLoad(target) || cargo<capacity && DistanceSquared(at,source.SupplyPoint)<=Of(source.Side).ResupplyReach*Of(source.Side).ResupplyReach;

        // Only a driver within reach can correct an old stock report.
        int SpareStores(Site site,Section driver)
        {
            var owner=Of(site.Side);
            int stock=driver!=null && DistanceSquared(driver.Position,site.SupplyPoint)<=owner.ResupplyReach*owner.ResupplyReach
                ? site.Ammo : ReportedStores(site);
            return Mathf.Max(0,stock-Floor(owner,site));
        }

        bool CanLoad(Site site,Group target,Section driver)
        {
            int spare=SpareStores(site,driver);
            return spare>0 && spare+(driver?.Reserve ?? 0)>=MinimumLoad(target) && !Contested(site);
        }

        // Meet a marching group at its reported halt, from the first quote through dispatch.
        internal static Vector2 SupplyHalt(Site site,Group target) =>
            site?.SupplyPoint ?? (target.EnRoute ? target.Destination : target.Position);

        // A single load comes from a base or a depot: fetched from another post, two posts empty each other in turn.
        internal Site SupplyPickup(Site destination,Group target,Section driver=null,bool single=false)
        {
            single|=driver?.Supply is { Once:true };
            var to=SupplyHalt(destination,target);
            Site closest=null;
            float best=float.PositiveInfinity;
            var owner=Of(destination?.Side ?? target.Side);
            foreach (var site in owner.Sites)
            {
                if (site==destination || single && site.Plan.Ring || !CanSupply(site,pickup:true,listedBy:owner)) continue;
                float distance=(site.SupplyPoint-to).magnitude;
                if (distance>=best) continue;
                if (!CanLoad(site,target,driver))
                {
                    // A loaded truck can start a job even before a pickup opens.
                    if (driver!=null) continue;
                    distance+=Map.Width+Map.Height;
                }
                if (distance<best) { best=distance; closest=site; }
            }
            return closest;
        }

        internal Group SupplyTruck(Site source,Site destination,Group target)
        {
            if (source==null) return null;
            var to=SupplyHalt(destination,target);
            Group closest=null;
            float best=float.PositiveInfinity;
            float leg=(source.SupplyPoint-to).magnitude;
            int minimum=MinimumLoad(target);
            int? surplus=null;
            foreach (var g in Desk(source.Side).Units)
            {
                if (!AvailableTruck(g)) continue;
                var (stock,capacity)=g.ReportedSupply;
                float distance=PickupFirst(stock,capacity,g.Position,source,target)?
                    (g.Position-source.SupplyPoint).magnitude+leg:(g.Position-to).magnitude;
                if (stock<minimum)
                {
                    surplus??=ReportedSurplus(source);
                    if (stock+surplus.Value<minimum) distance+=Map.Width+Map.Height;
                }
                if (distance<best) { best=distance; closest=g; }
            }
            return closest;
        }

        internal SupplyLine Serving(Site site,Group target)
        {
            foreach (var g in Desk(site?.Side ?? target.Side).Units)
                if (g.Supply is SupplyLine { Convoy:false, Done:false } line && line.Destination==site && line.Target==target && SupplyDriverReady(g))
                    return line;
            return null;
        }

        // A suggested delivery can become redundant while waiting for the host.
        // Explicit Follow and Replace orders can still serve a stocked stop.
        internal bool CurrentDelivery(Site source,Site site,Group target)
        {
            if (site!=null)
            {
                if (!CanSupplyTo(site) || site==Of(site.Side).Sites[0] || site.Priority==Urgency.Paused) return false;
                int stock=ReportedStores(site);
                if (stock<0 || stock>=site.Goal) return false;
                if (SupplyNetwork.Pending(site)>0) return false;
            }
            else if (!CanSupplyGroup(target) || target.Reports.IsEmpty || target.ReportedAt<0 || target.LostAt>=0 ||
                target.ReportedSupply.stock<0 || !NeedsStores(target)) return false;
            return Serving(site,target)==null && SupplyPickup(site,target)==source;
        }

        internal const string NoFreeTruckHelp="No free truck. Choose Support → Supply truck or reassign one in Supply.";

        // Repeated requests inspect the original route. Only a deliberately
        // selected truck may leave another job or break Hold.
        internal string SendTruck(Site site,Group target,Group selected,out SupplyLine route)
        {
            route=null;
            if ((site==null)==(target==null) || (site!=null ? !CanSupplyTo(site) : !CanSupplyGroup(target)))
                return "Choose a friendly supply site or unit";
            if (site?.Priority==Urgency.Paused) return "Resume this road before sending a truck";
            route=selected==null?Serving(site,target):SupplyFor(selected);
            if (route is { Done:false } && route.Destination==site && route.Target==target) return null;
            route=null;
            var source=SupplyPickup(site,target);
            if (source==null) return "You need another base or depot to load from";
            var truck=selected??SupplyTruck(source,site,target);
            if (truck==null) return NoFreeTruckHelp;
            string error=AssignSupply(truck,source,site,target);
            if (error==null) route=SupplyFor(truck);
            return error;
        }

        // Preview and assignment use only what has reached headquarters.
        internal SupplyWait DispatchWait(Site destination,Group target,bool loading)
        {
            if (destination?.Priority==Urgency.Paused) return SupplyWait.Paused;
            bool stocked=destination!=null ? ReportedStores(destination)>=destination.Goal : !loading && !NeedsStores(target);
            return stocked ? SupplyWait.Stocked : SupplyWait.None;
        }

        public string AssignSupply(Group truck,Site source,Site destination=null,Group target=null)
        {
            if (!CanHaul(truck)) return "Select an available supply truck";
            if (!CanSupplyFrom(source) || source.Side!=truck.Side) return "Choose a friendly base, depot or stocked outpost";
            if ((destination==null)==(target==null)) return "Choose one site or unit to supply";
            if (destination!=null && (!CanSupplyTo(destination) || destination.Side!=truck.Side || destination==source))
                return "Choose a different friendly base, depot or outpost";
            if (target!=null && (target.Side!=truck.Side || !CanSupplyGroup(target)))
                return "Choose a friendly unit that carries ammo";

            StartSupply(truck,source,destination,target);
            StopSupplyTravel(Team(truck),"Supply wait");
            return null;
        }

        void StartSupply(Group truck,Site source,Site destination,Group target,bool convoy=false)
        {
            var s=Team(truck);
            SetSupply(s,new SupplyLine(truck,source,destination,target,
                PickupFirst(s.Reserve,s.Capacity,s.Position,source,target),convoy));
            // The board is also usable while paused. Show a known wait
            // immediately, without sending the driver or advancing the clock.
            var line=s.Supply;
            var wait=DispatchWait(destination,target,line.Loading);
            if (wait!=SupplyWait.None) line.Set(SupplyStage.Waiting,destination,target,wait);
        }

        // A parked truck needs no radio round trip. Cancel outstanding travel,
        // including a retry or an order that has not reached the driver yet.
        void StopSupplyTravel(Section team,string reason)
        {
            var truck=Desk(team.Side).Units[team.Id];
            if (truck.Order==Intent.SupplyWait && team.AwaitingOrder(truck)) return;
            if (team.Holding || team.Leader.TravelPending || team.InboundOrder || team.AwaitingOrder(truck))
                Transmit(team,Intent.SupplyWait,team.Position,reason);
        }

        // A truck can be assigned and freed again on the same paused tick.
        void SetSupply(Section s,SupplyLine line)
        {
            if (s.Supply==line) return;
            if (s.Supply!=null) Map.Routes.LeaveBay(s.Supply);
            SupplyNetwork.ChangeDriver(s,line?.Destination);
            var truck=(line??s.Supply).Truck;
            truck.SupplyTicket=++Of(s.Side).LastTicket;
            truck.Supply=s.Supply=line;
        }

        // Route previews must use the same reserve floor as a real pickup,
        // but only the stock that has reached headquarters.
        internal int ReportedSurplus(Site source) =>
            CanSupplyFrom(source) ? SpareStores(source,null) : 0;

        public void CancelSupply(Group truck)
        {
            if (SupplyFor(truck)==null) return;
            var team=Team(truck);
            SetSupply(team,null);
            StopSupplyTravel(team,"End supply");
        }

        void ReleaseStop(SupplyLine line)
        {
            line.Apron=line.Anchor=line.Bay=null;
            line.RetryAt=Ticks;
            Map.Routes.LeaveBay(line);
        }

        void StandBy(Section s,SupplyLine line,SupplyWait wait,Site site=null,Group group=null)
        {
            // A single load does not wait around for something to do.
            if (line.Once && wait is SupplyWait.Stocked or SupplyWait.Inbound or SupplyWait.NoStores or SupplyWait.Paused)
            {
                line.Done=true;
                return;
            }
            if (!line.Set(SupplyStage.Waiting,site,group,wait)) return;
            ReleaseStop(line);
            StopSupplyTravel(s,"Supply wait");
        }

        internal static bool NeedsStores(Group group)
        {
            var (stock,capacity)=group.ReportedSupply;
            if (stock>=0 && stock<capacity) return true;
            if (group.Stats.Human) return false;
            if (group.ReportedRefillCost>0) return true;
            var rounds=group.ReportedAmmo;
            return rounds.stock>=0 && rounds.stock<rounds.capacity;
        }

        internal bool ContactAtStop(Site site,Group target,Site pickup,Vector2 anchor,out Site danger)
        {
            danger=pickup!=null && Contested(pickup) ? pickup : site!=null && Contested(site) ? site : null;
            return danger!=null || target!=null && pickup==null &&
                (Contested(target) || target.EnRoute && Contested(Desk(target.Side),anchor,Ticks));
        }

        Vector2 SupplyCover(Section s,Sighting threat)
        {
            var home=s.Company.Yard;
            float Cost(Vector2 at) => Covers(threat,at,s.Stats.Eye) || Watched(s,at) ? float.PositiveInfinity :
                Map.Routes.Least(s.Position,at,s.Vehicle)+s.Leader.TurnRoad(at-s.Position);
            if (Nearest(s.Position,s.Position,threat.Position,Travel.Wheel,Cost) is Vector2 cover) return cover;
            // On open ground drive across the gun's line of sight toward the friendly flank.
            var across=Vector2.Perpendicular((s.Position-threat.Position).normalized);
            if (Vector2.Dot(across,home-s.Position)<0) across=-across;
            var flank=Map.Size.Clamp(s.Position+across*threat.CoverageIn(Map,Ticks));
            if (Map.Routes.NearestReachable(s.Position,flank,Travel.Wheel,out var stop) && Cost(stop)<float.PositiveInfinity) return stop;
            return Nearest(s.Position,home,threat.Position,Travel.Wheel,Cost) ?? s.Position;
        }

        Sighting? SupplyThreat(Section s)
        {
            bool Danger(Sighting seen) => Endangers(seen,s) && Covers(seen,s.Position,s.Stats.Eye);
            if (s.Leader.Seen is Sighting own && Danger(own)) return own;
            foreach (var seen in Desk(s.Side).Contacts.Values)
                if (Danger(seen)) return seen;
            return null;
        }

        bool SupplyRoadClosed(Section s,SupplyLine line,Vector2 goal,bool holding)
        {
            if (s.Leader.Fears(goal) is not { } fire) return false;
            if (fire.Exposed(goal)) return true;
            if (!holding) return !s.Leader.SupplyRoad(Map,fire);
            // A covered crossing can outlast the quiet period. Check from here without sending the truck back into it.
            if (!line.RoadDanger || line.ClearAt>0 || fire.Quiet(s.Position,goal)) return false;
            if (Ticks<line.RetryAt) return true;
            line.RetryAt=Ticks+ResumeTicks;
            Map.Routes.Enqueue(s.Leader,line.RetryAt,Map,underWay:true,supplyTicket:line.Truck.SupplyTicket);
            return true;
        }

        // A route that passed on from a truck armour or aircraft destroyed. While one is reported covering the road, and
        // until none has for as long as the drive takes, the truck that took over waits where it loads, with its load.
        bool Hunted(Section s,SupplyLine line)
        {
            var site=line.Destination;
            if (!line.TookOver || site==null || Ticks>=site.HuntedUntil) return false;
            var from=line.Source.SupplyPoint;
            if (Stalked(s.Side,from,site.SupplyPoint)) site.HuntedUntil=Ticks+DriveTicks(s.Vehicle,from,site.SupplyPoint);
            return !line.Loading && DistanceSquared(s.Position,from)<(float)s.Company.ResupplyReach*s.Company.ResupplyReach;
        }

        static int DriveTicks(VehicleSpec truck,Vector2 from,Vector2 to) =>
            Mathf.RoundToInt(truck.DriveTime(Vector2.Distance(from,to))*Production.TicksPerSecond);

        // Armour or an aircraft on report has a truck on this stretch under its guns.
        bool Stalked(int side,Vector2 from,Vector2 to)
        {
            float way=Vector2.Distance(from,to);
            var desk=Desk(side);
            foreach (var seen in desk.Contacts.Values)
            {
                if (!(seen.Armored || seen.Airborne) || !seen.Located(Ticks) || desk.Surrendered(seen.Key) ||
                    !Person.FiringPlatform(seen.Stats,seen.Airborne)) continue;
                for (float left=way;;left-=40)
                {
                    if (Covers(seen,Vector2.MoveTowards(to,from,Mathf.Max(0,left)),Profile.Convoy.Eye)) return true;
                    if (left<=0) break;
                }
            }
            return false;
        }

        bool WaitForSupply(Section s,SupplyLine line,Vector2 anchor)
        {
            var target=line.Target;
            // On the way back from a single load, a fight where it unloaded is behind the truck.
            var site=line.Done ? null : line.Destination;
            bool unloading=site!=null && line.Stage==SupplyStage.Unloading && !s.Leader.TravelPending &&
                line.Bay is Vector2 bay && DistanceSquared(s.Position,bay)<=BayApproach.Reach*BayApproach.Reach;
            // An empty truck still loads at a quiet pickup, so it is ready
            // when the group needs stores or the fighting ends.
            bool fighting=ContactAtStop(unloading?null:site,target,line.Loading?line.Source:null,anchor,out var unsafeSite);
            // Keep the quiet period even if a stocked report intervenes.
            bool holding=line.ClearAt!=0 && line.Stage==SupplyStage.Waiting && line.Bay.HasValue;
            var goal=line.Loading ? line.Source.SupplyPoint : anchor;
            // Keep the stop through its quiet period, including a pause or a squad walking back for stores.
            bool checkRoad=!fighting && (line.ClearAt==0 || line.RoadDanger);
            var threat=checkRoad ? SupplyThreat(s) : null;
            bool road=!fighting && Hunted(s,line) || threat!=null || checkRoad && SupplyRoadClosed(s,line,goal,holding);
            line.ClearAt=SupplyClearAt(line.ClearAt,fighting || road,Ticks);
            if (line.ClearAt==0)
            {
                if (target!=null && !line.Loading && !NeedsStores(target))
                {
                    StandBy(s,line,SupplyWait.Stocked,group:target);
                    return true;
                }
                if (!holding) return false;
                ReleaseStop(line);
                Desk(s.Side).LogAt(Ticks,DeskUpdate.Info,$"{s.Call} / resuming supply to {line.Recipient}",false,line.Truck.Position,unit:s.Id);
                return false;
            }

            // Resuming a paused site route can land in its quiet period.
            var danger=road ? null : unsafeSite ?? site;
            var group=!road && danger==null ? target : null;
            if (holding && (!fighting && !road || line.WaitSite==danger && line.WaitGroup==group &&
                (threat==null || s.Leader.TravelPending || s.AwaitingOrder(line.Truck) || Ticks<line.RetryAt))) return true;
            ReleaseStop(line);
            line.Set(SupplyStage.Waiting,danger,group,SupplyWait.Contact);
            var point=s.Position;
            if (threat is Sighting gun)
            {
                point=SupplyCover(s,gun);
                line.RetryAt=Ticks+ResumeTicks;
            }
            else if (unsafeSite==null && fighting || Contested(Desk(s.Side),point,Ticks) ||
                unsafeSite is { Capture:>0 } && DistanceSquared(point,unsafeSite.Position)<ContestRadius*ContestRadius)
                point=Standoff(s.Company,Desk(s.Side),Map,Ticks,unsafeSite?.SupplyPoint ?? anchor,s.Position,line.Source.SupplyPoint);
            line.Bay=point;
            if (DistanceSquared(point,s.Position)<=BayApproach.Reach*BayApproach.Reach)
                StopSupplyTravel(s,"Supply wait");
            // A driver who sees the gun needn't wait for his own report to come back over the radio.
            else if (threat==null || s.Leader.Seen?.Key!=threat.Value.Key ||
                s.AwaitingOrder(line.Truck) || !s.Leader.Leave(Map,point,Ticks))
                Transmit(s,Intent.Supply,point,road ? line.Why : "Supply");
            if (!holding) Desk(s.Side).LogAt(Ticks,DeskUpdate.HoldingBack,$"{s.Call} / holding back from {line.Recipient}",true,line.Truck.Position,unit:s.Id);
            return true;
        }

        void LostTruck(Section s,SupplyLine line)
        {
            SetSupply(s,null);
            // Its base sends for another one.
            if (line.Convoy) return;
            Desk(s.Side).LogAt(Ticks,DeskUpdate.TruckLost,$"{s.Call} lost / supply to {line.Recipient} stopped",true,line.Truck.Position,unit:s.Id);
            // The review sends another if the post is still short.
            if (line.Once) return;
            var site=line.Destination;
            var target=line.Target;
            if (site!=null && Stalked(s.Side,s.Position,s.Position))
                site.HuntedUntil=Ticks+DriveTicks(s.Vehicle,line.Source.SupplyPoint,site.SupplyPoint);
            if (site!=null ? !CanSupplyTo(site) : !CanSupplyGroup(target)) return;
            var source=SupplyPickup(site,target);
            var truck=SupplyTruck(source,site,target);
            if (truck==null || AssignSupply(truck,source,site,target)!=null) return;

            var next=truck.Supply;
            next.TakeOver(s.Call);
            // A later section can get its distribution turn in this same tick.
            next.RetryAt=Ticks+10;
            Desk(s.Side).LogAt(Ticks,DeskUpdate.Info,$"{truck.Call} / took over supply to {line.Recipient} from {s.Call}",false,truck.Position,unit:truck.Id);
        }

        void AdvanceSupply(Section s,SupplyLine line,System.Span<(int issued,int nextDry)> draws)
        {
            if (s.Wiped || !s.Leader.Mobile) { LostTruck(s,line); return; }
            if (line.Bay==null && !line.Blocked && Ticks<line.RetryAt) return;
            var site=line.Destination;
            var target=line.Target;
            var recipient=target==null ? null : Team(target);
            if (site!=null ? !CanSupplyTo(site) : recipient.Wiped || recipient.Safe)
            {
                SetSupply(s,null);
                StopSupplyTravel(s,"End supply");
                if (line.Convoy) return;
                Desk(s.Side).LogAt(Ticks,DeskUpdate.LineLost,$"{s.Call} / Supply line lost",true,
                    line.Truck.ReportedAt>=0 ? line.Truck.Position : null,line.Truck.ReportedAt>=0 ? line.Truck.ReportedAt : Ticks,unit:s.Id);
                return;
            }
            // A new truck owns its route immediately, but must clear the entry lane first.
            if (line.Truck.Issued==0 && s.MembersInTransit) return;
            if (line.Done)
            {
                var back=line.Source;
                line.Loading=back!=null;
                if (back!=null && CanSupplyFrom(back) && (WaitForSupply(s,line,back.SupplyPoint) ||
                    !SupplyStop(s,line,back,back.SupplyPoint,s.Company.ResupplyReach,SupplyStage.Loading))) return;
                SetSupply(s,null);
                StopSupplyTravel(s,"End supply");
                return;
            }
            // The first truck through opens the road to a forward base, whatever it could load.
            bool opens=line.Convoy && site.Type==Works.ForwardBase && !site.Opened;
            // A base's own truck doesn't leave for a handful of stores.
            int least=line.Convoy && s.Reserve==0 ? MinimumShipment : 1;
            if (site!=null && (site.Priority==Urgency.Paused || site.Goal-site.Ammo<least && !opens))
            {
                // Between trips a base's own truck waits where it loads.
                if (line.Convoy && !SupplyStop(s,line,line.Source,line.Source.SupplyPoint,s.Company.ResupplyReach,SupplyStage.Loading)) return;
                StandBy(s,line,site.Priority==Urgency.Paused ? SupplyWait.Paused : SupplyWait.Stocked,site);
                return;
            }

            var anchor=SupplyHalt(site,target);
            // Keep a working pickup for this leg only. Recheck it on a loss,
            // an empty shelf or a warning, even while the truck is driving.
            var source=line.Source;
            if (line.Loading && (line.Stage!=SupplyStage.Loading || !CanSupplyFrom(source) || !CanLoad(source,target,s)))
            {
                source=!line.Convoy ? SupplyPickup(site,target,s) : CanSupplyFrom(source) && CanLoad(source,target,s) ? source : null;
                if (source!=line.Source && s.Reserve>=MinimumLoad(target)) line.Loading=false;
                else if (source!=null && line.Source!=source)
                {
                    ReleaseStop(line);
                    line.Balked.Clear();
                    line.Source=source;
                }
            }
            bool waiting=WaitForSupply(s,line,anchor);
            if (waiting && (site!=null || s.Leader.TravelPending || s.Reserve==0 || s.AwaitingOrder(line.Truck))) return;
            // Keep the pickup until everyone boards. WaitForSupply can still order a retreat.
            if (!waiting && AwaitingPassengers(line.Truck)) return;

            int want=!line.Loading || site==null ? s.Capacity : Mathf.Min(s.Capacity,site.Goal-site.Ammo-SupplyNetwork.Pending(site,line,promised:false));
            if (opens && (source==null || want<least)) line.Loading=false;
            if (line.Loading && !waiting)
            {
                if (want<least) { StandBy(s,line,SupplyWait.Inbound,site); return; }
                if (source==null) { StandBy(s,line,SupplyWait.NoStores); return; }
                if (!SupplyStop(s,line,source,source.SupplyPoint,s.Company.ResupplyReach,SupplyStage.Loading)) return;
                int minimum=Floor(s.Company,source);
                int available=source.Ammo-minimum;
                if (s.Reserve<want)
                {
                    Transfer(ref source.Ammo,ref s.Reserve,want,Mathf.Min(available,FreightRate));
                    s.BeginTransfer(Ticks);
                    ReportStock(s.Company,source);
                }
                line.Set(SupplyStage.Loading);
                line.Loading=s.Reserve<want && source.Ammo>minimum;
                line.Anchor=null;
                return;
            }

            // Reports decide travel. A parked truck can still hand over stores
            // to the actual recipient alongside it, even on standby.
            int before=s.Reserve;
            if (site!=null)
            {
                if (!SupplyStop(s,line,site,site.SupplyPoint,s.Company.ResupplyReach,SupplyStage.Delivering)) return;
                if (line.Convoy) site.Opened=true;
                // Keep room for what the post's own runners are carrying back.
                int goal=site.Goal-site.RunnerCarry;
                if (site.Ammo>=goal) { StandBy(s,line,SupplyWait.Inbound,site); return; }
                Transfer(ref s.Reserve,ref site.Ammo,goal,FreightRate);
                ReportStock(s.Company,site);
            }
            else
            {
                int reach=s.Company.TruckReach;
                if (!waiting && !SupplyStop(s,line,null,anchor,reach,SupplyStage.Delivering)) return;
                bool vehicle=!recipient.Stats.Human;
                if (DistanceSquared(s.Position,recipient.Position)>reach*reach || !recipient.Leader.Mobile ||
                    vehicle && (recipient.Leader.TravelPending || !recipient.Leader.CanReceiveFrom(s.Leader,Ticks)))
                {
                    if (!waiting) line.Set(SupplyStage.Waiting,group:target,wait:SupplyWait.Rendezvous);
                    return;
                }
                if (ReceiveTruckStores(recipient,ref s.Reserve,TruckRate,true,ref draws[recipient.Id].issued)==0)
                {
                    if (waiting) return;
                    line.Loading=vehicle ? s.Reserve<recipient.Leader.VehicleRefillCost :
                        recipient.NextPiece() is { } p && s.Reserve<p.PieceCost;
                    if (!line.Loading) StandBy(s,line,SupplyWait.Stocked,group:target);
                    return;
                }
                if (vehicle) recipient.BeginTransfer(Ticks);
            }
            line.Delivered+=before-s.Reserve;
            if ((line.Convoy || line.Once) && (s.Reserve==0 || site.Ammo>=site.Goal-site.RunnerCarry))
            {
                // The army at home answers a load from the main base handed over at a forward base with supplies.
                int sent=site.Type==Works.ForwardBase && line.Source==s.Company.Sites[0] ? Shipment*line.Delivered/Load : 0;
                s.Company.Supplies+=sent;
                Desk(s.Side).LogAt(Ticks,DeskUpdate.Delivery,site.Name+(sent>0 ? $"  +{sent} supplies" : "")+$"  +{line.Delivered} ammo",false,site.Position);
                line.Delivered=0;
                line.Done=line.Once;
            }
            s.BeginTransfer(Ticks);
            if (!waiting) line.Set(SupplyStage.Unloading);
            line.Loading=s.Reserve==0;
        }

        const float BaySpacing=7;
        readonly List<Vector2> dock=new(12), dockRoute=new(16);

        // Three bays on each face, rear first to break ties between routes.
        // The rear is the side towards the home yard, turned
        // away from the nearest hostile base headquarters has had reported.
        // Bays in a trench or across the door are left out; whether one is
        // free and reachable right now is for the truck to find out.
        internal void Bays(Force f,Site site,List<Vector2> bays)
        {
            bays.Clear();
            var center=site.SupplyPoint;
            var safe=f.Sites[0].Position-center;
            safe=safe.sqrMagnitude>1 ? safe.normalized : Vector2.zero;
            float nearest=float.PositiveInfinity;
            var threat=center;
            foreach (var (known,_) in Desk(f.Side).KnownBases.Values)
            {
                float d=(known-center).sqrMagnitude;
                if (d<nearest) { nearest=d; threat=known; }
            }
            if (nearest>1 && nearest<float.PositiveInfinity) safe+=(center-threat).normalized*.75f;
            if (safe.sqrMagnitude<.01f) safe=Vector2.left*f.Ahead;
            var back=Footprint.ToWorld(Vector2.down,Vector2.zero,site.Yaw);
            var right=Vector2.Perpendicular(back);
            var plan=site.SupplyPlan;
            bool main=site==f.Sites[0];
            float standoff=Routes.WreckSize(Role.Hauler).magnitude+.1f;
            int used=0;
            for (int rank=0;rank<4;rank++)
            {
                int face=-1;
                float top=float.NegativeInfinity;
                for (int k=0;k<4;k++)
                {
                    if ((used&(1<<k))!=0) continue;
                    float score=Vector2.Dot(Normal(k),safe);
                    if (score>top) { top=score; face=k; }
                }
                used|=1<<face;
                float edge=main ? plan.MainApron : plan.Edge(face);
                var normal=Normal(face);
                var along=Vector2.Perpendicular(normal);
                for (int slot=0;slot<3;slot++)
                {
                    var bay=center+normal*(edge+standoff)+along*((slot==2 ? -1 : slot)*BaySpacing);
                    if (!Map.Size.Inside(bay,2) || Map.Routes.InTrench(bay) ||
                        site.Host!=null && DistanceSquared(bay,site.Host.Door)<25) continue;
                    Map.Routes.MarkFace(bay,normal);
                    bays.Add(bay);
                }
            }
            Vector2 Normal(int k) => k switch { 0=>back, 1=>right, 2=>-back, _=>-right };
        }

        // Without a truck origin, show an available bay in safety order.
        // A truck on the job reports its own choice in SupplyLine.Bay.
        public bool DropPoint(Site site,out Vector2 bay)
        {
            bay=default;
            if (site==null || site.Side!=Viewer || !Of(site.Side).Sites.Contains(site)) return false;
            Bays(Of(site.Side),site,dock);
            foreach (var candidate in dock)
            {
                if (!Map.Routes.Free(candidate,Travel.Wheel) || Map.Routes.BayTaken(candidate,null)) continue;
                bay=candidate;
                return true;
            }
            return false;
        }

        // Where a base's new truck stands: backed up to the free loading bay nearest its road, ready to drive out.
        internal bool LoadingBay(Force f,Site from,Vector2 road,out Vector2 bay,out Vector2 outward)
        {
            bay=outward=default;
            float nearest=float.PositiveInfinity;
            Bays(f,from,dock);
            foreach (var at in dock)
            {
                float distance=DistanceSquared(at,road);
                if (distance>=nearest || !Map.Routes.Face(at,out var front) || !Map.Routes.Free(at,Travel.Wheel) ||
                    !Map.Routes.Cruise(at,at+front*BayApproach.Distance,avoidTrench:true) || Map.Routes.Hits(at,front,Routes.WreckSize(Role.Hauler)) ||
                    Map.Routes.BayTaken(at,null) || f.Inbound.Reserved(at,4) || HullBlocked(Role.Hauler,at,at,front)) continue;
                (nearest,bay,outward)=(distance,at,front);
            }
            return nearest<float.PositiveInfinity;
        }

        bool SupplyStop(Section s,SupplyLine line,Site stop,Vector2 at,int reach,SupplyStage leg)
        {
            // A bay cannot have been missed before the driver heard where to go.
            if (s.AwaitingOrder(line.Truck)) return false;
            // A stationary truck can serve a moving group alongside it.
            // A building accepts a delivery only from an actual docking spot.
            const float tolerance=BayApproach.Reach;
            bool baysReady=false;
            if (line.Apron is Vector2 apron && line.BayLeg==leg)
            {
                if (s.Leader.Walking && s.Destination!=apron)
                {
                    // A radio delay may have let a teammate take the stop.
                    ReleaseStop(line);
                }
                else
                {
                    Map.Routes.HoldBay(line,apron);
                    if (s.Leader.Walking) return false;
                }
            }
            if (stop==null)
            {
                if (!s.Leader.TravelPending)
                {
                    if (DistanceSquared(s.Position,line.Target.Position)<=reach*reach)
                    {
                        Map.Routes.LeaveBay(line);
                        return true;
                    }
                    if (DistanceSquared(s.Position,at)<=reach*reach)
                    {
                        line.Set(SupplyStage.Waiting,group:line.Target,wait:SupplyWait.Rendezvous);
                        return false;
                    }
                }
                // Ignore small report changes only while driving. A parked truck must be within reach.
                else if (line.Anchor is Vector2 sent && DistanceSquared(sent,at)<=20*20)
                {
                    line.Set(leg,group:line.Target.EnRoute ? line.Target : null);
                    if (line.Bay is Vector2 held) Map.Routes.HoldBay(line,held);
                    return false;
                }
            }
            else if (!s.Leader.TravelPending && DistanceSquared(s.Position,at)<=reach*reach)
            {
                if (line.BayLeg!=leg || !line.Bay.HasValue)
                {
                    Bays(s.Company,stop,dock);
                    baysReady=true;
                    foreach (var point in dock)
                    {
                        if (DistanceSquared(s.Position,point)>tolerance*tolerance ||
                            Map.Routes.BayTaken(point,line,s.Leader.Driver)) continue;
                        line.Apron=null;
                        line.Bay=point;
                        line.BayLeg=leg;
                        break;
                    }
                }
                if (line.BayLeg==leg && line.Bay is Vector2 pad &&
                    DistanceSquared(s.Position,pad)<=tolerance*tolerance)
                {
                    Map.Routes.HoldBay(line,pad);
                    return true;
                }
            }
            if (stop!=null && s.Leader.Walking && DistanceSquared(s.Destination,at)<=reach*reach)
            {
                if (line.Bay is Vector2 held && line.BayLeg==leg) Map.Routes.HoldBay(line,held);
                return false;
            }
            if (Ticks<line.RetryAt) return false;
            line.RetryAt=Ticks+40;
            if (line.BayLeg!=leg) { line.BayLeg=leg; line.Bay=null; line.Balked.Clear(); }
            // Sent to a bay five seconds ago or more and stopped short of it.
            else if (line.Bay is Vector2 missed && Ticks-line.BayAt>=100)
            {
                if (line.Balked.Contains(missed)) line.Balked.Clear();
                line.Balked.Add(missed);
            }
            if (stop!=null)
            {
                if (!baysReady) Bays(s.Company,stop,dock);
                for (int i=dock.Count-1;i>=0;--i)
                    if (!OpenBay(s,dock[i],at,reach)) dock.RemoveAt(i);
                if (BayApproach.Best(Map.Routes,s.Position,stop,dock,line,s.Leader.Driver,line.Balked,dockRoute,out bool busy) is Vector2 bay)
                {
                    SendToBay(s,line,bay,leg);
                    return false;
                }
                if (busy && Map.Routes.WaitApron(line,s.Leader.Driver,s.Position,stop.SupplyPoint,out var point,this,s))
                {
                    line.Bay=null;
                    line.Apron=point;
                    line.Set(SupplyStage.Blocked,stop);
                    if (DistanceSquared(point,s.Position)>tolerance*tolerance)
                        Transmit(s,Intent.Supply,point,"Supply");
                    return false;
                }
            }
            // Only a moving group lacks fixed receiving points.
            if (stop==null)
            {
                float start=BattleMath.Atan2(s.Position.y-at.y,s.Position.x-at.x);
                for (int i=0;i<16;++i)
                {
                    float angle=start+((i+1)/2)*(i%2==0 ? 1 : -1)*Mathf.PI/8;
                    var near=at+new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*(reach-4);
                    if (!Map.Routes.NearestReachable(s.Position,near,Travel.Wheel,out var bay,3) ||
                        Contested(Desk(s.Side),bay,Ticks) || Map.Routes.BayTaken(bay,line,s.Leader.Driver) ||
                        !OpenBay(s,bay,at,reach)) continue;
                    line.Anchor=at;
                    SendToBay(s,line,bay,leg);
                    return false;
                }
            }
            line.Apron=line.Bay=null;
            Map.Routes.LeaveBay(line);
            if (line.Set(SupplyStage.Blocked,stop,stop==null ? line.Target : null))
                Desk(s.Side).LogAt(Ticks,DeskUpdate.RoadBlocked,$"{s.Call} / no road to {stop?.Name ?? line.Target.Call}",true,line.Truck.Position,unit:s.Id);
            return false;
        }

        internal bool ApronClear(Section assigned,in Routes.Strip area) =>
            !DeliveryLane(area.Center,Routes.WreckSize(Role.Hauler).magnitude) &&
            (assigned==null || !Taken(assigned,area));

        bool OpenBay(Section s,Vector2 bay,Vector2 at,int reach)
        {
            // It backs up to the stop, so it stands in line with it.
            return DistanceSquared(bay,at)<=reach*reach && !s.Company.Inbound.Reserved(bay,4) &&
                !Taken(s,new Routes.Strip(bay,(bay-at).normalized,Routes.WreckSize(s)));
        }

        void SendToBay(Section s,SupplyLine line,Vector2 bay,SupplyStage leg)
        {
            line.Set(leg,group:leg==SupplyStage.Delivering && line.Target?.EnRoute==true ? line.Target : null);
            line.Apron=null;
            if (line.Bay!=bay) line.BayAt=Ticks;
            line.Bay=bay;
            Map.Routes.HoldBay(line,bay);
            Transmit(s,Intent.Supply,bay,"Supply");
        }
    }
}
