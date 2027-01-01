using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Trucks drive in from the side's own map edge to its main yard. The lane
    // from the edge to the yard is kept clear. The clock runs from the start.
    public sealed class DeliverySchedule : IPasser
    {
        public const int First = (TravelTicks+UnloadTicks)/Production.TicksPerSecond;
        public const int Period = 45, Stores = 120, Recruits = 3, StoresPerSeat = 10;
        // Rounds for small arms come with every load, up to what the yard's shelves hold.
        internal const int Rounds=360, YardRounds=2400;
        public static int FirstRecruits => Profile.Roster[(int)Role.Line].Personnel;
        // Two squads' worth of beds at headquarters. A truck brings people for a quarter of all beds.
        internal static int YardBeds => 2*FirstRecruits;
        // Pack supplies into spare seats. Spending or refunds cannot change a truck already on the road.
        internal (int recruits,int supplies) Trip { get; private set; }
        internal (int recruits,int supplies) NextLoad(Force force)
        {
            if (Visible && Loaded) return Trip;
            int draft=force?.Draft ?? Recruits;
            int seats=Deliveries==0 ? FirstRecruits : draft;
            int recruits=force==null ? seats : Mathf.Clamp(force.Beds-force.ReserveUsed,0,seats);
            return (recruits,SuppliesFor(recruits,draft)+WaitingStores(Fleet));
        }
        internal static int SuppliesFor(int recruits,int draft=Recruits) => Stores+Mathf.Max(0,draft-recruits)*StoresPerSeat;
        // The single lane sets the pace once three trucks share it. Each further
        // truck waits its turn long enough to load more, so it still earns its price.
        internal const int PacedFleet=3, StoresPerWait=10;
        internal static int WaitingStores(int fleet) => StoresPerWait*Mathf.Max(0,fleet-PacedFleet);
        internal float StoresPerSecond(int fleet) => (Stores+WaitingStores(fleet))/(float)IntervalFor(fleet);
        // The eleven-second slot includes the approach outside the mist.
        internal const int TravelTicks = VehicleLibrary.DeliveryTravelTicks, UnloadTicks = VehicleLibrary.DeliveryUnloadTicks;
        readonly Vector2 gate, bay, terminus, laneCenter, laneHalf;
        internal (Vector2 gate,Vector2 bay) FreightLane => (gate,bay);
        int tick, due=First*Production.TicksPerSecond, last=-10000;
        // One truck at a time has the lane, there and back. More trucks than fill it only bring bigger loads.
        [LanLocal("Fixed by the surveyed lane and the delivery timetable")]
        readonly int legTicks;
        int LaneSeconds => (2*Mathf.Max(TravelTicks,legTicks)+UnloadTicks)/Production.TicksPerSecond+1;
        public int Fleet { get; internal set; }=1;
        internal readonly float ForceShare;
        internal int IntervalFor(int fleet)
        {
            int seconds=Mathf.Max(LaneSeconds,fleet switch { 1=>Period,2=>36,_=>34-fleet });
            return Mathf.RoundToInt(seconds/ForceShare);
        }
        public int Interval => IntervalFor(Fleet);
        public int FollowingGap => GapAfter(Deliveries+1);
        // Staged loads leave a clear round trip between cabs, then one more until normal dispatch takes over.
        internal int GapAfter(int deliveries) => Mathf.Min(Interval,deliveries*LaneSeconds);
        // Fleet upgrades affect the next dispatch, never the rig already on the road.
        int tripTruck;
        public int Truck => Visible ? tripTruck : Deliveries%Fleet+1;
        public int Deliveries { get; private set; }
        internal bool Blocked { get; private set; }
        public int Remaining => Mathf.CeilToInt(UnloadLeft*Skirmish.Step);
        internal int UnloadLeft => due-tick;
        // Match the cab's previous-to-current tick interpolation. A stopped
        // schedule has no fractional travel, even while the battle continues.
        internal float TripTick(float fraction) => legTicks+UnloadTicks+
            (State==Freight.Homebound ? tick-last : -UnloadLeft)+(Blocked ? 0 : fraction-1);
        internal float UnloadProgress(float fraction) => Mathf.Clamp01((TripTick(fraction)-legTicks)/UnloadTicks);
        // Adding a truck shortens the next cycle. This load keeps its
        // original due date, including while the main yard is offline.
        internal float CycleProgress => Mathf.InverseLerp(Deliveries==0 ? 0 : last,due,tick);
        public bool Visible => State!=Freight.Loading;
        public bool OnMap => Visible && size.Inside(Position);
        // Drawn and heard as the same truck, standing still while the base it goes to is out of action.
        internal Motion Picture(bool offline,float fraction) =>
            new(offline ? Position : Vector2.Lerp(Previous,Position,fraction),Direction,Speed,State,Loaded,offline,Trip.supplies,Trip.recruits);
        public bool Loaded => tick>0 && State!=Freight.Homebound;
        public Vector2 Previous { get; private set; }
        public Vector2 Position { get; private set; }
        public float Speed => Vector2.Distance(Previous,Position)/Skirmish.Step;
        public Freight State { get; private set; }
        // The reserved spur is a single straight lane. Keep the cab facing
        // the yard during transfer and reverse out along the same tyre marks.
        public Vector2 Direction { get; }
        public string Activity => State==Freight.Unloading ? "Unloading" :
            State==Freight.Homebound ? "Leaving HQ" : "Delivery to HQ";

        readonly FieldSize size;

        public DeliverySchedule(Vector2 home,FieldSize size=default,Difficulty difficulty=Difficulty.Veteran)
        {
            ForceShare=MatchRules.SupplyFraction(difficulty);
            this.size=size;
            // Follow the freight spur from the nearer edge to the unloading bay.
            bool south=home.y<size.Height*.5f;
            int ahead=size.Ahead(home);
            float edge=ahead>0 ? 1 : size.Width-1;
            float end=south ? 1 : size.Height-1;
            if (Mathf.Abs(edge-home.x)<Mathf.Abs(end-home.y))
            {
                bay=home+Vector2.down*10;
                gate=new Vector2(edge,bay.y);
            }
            else
            {
                bay=home+new Vector2(-10*ahead,south ? -13 : 13);
                gate=new Vector2(bay.x,end);
            }
            Direction=(bay-gate).normalized;
            laneCenter=(gate+bay)*.5f;
            laneHalf=Routes.Sweep(Role.Hauler,Direction,bay-gate);
            // The whole vehicle, including its rear overhang, starts and
            // finishes behind the mist. Reservation stays on the playable road.
            terminus=gate-Direction*(Battlefield.Border+8);
            float run=(terminus-bay).magnitude;
            const int approach=Battlefield.Border+8;
            const int shortest=approach+80-13-1, longest=approach+176-13-1;
            // TravelProgress scales peak acceleration as distance / time². Keep that peak on shorter spurs and cruise speed on longer ones.
            legTicks=run<shortest ? Mathf.CeilToInt(TravelTicks*Mathf.Sqrt(run/shortest)) :
                Mathf.Max(TravelTicks,Mathf.CeilToInt(run*TravelTicks/longest));
            due=Mathf.Max(due,legTicks+UnloadTicks);
            Previous=Position=terminus;
        }

        // Every survey must leave the spur free of buildings, walls and water.
        // The bake also checks the final position of loose goods and parked vehicles.
        internal void CheckLane(Battlefield map,bool checkProps=false)
        {
            var half=Routes.Sweep(Role.Hauler,Direction,Direction);
            var across=Vector2.Perpendicular(Direction)*half.y;
            var houses=map.ShotCandidates(gate,bay);
            bool Blocked(Vector2 point) => map.InRiver(point) || map.Routes.ByWall(point);
            for (var p=gate;;p=Vector2.MoveTowards(p,bay,1))
            {
                if (Blocked(p) || Blocked(p+across) || Blocked(p-across) || houses.Exists(b=>b.Contains(p,half.y)) ||
                    checkProps && map.Routes.Hits(p,Direction,half))
                    throw new System.InvalidOperationException($"Blocked freight lane at {p} on the way to {bay}");
                if (p==bay) return;
            }
        }

        const float LaneRadius=2.25f;
        internal (Vector2 low,Vector2 high) Bounds(float pad)
        {
            var margin=Vector2.one*(pad+LaneRadius);
            return (Vector2.Min(gate,bay)-margin,Vector2.Max(gate,bay)+margin);
        }

        public bool Reserved(Vector2 p,float pad)
        {
            // The delivery spur always runs along one map axis.
            float across=gate.x==bay.x ? p.x-gate.x : p.y-gate.y;
            return Mathf.Abs(across)<=pad+LaneRadius && Battlefield.DistanceToLine(p,gate,bay)<pad+LaneRadius;
        }

        internal bool Reserved(Vector2 center,Vector2 axis,Vector2 half) =>
            Routes.Gap(laneHalf,Direction,half,axis,laneCenter-center)<=0;
        Vector2 IPasser.Heading => Direction;
        bool IPasser.Meets(Vector2 at,Vector2 facing,Vector2 half) => Reserved(at,facing,half);

        // Room for a hull this long to park there, whichever way it faces.
        internal bool Reserved(Role hull,Vector2 at) => Reserved(at,Direction,Vector2.one*Routes.WreckSize(hull).magnitude);

        internal Vector2 BeyondLane(Role hull,Vector2 at)
        {
            float clear=laneHalf.x+Routes.WreckSize(hull).magnitude+.1f;
            return at+Direction*(clear-Vector2.Dot(at-laneCenter,Direction));
        }

        // Integrate smoothstep on the two ramps. Each still covers half
        // the cruise distance in that time, preserving the delivery schedule.
        float TravelProgress(int elapsed)
        {
            float ramp=legTicks*.25f;
            float area=legTicks-ramp;
            if (elapsed>=legTicks) return 1;
            int edge=Mathf.Min(elapsed,legTicks-elapsed);
            if (edge>=ramp) return (elapsed-ramp*.5f)/area;
            float t=edge/ramp;
            float covered=ramp*t*t*t*(1-.5f*t)/area;
            return elapsed<ramp ? covered : 1-covered;
        }

        internal bool Advance(Skirmish game=null,bool offline=false,Force force=null)
        {
            Previous=Position;
            if (offline) { Blocked=true; return false; }
            int left=UnloadLeft-1, since=tick+1-last;
            bool unload=left==0;
            bool leaving=unload || Deliveries>0 && since<=legTicks;
            bool visible=leaving || left<=legTicks+UnloadTicks;
            var next=leaving ? Vector2.Lerp(bay,terminus,TravelProgress(unload ? 0 : since)) :
                visible ? Vector2.Lerp(terminus,bay,TravelProgress(legTicks+UnloadTicks-left)) : terminus;
            // Hold the schedule as well as the cab. No credit while blocked,
            // and no jump ahead to catch up when the spur opens again.
            // Brake clear of a pivoting bumper. Hold a whole truck short of
            // anything that stands in the lane or comes along it, so that driver
            // can swing out, and wait for the same room before resuming the trip.
            if (visible && game!=null)
            {
                var end=leaving ? terminus : bay;
                float room=2*Routes.WreckSize(Role.Hauler).x;
                Blocked=game.HullBlocked(Role.Hauler,Position,Vector2.MoveTowards(next,end,Blocked ? room : .6f),Direction,delivery:this) ||
                    !Blocked && game.HullBlocked(Role.Hauler,Position,Vector2.MoveTowards(next,end,room),Direction,delivery:this,crossing:false);
                if (Blocked) return false;
            }
            else Blocked=false;

            ++tick;
            if (unload)
            {
                ++Deliveries;
                last=tick;
                due+=GapAfter(Deliveries)*Production.TicksPerSecond;
            }
            Position=next;
            if (visible && !Visible)
            {
                tripTruck=Truck;
                Trip=NextLoad(force);
            }
            State=leaving ? Freight.Homebound : !visible ? Freight.Loading :
                left>UnloadTicks ? Freight.Outbound : Freight.Unloading;
            return unload;
        }
    }

    // One side's stock, buildings and works: the company's and the resident
    // force's are kept apart and neither reads the other's. Sites[0] is the main
    // FOB. Objective modes keep the starting yards open.
    public sealed partial class Force
    {
        public readonly int Side;
        internal readonly int Alliance;
        [LanLocal("Owning battle for command link previews")] internal Skirmish Battle;
        internal int Ahead => Size.Ahead(Yard);
        // Its place in the order the match drew.
        internal int Turn;
        public readonly Faction Faction;
        public readonly Vector2 Yard;
        internal readonly FieldSize Size;
        public bool FreeTowns => Faction==Faction.FreeTowns;
        internal Role LightTransport => FreeTowns ? Role.Warden : Role.AFV;
        // This army opens without the carrier the rules would give it, so no squad stands behind one.
        [LanLocal("Read only while the armies are set out")] internal bool WithoutCarrier;
        internal VehicleSpec Excavator => Profile.Roster[(int)Role.Mole].VehicleFor(Faction);
        internal bool Offers(Role role) => Profile.Find(role)?.Serves(Faction)==true;
        internal bool Offers(Profile model) => model.Serves(Faction);
        internal string UnitName(Profile unit) => unit.OrderName(Faction);
        public readonly DeliverySchedule Inbound;
        public readonly List<Site> Sites = new List<Site>();
        // A delayed cancellation must never consume the next item in the same slot.
        internal int LastTicket;
        internal void AddWork(Assignment job)
        {
            job.Ticket=++LastTicket;
            Works.Add(job);
        }

        internal Assignment WorkByTicket(int ticket) => Works.Find(job=>job.Ticket==ticket);

        public readonly List<Assignment> Works = new List<Assignment>();
        public readonly List<Production> Queue = new List<Production>();
        internal readonly List<VehicleClaim> Claims = new();
        public float Supplies = 100;
        public int Personnel, Count, DeploymentBase, Built;
        // Every unit ever raised, for roster numbers that stay unique after losses.
        internal int Enlisted;
        public Vector2? Rally;
        internal readonly int[] Serials = new int[Profile.Roster.Length];

        internal static float Heading(FieldSize size,Vector2 yard) => size.Ahead(yard)>0 ? -17 : 163;

        internal Force(int side,Vale survey,MatchRules rules)
            : this(side,Skirmish.Home(survey,side),"HQ "+rules.ArmyName(side),Heading(survey.Size,Skirmish.Home(survey,side)),
                rules.FactionFor(side),survey.Size,rules.DifficultyFor(side)) => Alliance=rules.Alliance(side);

        public Force(int side,Vector2 yard,string name,float yaw,Faction? faction=null,
            FieldSize size=default,Difficulty difficulty=Difficulty.Veteran)
        {
            Side = Alliance = side;
            Faction = faction ?? (side>0 ? Faction.Union : Faction.Frontier);
            Yard = yard;
            Size=size;
            Inbound = new DeliverySchedule(yard,size,difficulty);
            // Both sides know where the other's main FOB stands; later buildings
            // have to be found.
            Sites.Add(new Site { MainYard = true, Type = Siltline.Works.ForwardBase, Side = side, Position = yard, Yaw = yaw, Name = name, Seen = true });
        }

        public int Bases
        {
            get
            {
                int n = 0;
                foreach (var s in Sites) if (s.Plan.Base && !s.Lost) ++n;
                return n;
            }
        }

        // Where recruits sleep until they have a unit. Once every bed is taken the trucks bring supplies instead.
        internal int Beds
        {
            get
            {
                int beds=DeliverySchedule.YardBeds;
                foreach (var site in Sites) if (!site.Lost) beds+=site.Plan.Beds;
                return beds;
            }
        }
        internal int Draft => DraftFor(Beds);
        internal static int DraftFor(int beds) => beds*DeliverySchedule.Recruits/DeliverySchedule.YardBeds;

        // Stores and people come on the same truck: the scarcer of the two sets how long a price takes to arrive.
        internal float SecondsFor(float stores,float people) => Inbound.Interval*Mathf.Max(stores/DeliverySchedule.Stores,people/Draft);

        // Seconds until the trucks have brought what this order and the unpaid ones ahead of it still need, or one more
        // at that price behind them, a new site or behind them all. Zero when it is there, less than zero when no truck comes any more.
        internal int PaidIn(Production order) => order.Paid ? 0 : PaidIn(0,0,true,order);
        internal int PaidIn(Assignment site) => site.Funded ? 0 : PaidIn(0,0,false,site);
        internal int PaidIn(int cost,int staff,bool recruits=true,object last=null)
        {
            float stores=cost-Supplies, people=staff-Personnel;
            foreach (var job in Works)
            {
                if (!job.Funded) { stores+=job.Paid; people+=job.Staff; }
                if (job==last) break;
            }
            if (recruits)
                foreach (var item in Queue)
                {
                    if (!item.Paid && (item.Pad==null || item==last)) { stores+=item.Cost; people+=item.Staff; }
                    if (item==last) break;
                }
            if (stores<=0 && people<=0) return 0;
            if (Sites[0].Lost) return -1;
            int loads=Mathf.CeilToInt(Mathf.Max(stores/(DeliverySchedule.Stores+DeliverySchedule.WaitingStores(Inbound.Fleet)),people/Draft));
            int seconds=Inbound.Remaining, interval=Inbound.Interval;
            for (int i=1;i<loads;i++)
            {
                int gap=Inbound.GapAfter(Inbound.Deliveries+i);
                if (gap==interval) return seconds+(loads-i)*interval;
                seconds+=gap;
            }
            return seconds;
        }

        internal bool Pay(int cost,int staff)
        {
            if (Supplies<cost || Personnel<staff) return false;
            Supplies-=cost;
            Personnel-=staff;
            return true;
        }

        // An order that is short waits for its supplies and people, unless no truck can bring any.
        internal OrderCheck Payable(int cost,int staff,bool recruits=false)
        {
            if (cost==0 && staff==0) return default;
            var bill=OrderCheck.Cost(this,cost,staff);
            if (PaidIn(cost,staff,recruits)<0) return bill.Success ? new OrderCheck("Earlier orders need everything you have left") : bill;
            return new OrderCheck(null,bill.Missing,bill.Error);
        }

        internal const string NoSupplies="Waiting for supplies", NoPeople="Waiting for people", InLine="Waiting for earlier orders";

        internal string Short(int cost,int staff) => Personnel<staff ? NoPeople : Supplies<cost ? NoSupplies : InLine;

        // What a job in the field still waits for before it can be paid, or that nothing will ever bring it.
        internal string Wants(int cost,int staff=0) => OrderCheck.Cost(this,cost,staff).Success ? null :
            Payable(cost,staff).Error ?? Short(cost,staff);

        public int UnitPersonnel(Role role) => Profile.Roster[(int)role].PersonnelFor(Faction);
        public int UnitCost(Role role) => Profile.Roster[(int)role].CostFor(Faction);

        internal bool CanMount(Role role)
        {
            if (role!=Role.IFV) return false;
            var offer=RecruitOffer(role,mounted:true);
            return Personnel>=offer.staff && Supplies>=offer.cost;
        }

        internal (int cost,int staff,bool mounted) RecruitOffer(Role role,bool fleet=false,bool mounted=false) =>
            RecruitOffer(Profile.Find(role),fleet,mounted);

        internal (int cost,int staff,bool mounted) RecruitOffer(Profile unit,bool fleet=false,bool mounted=false)
        {
            var role=unit.Family;
            if (fleet) return (FleetPrice,Production.ConvoyStaff,false);
            if (role==Role.IFV && mounted)
                return (UnitCost(role)+UnitCost(Role.Line),UnitPersonnel(role)+UnitPersonnel(Role.Line),true);
            return (unit.CostFor(Faction),unit.PersonnelFor(Faction),false);
        }
        // Each further truck costs more. Closing a gap in the queue moves the later ones down one tier.
        internal const int TruckPremium=30;
        internal int FleetPrice => 240+(PlannedFleet-1)*TruckPremium;

        // What the orders in the queue add up to.
        int Ordered(System.Func<Production,int> part)
        {
            int sum=0;
            foreach (var order in Queue) sum+=part(order);
            return sum;
        }

        internal int PlannedFleet => Inbound.Fleet+Ordered(static order=>order.Fleet ? 1 : 0);
        // Units on order, and vehicles a squad is on its way to take.
        internal int Reserved => Claims.Count+Ordered(static order=>order.Units);
        // Refundable staff keep their beds until deployment or completion.
        internal int ReserveUsed
        {
            get
            {
                int held=Personnel+Ordered(static order=>order.Paid ? order.Staff : 0);
                foreach (var job in Works) if (job.Funded) held+=job.Staff;
                foreach (var claim in Claims) held+=claim.Staff;
                return held;
            }
        }
        public int NextRecruits => Inbound.NextLoad(this).recruits;
        public int NextSupplies => Inbound.NextLoad(this).supplies;
        internal int NextAmmo => Mathf.Clamp(DeliverySchedule.YardRounds-Sites[0].Ammo,0,DeliverySchedule.Rounds);

        internal const int SupplyReach=20;
        internal int ResupplyReach => SupplyReach;
        internal int TruckReach => 15;
        internal int ArmorSupplyReach => 15;
        internal int WorkshopPercent => 35;
        internal int MedbayReach => 16;
        internal int CareReach(Site site) => site==Sites[0] ? 19 : MedbayReach;

        // A forward base is on the air only while trucks reach it.
        internal int RadioReach(Site site) =>
            site==Sites[0] ? 40 : site.Plan.Base && !site.Linked ? 0 : site.Plan.RadioReach;

        internal bool InRadioReach(Site site,Vector2 at)
        {
            int reach=RadioReach(site);
            return !site.Lost && (site.Position-at).sqrMagnitude<reach*reach;
        }

        internal bool InRadioReach(Vector2 at)
        {
            foreach (var site in Sites)
                if (InRadioReach(site,at)) return true;
            return false;
        }

        // Each forward base the side builds improves its radios, up to data link.
        public int NetworkTier => Mathf.Min(2,Built);

        // The base chosen for new units, or the first one still held.
        public Site Depot => Sites[DeploymentBase] is { Lost:false } chosen ? chosen : SupplyRoot ?? Sites[0];
        internal Site SupplyRoot => Sites.Find(static site=>site.Plan.Base && !site.Lost);

        internal bool SelectBase(int id)
        {
            if (id<0 || id>=Sites.Count || !Sites[id].Plan.Base || Sites[id].Lost) return false;
            DeploymentBase=id;
            Rally=null;
            return true;
        }

        // The orders of a base, or only those ahead of one of them.
        internal int QueueDepth(Site source,Production before=null)
        {
            int depth=0;
            foreach (var item in Queue)
            {
                if (item==before) break;
                if (item.At(source)) ++depth;
            }
            return depth;
        }

        // Stores may travel through several depots. Crews still muster at an FOB.
        internal static Site SupplyBase(Site post)
        {
            var source=post.Parent;
            while (source is { Lost:false, Type:Siltline.Works.Depot }) source=source.Parent;
            return source is { Lost:false, Plan: { Base:true } } ? source : null;
        }

        internal static bool ReliefCancelled(Production item) =>
            item is { Outpost:not null, Request:{ Cancelled:true } };

        // A delay affects later orders at the same FOB only, a missing price every order behind it. Keep the
        // explanation and the time together for every destination.
        internal (int seconds,string blocked) DispatchEstimate(Production order)
        {
            if (order==null) return (-1,null);
            if (ReliefCancelled(order)) return (-1,"Refund pending");
            if (order.Pad is Assignment pad)
            {
                int built=PaidIn(pad), price=PaidIn(order);
                if (built<0 || price<0) return (-1,"No more deliveries");
                return Battle?.WorkEta(pad) is int work ? (Mathf.Max(built+work,price)+order.Seconds,null) : (-1,Production.WaitsForPad);
            }
            if (order.Source.Lost) return (-1,"This base is lost");
            int ticks=0;
            foreach (var item in Queue)
            {
                if (!item.At(order.Source) || ReliefCancelled(item)) continue;
                if (item.UnderAttack) return (-1,"Site under attack");
                if (item.BlockReason is string reason) return (-1,reason);
                int paid=PaidIn(item);
                if (paid<0) return (-1,"No more deliveries");
                ticks=Mathf.Max(ticks,paid*Production.TicksPerSecond)+item.Left;
                if (item==order)
                    return (Mathf.Max(1,(ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond),null);
            }
            return (-1,null);
        }

        // Only new requests follow the current selection. A convoy always
        // belongs to the main yard and an outpost calls its own supply FOB.
        internal Site ProductionSite(out int depth,bool fleet=false,Site post=null,bool direct=false)
        {
            var source=fleet ? Sites[0] : post==null ? Depot : direct ? post : SupplyBase(post);
            depth=QueueDepth(source);
            return source?.Lost==false ? source : null;
        }
    }

    public sealed partial class Skirmish
    {
        public Force Company => sides[0];
        public Force Rival => sides[1];
        public DeliverySchedule Inbound => Own.Inbound;
        public float Supplies => Own.Supplies;
        public int Personnel => Own.Personnel;
        public int NetworkTier => Own.NetworkTier;
        public List<Site> Sites => Own.Sites;
        public List<Assignment> WorksInProgress => Own.Works;
        public string DepotName => Own.Depot.Name;
        public Vector2 BasePosition(int id) => Own.Sites[Mathf.Clamp(id,0,Own.Sites.Count-1)].Position;
        // Only the main yard is local. Selecting a different muster point
        // doesn't turn its most recent stock report into a live count.
        internal int ReportedStores(Site site) => site.MainYard ? site.Ammo : site.Reported;

        // An enemy site can be retaken out of sight. Keep its last reported state.
        int SiteKey(int owner,int index) => sides.Length==2 ? index : index*4+MatchRules.IndexOf(owner);
        internal bool ReportedTaken(Force force,int index) =>
            force.Sites[index].SeenBy(Viewer) && OwnDesk.SiteTaken(SiteKey(force.Side,index));

        public bool HasRally => Own.Rally.HasValue;
        public Vector2 Rally => Own.Rally.Value;
        internal Force Of(int side) => sides[MatchRules.IndexOf(side)];
        internal List<Section> Teams(int side) => rosters[MatchRules.IndexOf(side)];
        internal CommandPost Desk(int side) => desks[MatchRules.IndexOf(side)];

        bool DeliveryLane(Vector2 point,float margin)
        {
            foreach (var force in sides)
                if (force.Inbound.Reserved(point,margin)) return true;
            return false;
        }

        internal string RallyError(Vector2 position) =>
            Map.PassableGoal(position,Travel.Foot) ? null : "Choose land for the rally point";

        internal string RallyOrder(Vector2 position,int side)
        {
            if (RallyError(position) is string error) return error;
            Of(side).Rally=Map.Size.Clamp(position);
            return null;
        }

        public void ClearRally(int side=1) => Of(side).Rally=null;

        public void SetBase(int id,int side=1)
        {
            var force=Of(side);
            if (!force.SelectBase(id)) return;
            Desk(side).LogAt(Ticks,DeskUpdate.Info,"New unit orders go to "+force.Depot.Name,position:force.Depot.Position);
        }

        // Dispatch only knows the last reported positions. A parked bus keeps its post while anyone uses it.
        internal static bool Relaying(CommandPost desk,Group bus)
        {
            if (bus.Stats!=Profile.FieldBus || !bus.Ready || bus.Disabled || bus.EnRoute || bus.Supply!=null) return false;
            int range=bus.Stats.RelayRange;
            foreach (var unit in desk.Units)
                if (unit!=bus && unit.Ready && unit.Party<0 && unit.Riding==null &&
                    DistanceSquared(bus.Position,unit.Position)<range*range) return true;
            return false;
        }

        bool ListeningPost(Force f,Vector2 at)
        {
            foreach (var site in f.Sites)
                if (site.Type==Works.Relay && site.Powered && f.InRadioReach(site,at) &&
                    !Interference.Jammed(f.Side,site.Position)) return true;
            return MobileRelay(f,at,listening:true);
        }

        internal bool MobileRelay(Section s) => MobileRelay(s.Company,s.Position);

        bool MobileRelay(Force f,Vector2 at,bool listening=false)
        {
            foreach (var vehicle in vehicles)
            {
                if (vehicle.Team.Side!=f.Side) continue;
                int range=vehicle.Team.Stats.RelayRange;
                if (range==0 || vehicle.Team.Stats==Profile.FieldBus && !vehicle.BusDeployed) continue;
                if (!vehicle.Team.Safe && vehicle.Mobile && !vehicle.Team.Isolated && DistanceSquared(vehicle.Position,at)<range*range &&
                    (!listening || !Interference.Jammed(f.Side,vehicle.Position))) return true;
            }
            return FieldStationAt(f,at,listening);
        }

        internal static string NextCall(Force f,Role role,Profile model=null,Faction? equipment=null)
        {
            // Both teams use the recorded Crew calls. Keep each speaker unique.
            if (role is Role.Engineer or Role.Scout)
            {
                ++f.Serials[(int)role];
                return "Crew "+(f.Serials[(int)Role.Engineer]+f.Serials[(int)Role.Scout]).ToString("00");
            }
            var profile=model ?? Profile.Roster[(int)role];
            string name=profile.CallFor(f.Faction) ?? profile.OrderName(equipment ?? f.Faction);
            return name+" "+(++f.Serials[(int)role]).ToString("00");
        }

        // Production and deliveries happen after motion and combat. Read current
        // poses across all armies, including trucks placed earlier in this tick.
        internal bool HullBlocked(Role role,Vector2 from,Vector2 to,Vector2 facing,
            DeliverySchedule delivery=null,bool wrecksOnly=false,float radius=0,bool crossing=true) =>
            HullBlocked(Routes.WreckSize(role),from,to,facing,delivery,wrecksOnly,radius,crossing);

        bool HullBlocked(Vector2 own,Vector2 from,Vector2 to,Vector2 facing,
            DeliverySchedule delivery=null,bool wrecksOnly=false,float radius=0,bool crossing=true)
        {
            var center=(from+to)*.5f;
            var leg=to-from;
            var half=Routes.Sweep(own,facing,leg);
            if (radius>0) half+=Vector2.one*radius-own;
            // Bound Gap's first two projections, even for an unset or turning heading.
            // |a+b|² <= 2|a|² + 2|b|² and HullRange covers two chassis half-diagonals.
            float scale=facing.sqrMagnitude, sweepSquared=2*half.sqrMagnitude;
            float hullSquared=Routes.HullRange*Routes.HullRange*scale;
            bool Blocks(Vector2 target,Vector2 point,Vector2 axis)
            {
                var delta=center-point;
                if (delta.sqrMagnitude*scale>sweepSquared+hullSquared*axis.sqrMagnitude) return false;
                if (Routes.Gap(half,facing,target,axis,delta)>0) return false;
                // A diagonal factory exit also separates along the edge of
                // the sweep and the other hull's axes.
                if (radius>0 || Vector2.Dot(leg,Vector2.Perpendicular(facing))==0) return true;
                if (Routes.Gap(own,facing,Routes.Sweep(target,axis,leg),axis,delta)>0) return false;
                var n=Vector2.Perpendicular(leg);
                return Mathf.Abs(Vector2.Dot(delta,n))<=Projection(own,facing,n)+Projection(target,axis,n);
            }

            static float Projection(Vector2 size,Vector2 axis,Vector2 normal) =>
                size.x*Mathf.Abs(Vector2.Dot(axis,normal))+size.y*Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(axis),normal));

            // Under way, and not head-on along this leg: out of the lane in a moment.
            bool Passing(Vector2 step) => !crossing && step.sqrMagnitude>.0006f &&
                Vector2.Dot(step.normalized,leg.normalized)>-.5f;

            if (!wrecksOnly && Map.Routes.HitsLanding(center,facing,half)) return true;
            foreach (var p in vehicles)
                if (!p.Airborne && (!wrecksOnly || p.Health==Condition.Dead) && p.HullPresent &&
                    !Passing(p.Position-p.Previous) && Blocks(Routes.WreckSize(p.Team.Stats),p.Position,p.Facing)) return true;
            foreach (var side in sides)
            {
                var spur=side.Inbound;
                if (!wrecksOnly && (delivery==null ? spur.Reserved(center,facing,half) :
                    spur!=delivery && spur.Visible && Blocks(Routes.WreckSize(Role.Hauler),spur.Position,spur.Direction))) return true;
            }
            return false;
        }

        internal bool WreckInWay(Role role,Vector2 from,Vector2 to,Vector2 facing,float radius=0) =>
            HullBlocked(role,from,to,from==to ? facing : (to-from).normalized,wrecksOnly:true,radius:radius);

        const int BaySamples=220;
        static float BayRadius(int i) => 11+i*.16f;

        // Leave both driving lanes and a rank behind the rear doors clear of the apron.
        // Use the longest hull of each kind so a change of army never changes the starting line.
        const float FileRadius=2.54f;
        Vector2 ColumnBay(Force f,Role role,int id,Vector2 front)
        {
            var file=Vector2.Perpendicular(front)*(Production.VehicleRadius+Production.RankGap+DoorGap);
            var door=Map.Apron(f.Side)+front*(Production.VehicleRadius+Production.RankGap);
            // Keep both files with the tailgate. Move the whole column clear of the freight spur.
            if (f.Inbound.Reserved(door+file,FileRadius) || f.Inbound.Reserved(door-file,FileRadius))
                door+=front*Production.RankGap;
            if (Rules.OpeningCarrier(Map.Layout,f.Side) && !f.WithoutCarrier)
            {
                if (role==Role.Hauler) door-=2*file;
                else if (role!=Role.Line || id==0)
                {
                    var hull=Routes.WreckSize(Role.IFV);
                    door+=file+front*(hull.x+DoorGap);
                    // Stand beside the rear hatch, not a whole driving lane out on the next building plot.
                    file=Vector2.Perpendicular(front)*(hull.y+Production.RankGap+DoorGap);
                }
            }
            if (role is Role.Hauler or Role.IFV) return door+front*(Routes.WreckSize(role).x+DoorGap);
            return id==0 ? door+file : door-file;
        }

        internal bool FindBay(Force f,Role role,out Vector2 at,Vector2? muster=null,Vector2? front=null,
            Vector2? keep=null,Vector2? screenFrom=null,bool returning=false)
        {
            var profile=Profile.Roster[(int)role];
            var origin=muster ?? f.Depot.Position;
            int id=Teams(f.Side).Count;
            var facing=front ?? Person.MusterFacing(profile,id,unchecked((ushort)Section.Seed(MatchSeed,id)));
            bool yard=OpeningCount==0 && front.HasValue && !muster.HasValue;
            float radius=!yard && profile.Members>=6 ? 4.3f : profile.Travel==Travel.Wheel ? 3.6f : FileRadius;
            var bridge=OpeningCount==0 && muster.HasValue ? Map.DeckAt(origin) : null;
            bool crossing=bridge?.River!=null;
            // The patrol walks on the deck. Its vehicle watches from the top of the bank.
            bool WatchesBridge(Vector2 bay)
            {
                var hull=new Routes.Strip(bay,facing,Routes.WreckSize(role));
                for (int i=0;i<4;i++)
                {
                    var corner=hull.Corner(i);
                    if (Map.Bed(corner)<bridge.River.height || Map.OnRoad(corner)) return false;
                }
                foreach (var span in Map.Bridges) if (span.Deck.Touches(hull)) return false;
                return Map.ClearView(bay,profile.Eye,bridge.Center,profile.Eye);
            }
            // On a narrow bridge the squad forms up along the carriageway. Muster fits each man to the rails.
            bool Room(Vector2 bay) => crossing && profile.Human && Map.DeckAt(bay) is { } span ?
                Map.Routes.OpenSegment(bay-span.Axis*radius,bay+span.Axis*radius,Travel.Foot) : Map.ClearPlot(bay,radius);
            // An excavator is longer than the plot is wide. The longest of the four fits, so all armies start alike.
            bool Fits(Vector2 bay,Vector2 axis) => Room(bay) && Map.Routes.Free(bay,profile.Travel) &&
                (profile.Human || !yard && !profile.Excavates || !Map.Routes.Hits(bay,axis,Routes.WreckSize(role)));
            // The yard across the map is the farthest one, whoever's number it has.
            var across=f;
            foreach (var other in sides) if (DistanceSquared(other.Yard,f.Yard)>DistanceSquared(across.Yard,f.Yard)) across=other;
            Vector2? unpaired=null;
            // Returning columns can fill the ordinary apron. Continue the same search out to the edge of the field.
            for (int i=yard && !profile.Excavates ? -1 : 0;i<BaySamples || returning && BayRadius(i)<Map.Width+Map.Height;i++)
            {
                float angle=i*2.39996f+.45f;
                at=i<0 ? ColumnBay(f,role,id,facing) : crossing && profile.Human && i==0 ? origin :
                    origin+new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*(f.Ahead*BayRadius(i));
                // Clear the end of the delivery lane before trying a spot on the freight pickup.
                if (OpeningCount==0 && !profile.Human && f.Inbound.Reserved(at,facing,Routes.WreckSize(role)))
                    at=f.Inbound.BeyondLane(role,at);
                if (!returning && yard && profile.Excavates && Vector2.Dot(at-origin,facing)>0) continue;
                // The two exits need not point in opposite directions.
                var opposite=i<0 ? Front(across) : -facing;
                var paired=i<0 ? ColumnBay(across,role,id,opposite) : across.Yard+f.Yard-at;
                // A starting carrier needs room behind the tailgate for its riders, on both starts.
                if (OpeningCount==0 && front.HasValue && role is Role.Hauler or Role.IFV)
                {
                    float rear=Routes.WreckSize(role).x+DoorGap;
                    bool Clear(Vector2 bay,Vector2 axis) => Map.Routes.OpenSegment(bay,bay-axis*(rear+1.5f),Travel.Foot) &&
                        Map.Routes.Free(bay-axis*rear+Vector2.Perpendicular(axis)*1.5f,Travel.Foot) &&
                        Map.Routes.Free(bay-axis*rear-Vector2.Perpendicular(axis)*1.5f,Travel.Foot);
                    int pull=0;
                    while (pull<5 && (!Clear(at,facing) || !Clear(paired,opposite)))
                    {
                        ++pull;
                        at+=facing;
                        paired+=opposite;
                    }
                    if (pull==5) continue;
                }
                if (!Fits(at,facing) || f.Inbound.Reserved(at,radius)) continue;
                if (crossing && !profile.Human && !WatchesBridge(at)) continue;
                if (keep is Vector2 taken && (at-taken).magnitude<radius+Routes.WreckSize(Role.Hauler).magnitude) continue;
                if (yard && (Map.InRiver(at) || Vector2.Distance(at,Map.Apron(f.Side))<radius+Production.VehicleRadius)) continue;
                if ((yard || profile.Human || muster.HasValue) && !Map.Routes.Reachable(at,Map.Apron(f.Side),profile.Travel)) continue;
                bool available=true;
                foreach (var team in Teams(f.Side))
                {
                    if (team.Safe || (!team.Stats.Human && !team.Leader.Mobile)) continue;
                    float room=radius+(team.Stats.Human ? .93f : Production.VehicleRadius);
                    foreach (var p in team.People)
                        if ((at-p.Position).sqrMagnitude<room*room) { available=false; break; }
                    if (!available) break;
                }
                if (!available || Underfoot(f,at,radius)) continue;
                if (screenFrom is Vector2 escort && Look.InReach((at-escort).sqrMagnitude,profile.DirectRange+2*radius) &&
                    Map.ClearView(at,profile.Eye,escort,profile.Eye)) continue;
                if (profile.Human ? WreckInWay(role,at,at,Vector2.right,radius) : HullBlocked(role,at,at,facing)) continue;
                // Prefer matching starts. A river or a house across the map need not rule out a clear bay here.
                if (returning || OpeningCount!=0 || !front.HasValue || crossing && Map.Bridge(at) || Fits(paired,opposite)) return true;
                unpaired??=at;
            }
            if (unpaired.HasValue) { at=unpaired.Value; return true; }
            // On open ground a clear start still takes precedence over cover.
            if (screenFrom.HasValue) return FindBay(f,role,out at,muster,front,keep);
            at=origin;
            return false;
        }

        // Open ground for a building near a point, the way a player would pick it:
        // the nearest spot, facing the given yaw, where it fits and nothing is planned.
        internal Vector2? FindSite(Force f,Works type,Vector2 near,float yaw,float from = 10,Town defend=null,Vector2? avoid=null,
            System.Predicate<Vector2> suits=null)
        {
            var blueprint=Blueprint.Of(type);
            float edge=blueprint.Radius+1;
            // The centre may be fully built up. Search the occupied streets and
            // their approaches.
            float radius=type==Works.MGNest ? Town.SearchRadius-edge : Town.SearchRadius;
            float limit=defend==null ? float.PositiveInfinity : radius+Vector2.Distance(near,defend.Center);
            // Check the same real rear landing as player placement before the ordinary spiral.
            Vector2? linked=null;
            Vector2 front=Footprint.ToWorld(Vector2.up,Vector2.zero,yaw), right=-Vector2.Perpendicular(front);
            if (blueprint.Gun)
            {
                float setback=blueprint.Depth*.5f+TrenchHub.Apron;
                if (GunSocket(f,blueprint,near,yaw,out var socket,out _)) linked=socket.Point+front*setback;
                else
                {
                    var cut=NearestTrench(f,near-front*setback,6,out _);
                    if (cut.Attached && !cut.Planned && ApproachOpen(cut.Point,cut.Point+front*TrenchHub.Apron))
                        linked=cut.Point+front*setback;
                }
            }
            for (int i=linked.HasValue ? -1 : 0;i<700;++i)
            {
                float angle = i*2.39996f, reach = from+i*.2f;
                if (i>=0 && reach>limit) break;
                var p=i<0 ? linked.Value : near+(right*BattleMath.Cos(angle)+front*BattleMath.Sin(angle))*reach;
                if (avoid.HasValue && (p-avoid.Value).sqrMagnitude<edge*edge) continue;
                if (defend!=null && ((p-defend.Center).sqrMagnitude>radius*radius ||
                    type is Works.Outpost or Works.MGNest && !defend.Contains(p))) continue;
                // Most points of a crowded spiral fail on the ground at their
                // middle: test that first, not a whole footprint at each.
                if (!Map.Size.Inside(p,edge) || !Map.Routes.FreeInside(p,Travel.Foot)) continue;
                // Automatic siting favors open plots. A player's explicit plan
                // can clear a wooded footprint when work starts.
                if (Placement(f,type,p,yaw,clearGrowth:false)!=null || suits!=null && !suits(p)) continue;
                if (defend!=null && type==Works.MGNest)
                {
                    var rear=i<0 ? new TrenchHub(blueprint,p,yaw,f.Side).Port(0) : Structure.RearDoor(p,yaw,blueprint.Radius);
                    if (!defend.Contains(rear) || !Map.Routes.Reachable(rear,Map.Apron(f.Side),Travel.Foot)) continue;
                }
                if (blueprint.Base)
                {
                    // Don't push a unit onto the exit when the building
                    // becomes solid. BlockRect measures from cell centres.
                    bool obstructs=false;
                    foreach (var member in people)
                    {
                        if (member.Team.Side!=f.Side || !member.Mobile || member.Inside) continue;
                        var cell=new Vector2((int)member.Position.x+.5f,(int)member.Position.y+.5f);
                        if (!InRect(cell,p,yaw,blueprint.Width,blueprint.Depth,member.Team.Stats.Human ? .75f : 1.9f)) continue;
                        obstructs=true;
                        break;
                    }
                    var truck=new Production(f,new Site { Type=type, Side=f.Side, Position=p, Yaw=yaw }) { Role=Role.Hauler };
                    if (obstructs || !TryExit(f,truck,out _)) continue;
                }
                return p;
            }
            return null;
        }

        // Stamp only newly finished spans, splitting at the actual bends.
        // On completion or cancellation publish one permanent model per leg.
        void LayWall(Assignment w,float length,bool publish)
        {
            float along=0;
            for (int i=1;i<w.Path.Count && along<length;i++)
            {
                var a=w.Path[i-1];
                var b=w.Path[i];
                float leg=(b-a).magnitude;
                if (leg<.001f) continue;
                var end=length>=along+leg ? b : Vector2.Lerp(a,b,(length-along)/leg);
                if (w.Laid<along+leg && length>w.Laid)
                    Map.BlockLine(w.Type,a,b,Mathf.Max(0,w.Laid-along),Mathf.Min(leg,length-along),leg);
                if (publish) Map.Defences.Add((w.Type,a,end,w.Side));
                along+=leg;
            }
            if (length>w.Laid) StepOff(w);
            w.Laid=length;
        }

        // Wire and tank traps stand as far as they were laid, finished or not.
        void FenceLine(Assignment w,float length)
        {
            for (int i=1;i<w.Path.Count && length>0;i++)
            {
                var a=w.Path[i-1];
                var b=w.Path[i];
                float leg=(b-a).magnitude;
                if (leg<.001f) continue;
                Map.Fence(w.Type,a,length>=leg ? b : Vector2.Lerp(a,b,length/leg),w.Side);
                length-=leg;
            }
            StepOff(w);
        }

        // A finished job changes the ground for everyone: footprints block,
        // defences stand, and held services join the supply network.
        internal void Complete(Assignment w)
        {
            var plan = w.Plan;
            var f = Of(w.Side);
            if (plan.Line)
            {
                if (Battlefield.Solid(w.Type)) { LayWall(w,w.Length,true); return; }
                FenceLine(w,float.PositiveInfinity);
                return;
            }
            if (plan.Garrison)
            {
                if (!w.Plan.Ring) Map.BlockRect(w.Start,w.Yaw,plan.Width-.5f,plan.Depth-.5f,footprint:true,outline:false);
                if (w.Hardening)
                {
                    var pit=w.Building;
                    pit.Enclose(Map,Map.Apron(w.Side));
                    Map.Silhouette(pit,enlarged:true);
                    for (int i=0;i<Map.TrenchHubs.Count;i++)
                        if (Map.TrenchHubs[i].Entrance==pit)
                        {
                            var nest=Map.TrenchHubs[i];
                            var bunker=new TrenchHub(plan,w.Start,w.Yaw,f.Side,host:pit);
                            Map.TrenchHubs[i]=bunker;
                            if (pit.LinkedEntrance) Map.Banks.Refit(nest,bunker);
                            else DigPassage(f,bunker);
                            break;
                        }
                    StepOff(w);
                    return;
                }
                var held=new Structure(Map.Structures.Count,plan.Model,plan.Name+" "+Map.Size.Grid(w.Start),
                    w.Start,w.Yaw,plan.Radius,Map.Routes,Map.Apron(w.Side)) { BuiltBy=f.Side };
                Map.Structures.Add(held);
                Map.Silhouette(held);
                StepOff(w);
                if (!w.Plan.Ring)
                {
                    var gun=new TrenchHub(plan,w.Start,w.Yaw,f.Side,host:held);
                    Map.AddHub(gun);
                    foreach (var existing in Map.TrenchHubs) PairGun(gun,existing);
                    for (int i=Map.Cuts.Count-1;i>=0 && !held.LinkedEntrance;i--)
                        gun.JoinPost(Map,Map.Cuts[i].a,Map.Cuts[i].b);
                    if (w.Plan.UpgradeOf!=null) DigPassage(f,gun);
                    return;
                }
                int posts=0;
                foreach (var other in f.Sites) if (other.Plan.Ring) ++posts;
                // Headquarters knows a new outpost starts empty.
                var post=new Site { Type=Works.Outpost, Side=w.Side, Position=w.Start, Yaw=w.Yaw, Host=held,
                    Name="Outpost "+(posts+1), Reported=0, ReportedAt=Ticks };
                held.Service=post;
                InitializeWatch(w,post);
                f.Sites.Add(post);
                var hub=new TrenchHub(plan,w.Start,w.Yaw,f.Side,post,held);
                Map.AddHub(hub);
                DigPost(hub,w.Yaw);
                foreach (var existing in Map.TrenchHubs) PairGun(existing,hub);
                Link(f);
                Desk(f.Side).LogAt(Ticks,DeskUpdate.Built,post.Name+(PlayerSide(f.Side) ? " ready / "+WatchSummary(w.Watch,f.Faction) : " ready"),position:post.Position);
                return;
            }
            var site = new Site { Type = w.Type, Side = w.Side, Position = w.Start, Yaw = w.Yaw };
            if (!w.Conversion)
            {
                var obstacle=site.SupplyPlan;
                Map.BlockRect(site.SupplyPoint,w.Yaw,obstacle.Width,obstacle.Depth,footprint:true);
                StepOff(w);
            }
            if (w.Conversion)
            {
                site.Name=plan.Name+" "+Map.Size.Grid(w.Start);
                site.Host=w.Building;
                w.Building.Service=site;
            }
            else
            {
                int same=0;
                foreach (var other in f.Sites) if (other.Type==w.Type) ++same;
                site.Name=same==0 ? plan.Name : plan.Name+" "+(same+1);
            }
            if (site.Node) { site.Reported=0; site.ReportedAt=Ticks; }
            f.Sites.Add(site);
            if (plan.Pad) OpenPad(f,w,site);
            if (!w.Conversion)
            {
                Map.AddService(site,f.Faction);
                if (site.Plan.Base)
                {
                    RaiseFront(f,site);
                    foreach (var existing in Map.TrenchHubs) PairGun(existing,Map.TrenchHubs[^1]);
                }
            }
            Link(f);
            if (w.Plan.Base) Establish(f,site);
            else Desk(f.Side).LogAt(Ticks,DeskUpdate.Built,site.Name+" ready",position:site.Position);
        }

        // The front comes with the base, or with the end of a trench planned there: until then the excavator needs the room.
        // Where a road, a house or a trench is in the way, that half stays open.
        void RaiseFront(Force f,Site site)
        {
            var front=Footprint.ToWorld(new Vector2(0,Blueprint.FrontAhead),site.Position,site.Yaw);
            if (f.Works.Find(job => job.Type==Works.Trench && job.Away(front)<ExcavatorReach) is Assignment trench)
            {
                trench.Front=site;
                return;
            }
            for (int side=-1;side<=1;side+=2)
            {
                Vector2 At(float x) => Footprint.ToWorld(new Vector2(side*x,Blueprint.FrontAhead),site.Position,site.Yaw);
                var wall=new Assignment { Type=Works.Sandbags,Side=f.Side,Start=At(Blueprint.FrontGap),End=At(Blueprint.FrontEnd) };
                wall.Path.Add(wall.Start);
                wall.Path.Add(wall.End);
                wall.Measure();
                if (SegmentError(f,wall.Type,wall.Start,wall.End,wall.Length,null,out _)==null) LayWall(wall,wall.Length,true);
            }
        }

        // Anyone left on ground that has just been built over or dug out steps
        // off it to the nearest open ground, so nobody is walled in.
        // Keep casualties accessible, but cosmetic vehicle remains never move.
        void StepOff(Assignment w)
        {
            float margin = (w.Line ? w.Plan.Width*.5f : 0)+2.5f;
            bool pad=w.Plan.Pad;
            float reachSquared=pad ? (Landing.Reach+margin)*(Landing.Reach+margin) : SiteReachSquared(w,margin);
            foreach (var p in people)
            {
                if (DistanceSquared(p.Position,w.Start)>reachSquared ||
                    p.Inside || p.Aboard || p.Team.Safe || !p.Team.Stats.Human && !p.Mobile) continue;
                var travel = p.Team.Stats.Travel;
                if (p.Airborne) continue;
                Vector2 free;
                if (travel==Travel.Wheel ? !Map.Routes.OutFrom(p.Position,p.Facing,Routes.WreckSize(p.Team.Stats),out free) :
                    Map.Routes.Free(p.Position,travel) ||
                    (pad ? !Landing.InBay(p.Position,w.Start,w.Yaw,margin) : w.Away(p.Position)>margin) ||
                    !Map.Routes.Nearest(p.Position,travel,out free,8)) continue;
                p.Position = p.Previous = free;
                p.Velocity=Vector2.zero;
            }
        }

        static readonly string[,] baseNames={
            {"Birch","Cedar","Larch","Elm","Fern"},
            {"Briar","Gorse","Heath","Ivy","Juniper"},
            {"Maple","Pine","Ash","Willow","Beech"},
            {"Hazel","Oak","Spruce","Walnut","Aspen"}
        };

        void Establish(Force f,Site site)
        {
            ++f.Built;
            int names=baseNames.GetLength(1);
            string place=baseNames[MatchRules.IndexOf(f.Side),(f.Built-1)%names];
            site.Name=f.Built<=names ? "Base "+place : $"Base {place} {(f.Built-1)/names+1}";
            var desk=Desk(f.Side);
            int tier=f.NetworkTier;
            foreach (var member in Teams(f.Side))
            {
                member.Radio=tier;
                desk.Units[member.Id].Radio=tier;
            }
            desk.LogAt(Ticks,DeskUpdate.Built,site.Name+" online. Radios: "+RadioName(tier),position:site.Position);
        }

        // Work close to an impact stops for a while, and a mast loses its signal.
        void ShakeGround(Vector2 at)
        {
            Map.Routes.MarkImpact(at);
            int resumeAt=Ticks+4*Production.TicksPerSecond;
            Decks.Pause(at,resumeAt);
            foreach (var f in sides)
            {
                foreach (var job in f.Works)
                    if (job.AwayFromRest(at)<6) job.ResumeAt=resumeAt;
                foreach (var post in f.Sites)
                    if (post.Plan.Ring && !post.Lost && DistanceSquared(at,post.Position)<10*10) Jam(post,45);
            }
        }

        void ReceiveDeliveries(Force f)
        {
            var yard=f.Sites[0];
            if (f.Inbound.Advance(this,offline:yard.Lost,force:f))
            {
                var (recruits,supplies)=f.Inbound.Trip;
                f.Supplies+=supplies;
                f.Personnel+=recruits;
                yard.Ammo+=f.NextAmmo;
                string people=recruits>0 ? $"  +{recruits} personnel" : "";
                Desk(f.Side).LogAt(Ticks,DeskUpdate.Delivery,$"{yard.Name}  +{supplies} supplies{people}  /  ammo stocked",
                    position:yard.Position,load:(yard.Name,supplies,recruits));
                Reinforce(f);
            }
            SupplyNetwork.Step(f);
            Produce(f);
            if (Ticks%ServiceInterval==0)
            {
                Distribute(f);
                ServiceTeams(f);
            }
        }

        internal const int ServiceInterval=Production.TicksPerSecond/2;

        // What comes down on a camp, its floor or its stores leaves a mark there. A house and a helipad take their own damage.
        void MarkCamp(Vector3 impact,BlastCharge charge)
        {
            foreach (var f in sides)
            foreach (var site in f.Sites)
            {
                if (site.Plan.Pad || site.Host!=null) continue;
                var at=Footprint.ToLocal(impact.Ground(),site.Position,site.Yaw);
                var half=site.Plan.ModelSize*.5f;
                if (Mathf.Abs(at.x)>half.x || Mathf.Abs(at.y)>half.y) continue;
                var shape=Map.ServiceCover(site,f.Faction);
                if (impact.y>shape.Top+charge.Core) continue;
                site.Strike(at.World(shape.Local(impact).y),charge.Breach,Ticks);
                return;
            }
        }

        // A large yard can hide a last occupant behind its solid centre.
        // A two-to-one majority there can make slower progress. At exactly
        // 2:1 the surplus is one third of those present, so it takes a minute.
        internal static float AdvanceClaim(Site site,int attackers,int defenders)
        {
            int taking=site.Lost ? defenders : attackers;
            int holding=site.Lost ? attackers : defenders;
            bool majority=site.Plan.Base && taking>=2*holding;
            float step=1f/Site.CaptureSeconds;
            if (taking>0 && (holding==0 || majority))
                step*=(float)(taking-holding)/(taking+holding);
            else
                step*=!site.Lost && holding>0 ? -2 : -1;
            float next=site.Capture+(site.Lost ? -step : step);
            // Round off accumulated float error at the last whole second.
            return next<.000001f ? 0 : next>.999999f ? 1 : next;
        }

        // Objective modes keep every starting yard open for recruits.
        void Bastions()
        {
            if (Ticks%20 != 0) return;
            foreach (var f in sides)
            {
                bool relink=false;
                for (int id=0;id<f.Sites.Count;++id)
                {
                    if (Rules.ProtectedYards && id==0) continue;
                    var site=f.Sites[id];
                    if (site.Gone) continue;
                    float reach=site.CaptureReach,guard=site.GuardReach;
                    float attackRange=reach*reach,guardRange=guard*guard;
                    int defenders=0, attackers=0, attacker=0, first=0;
                    foreach (var p in people)
                    {
                        float d = (p.Position-site.Position).sqrMagnitude;
                        if (d>=guardRange || !p.Mobile || !p.Grounded || p.Team.Isolated ||
                            p.Team.Stats.Unarmed || p.Duty==Duty.Evacuated || p.Recovered) continue;
                        int men=p.Team.Stats.Human ? 1 : Town.Guards(p);
                        if (men==0) continue;
                        // A lost site's original army is now attacking.
                        bool friendly=!Hostile(p.Team.Side,f.Side), taking=friendly==site.Lost;
                        if (taking && d>=attackRange) continue;
                        if (friendly) defenders+=men;
                        else
                        {
                            if (attackers==0) (attacker,first)=(p.Team.Alliance,p.Team.Side);
                            else if (attacker!=p.Team.Alliance) attacker=0;
                            attackers+=men;
                        }
                    }
                    float before = site.Capture;
                    // Allies take it together. Armies that are at war contest each other instead of pooling their strength.
                    if (!site.Lost && attacker==0 && attackers>0) continue;
                    // A new attacker must erase its rival's progress before claiming this base.
                    if (sides.Length>2 && !site.Lost && attacker!=0)
                    {
                        if (before>0 && site.Claimant!=attacker) attackers=0;
                        else site.Claimant=attacker;
                    }
                    site.Capture=AdvanceClaim(site,attackers,defenders);
                    if (site.Capture==0) site.Claimant=0;
                    if (site.Lost)
                    {
                        if (site.Capture > 0) continue;
                        site.Lost = false;
                        if (site.Broken || !site.Plan.Pad)
                        {
                            bool rebuilt=site.Broken;
                            site.DeckDamage=0;
                            site.Hits.Clear();
                            if (rebuilt) Map.RefreshBay(site);
                        }
                        if (site.Plan.Base) Changed(Stake.Base,id,f.Side,site.Position,f.Side);
                        relink|=site.Node;
                        Desk(f.Side).LogAt(Ticks,DeskUpdate.Retaken,site.Name+" retaken",true,site.Position);
                        // The other command post needs a fresh observation.
                        continue;
                    }
                    if (before == 0 && site.Capture > 0)
                        Desk(f.Side).LogAt(Ticks,DeskUpdate.SiteOverrun,site.Name+" is being overrun",true,site.Position);
                    if (site.Capture < 1) continue;
                    Fall(f,id);
                    if (site.Plan.Base) Changed(Stake.Base,id,first,site.Position,f.Side);
                    relink|=site.Node;
                    Desk(f.Side).LogAt(Ticks,DeskUpdate.SiteLost,site.Name+" lost",true,site.Position);
                    foreach (var captor in sides)
                    {
                        if (captor.Alliance!=attacker) continue;
                        Desk(captor.Side).SiteReport(SiteKey(f.Side,id),site.Type,site.Position,false,Ticks);
                        Desk(captor.Side).LogAt(Ticks,DeskUpdate.Taken,site.Name+" taken",true,site.Position);
                    }
                }
                // A recaptured post can request a crew before the next staggered road review.
                if (relink) Link(f);
            }
        }

        void Fall(Force f,int id)
        {
            var site=f.Sites[id];
            site.Lost=true;
            site.Capture=1;
            if (site.Plan.Base && f.DeploymentBase==id) f.SelectBase(f.Sites.IndexOf(f.Depot));
            // Settle reservations before a last-FOB loss can end the match.
            for (int i=f.Queue.Count-1;i>=0;--i)
                if (f.Queue[i].At(site) || f.Queue[i].Destination==site) Refund(f,i);
        }
    }
}
