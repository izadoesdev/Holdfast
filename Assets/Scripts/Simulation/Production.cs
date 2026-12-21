using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A standing request owns one purchase or the team it produced. A
    // manually assigned team can cover the same site without being recalled.
    internal sealed class StaffRequest
    {
        readonly List<StaffRequest> watch;
        internal readonly Role Role;
        internal int Due;
        internal string Waiting;
        internal Production Training;
        internal Section Team { get; private set; }
        internal Group Assigned { get; private set; }
        internal bool Cancelled { get; private set; }

        internal StaffRequest(Role role,int due,List<StaffRequest> watch=null)
        {
            Role=role;
            Due=due;
            this.watch=watch;
        }

        internal void Assign(Section team,Group group)
        {
            if (Assigned!=null) Assigned.Staffing=null;
            Team=team;
            Assigned=group;
            if (group!=null) group.Staffing=this;
        }

        internal void Cancel()
        {
            if (Cancelled) return;
            Cancelled=true;
            watch?.Remove(this);
            Assign(null,null);
        }
    }

    public sealed class Production
    {
        internal int Ticket;
        internal const int QueueLimit=12, TicksPerSecond=(int)(1f/Skirmish.Step), RefundSeconds=30, ConvoySeconds=30, ConvoyStaff=3;
        internal const float VehicleRadius=3.2f;
        internal Profile Stats=Profile.Roster[0];
        public Role Role { get => Stats.Family; set => Stats=Profile.Roster[(int)value]; }
        public Site Source, Destination;
        public Site Outpost => Destination?.Type==Works.Outpost ? Destination : null;
        internal StaffRequest Request;
        public int Left, Cost, Staff;
        internal int BlockedSince=-1;
        // Report the last failed dispatch until the FOB tries again.
        internal bool NeedsSlot;
        internal string BlockReason => BlockedSince<0 ? null : NeedsSlot ? "No unit slots" : "FOB exit blocked";
        public bool Fleet, Waiting;
        internal bool UnderAttack => Left>0 && (Source.Capture>0 || Destination?.Capture>0);
        internal bool FieldTruck => Destination==null && !Fleet && Stats==Profile.Roster[(int)Role.Hauler];
        public int Seconds => (Left+TicksPerSecond-1)/TicksPerSecond;
        internal int DispatchSeconds=ConvoySeconds;
        internal int DurationTicks => TicksPerSecond*DispatchSeconds;
        internal float Progress => Mathf.Clamp01(1f-(float)Left/DurationTicks);
        // The first base draws from the map edge. Other bases use their
        // open face first and can send the unit round another side if blocked.
        internal FieldSize Size;
        internal Vector2? MainApproach;
        internal bool Main => MainApproach.HasValue;
        internal int Gate;
        internal Vector2 Front => MainApproach ??
            Footprint.ToWorld(Vector2.down,Vector2.zero,Source.Yaw+90*Gate);

        Vector2 Door(int member,Vector2 front)
        {
            Vector2 door;
            if (!Main) door=Source.Position+front*((Gate%2==0 ? Source.Plan.Depth : Source.Plan.Width)*.5f);
            else if (front.y==0) door=new Vector2(Source.Side>0 ? 0 : Size.Width,Source.Position.y+8+Spread(Gate)*7);
            else door=new Vector2(Source.Position.x+Spread(Gate)*7,front.y>0 ? 0 : Size.Height);
            return door+Vector2.Perpendicular(front)*(Spread(member%3)*1.5f);
        }

        // One or two ranks of up to three, with the leader at the front.
        internal Vector2 Start(int member) => Start(member,Front);

        internal Vector2 Start(int member,Vector2 front)
        {
            var stats=Stats;
            float offset=stats.Human ? 1.5f+((stats.Members-1)/3-member/3)*1.5f : 3.65f;
            return Door(member,front)+front*offset;
        }

        internal static int Spread(int i) => (i+1)/2*(i%2==0 ? -1 : 1);

        internal int RefundIn(int tick) => BlockedSince<0 ? -1 :
            Mathf.Max(0,RefundSeconds-(tick-BlockedSince)/TicksPerSecond);
        internal int Slots => Fleet ? 0 : 1;
        internal Faction Faction;
        public string Name => Fleet ? "Convoy upgrade" : Stats.OrderName(Faction);
    }

    internal sealed partial class Person
    {
        public int Ammo, BlastAmmo;
        internal bool LastBlast;
        internal bool NeedsVehicleAmmo => !Team.Stats.Human && Ammo<Team.Stats.PersonalStores &&
            (!Profile.Battery(Team.Role) || Team.Mission==null);

        internal int ReloadVehicle(ref int stores,int amount)
        {
            if (!NeedsVehicleAmmo) return 0;
            int cost=Team.Stats.RoundCost;
            int taken=Mathf.Min(Mathf.Min(stores,amount)/cost,Team.Stats.PersonalStores-Ammo);
            if (taken<=0) return 0;

            // Fill the smaller pool first. An odd round goes to Punch on ties.
            if (MemberRole==Role.Tank)
                BlastAmmo=Mathf.Clamp((Ammo+taken)/2,BlastAmmo,BlastAmmo+taken);
            Ammo+=taken;
            stores-=taken*cost;
            return taken*cost;
        }

        internal const int Refill=6;
        // Count rounds here. Conversion to stores happens only on refill.
        // Conventional infantry carry about three minutes at close cadence.
        internal static int StartingStores(Role role)
        {
            if (role==Role.Badger) return 24;
            if (role==Role.Sokol) return 12;
            if (Profile.RocketBattery(role)) return Profile.Roster[(int)role].MissionRounds;
            if (role==Role.Mortar) return 48;
            if (role==Role.AntiArmor) return 8;
            if (Profile.Armored(role)) return VehicleLibrary.For(Profile.Roster[(int)role],Faction.Union).Gun.Capacity;
            var (count,pause)=Cadence(role,role==Role.Guard,false);
            float period=pause+(PauseVariation-1)*.5f+(count-1)*BurstInterval;
            const int sustainedSeconds=180;
            return Refill*Mathf.CeilToInt(sustainedSeconds*Production.TicksPerSecond*count/(period*Refill));
        }
    }

    internal sealed partial class Section
    {
        public int Reserve;
        internal Vector2? ExitRally;
        internal Site ExitPost;
        internal bool InboundOrder => ExitPost!=null || ExitRally.HasValue;
        internal int TransferUntil { get; private set; }
        internal void BeginTransfer(int tick) => TransferUntil=tick+Production.TicksPerSecond;
        public int Capacity => Stats.StockLimit(People.Length);
    }

    public sealed partial class Skirmish
    {
        public static int Duration(Role role) => role switch
        {
            Role.Medic => 9,
            Role.Line or Role.Ambulance => 16, Role.Mortar => 20,
            Role.Guard => 21, Role.Sniper => 34,
            Role.Warden => 32, Role.Badger=>35, Role.Sokol=>44, Role.Branik=>40, Role.Katyusha=>56,
            Role.Tank => 48, Role.IFV => 36, Role.AFV => 28, _ => 18
        };

        const int TruckPremium=30;
        internal static int TruckPrice(Force f) => 240+(f.PlannedFleet-1)*TruckPremium;
        public int FleetPrice => TruckPrice(Own);
        public string FleetError() => CheckRecruit(Own,Role.Hauler,true,null,out _).Error;
        public string RecruitError(Role role,Site post=null) => CheckRecruit(Own,role,false,post,out _).Error;

        // Supply quotes the same pickup, price and staff that production will reserve.
        internal string FieldTruckQuote(out (Site source,bool waiting,int cost,int staff) order) =>
            CheckRecruit(Own,Role.Hauler,false,null,out order).Error;

        // The supply map offers a truck only until one is free or on order.
        // Recruit and Support can still deliberately order several.
        internal bool NeedsFieldTruck(Force force)
        {
            foreach (var job in force.Queue)
                if (job.FieldTruck) return false;
            foreach (var unit in Desk(force.Side).Units)
                if (AvailableTruck(unit)) return false;
            return true;
        }

        // Housing needs an excavator. Allow one paid replacement even if housing was lost.
        internal bool ReplacesExcavator(Force f,Role role,bool dispatch=false) =>
            role==Role.Mole && !HasExcavator(f) && (dispatch || !f.Queue.Exists(job=>job.Role==Role.Mole));

        internal OrderCheck CheckRecruit(Force f,Role role,bool fleet,Site post,
            out (Site source,bool waiting,int cost,int staff) order)
        {
            order=default;
            if (Winner!=0) return new OrderCheck("Battle over");
            if (fleet)
            {
                if (role!=Role.Hauler || post!=null) return new OrderCheck("Invalid convoy order");
                if (f.Sites[0].Lost) return new OrderCheck("Main FOB unavailable");
                if (f.PlannedFleet>=DeliverySchedule.FleetLimit) return new OrderCheck("Convoy at maximum size");
            }
            else
            {
                if (!f.Offers(role)) return new OrderCheck("Unit unavailable for this faction");
                if (post?.Type==Works.ForwardBase)
                {
                    if (post.Side!=f.Side || post==f.Sites[0] || post.Lost || !f.Sites.Contains(post))
                        return new OrderCheck("Choose a friendly forward base");
                    if (role==Role.Hauler)
                    {
                        if (post.Priority==Urgency.Paused) return new OrderCheck("Resume this road to add a truck");
                    }
                    else if (post.Run?.Linked!=true && post!=f.SupplyRoot)
                        return new OrderCheck("Forward base not linked");
                }
                else if (post!=null && PostError(f,role,post) is string reason) return new OrderCheck(reason);
            }

            var source=f.ProductionSite(out int depth,fleet,post,post?.Type==Works.ForwardBase && role!=Role.Hauler);
            if (source==null) return new OrderCheck("FOB unavailable");
            var profile=Profile.Roster[(int)role];
            order=(source,depth>0,fleet?TruckPrice(f):profile.Cost,fleet?Production.ConvoyStaff:profile.Personnel);
            if (depth>=Production.QueueLimit) return new OrderCheck(post!=null ? "FOB queue full" : source.Name+" queue full");
            if (!fleet && f.Count+f.Reserved>=f.Slots && !ReplacesExcavator(f,role))
                return new OrderCheck(post!=null ? "Needs a unit slot" :
                    $"Build a bunkhouse for {f.SiteSlots(Works.Bunkhouse)} more slots");
            // Only convoy orders report a supply shortage before a personnel shortage.
            if (fleet) return OrderCheck.Cost(f,order.cost,order.staff);
            var staffing=OrderCheck.Cost(f,0,order.staff);
            return staffing.Success ? OrderCheck.Cost(f,order.cost) : staffing;
        }

        public string Enqueue(Role role,bool fleet=false,Site post=null) => OrderUnit(Company,role,fleet,post);
        internal string Enqueue(Profile unit,Site post=null) => OrderUnit(Company,unit,false,post);

        internal string OrderUnit(Force f,Role role,bool fleet=false,Site post=null,StaffRequest request=null) =>
            OrderUnit(f,Profile.Roster[(int)role],fleet,post,request);

        internal string OrderUnit(Force f,Profile unit,bool fleet=false,Site post=null,StaffRequest request=null)
        {
            var role=unit.Family;
            string error=CheckRecruit(f,role,fleet,post,out var order).Error;
            if (error!=null) return error;
            // An explicit truck destination creates a supply line. Other units deploy here directly.
            if (post==order.source) post=null;
            if (post?.Type==Works.ForwardBase && unit!=Profile.Roster[(int)Role.Hauler]) return "Choose a supply truck";
            if (!f.Offers(unit)) return "Unit unavailable for this faction";
            // The order keeps both endpoints even if the deployment base changes.
            var item=new Production { Size=Map.Size, Stats=unit, Faction=f.Faction, Source=order.source, Destination=post, Request=request, Fleet=fleet, Waiting=order.waiting,
                Cost=order.cost, Staff=order.staff, DispatchSeconds=fleet ? Production.ConvoySeconds : Duration(role) };
            // Landlocked districts bring reinforcements in alongside the freight lane.
            // Use the fixed approach even when the truck is on its return leg.
            if (order.source==f.Sites[0]) item.MainApproach=f.Inbound.Approach;
            item.Left=item.DurationTicks;
            f.Supplies-=item.Cost;
            f.Personnel-=item.Staff;
            f.Reserved+=item.Slots;
            item.Ticket=++f.LastTicket;
            f.Queue.Add(item);
            if (request!=null) request.Training=item;
            Desk(f.Side).LogAt(Ticks,$"{item.Name} queued at {item.Source.Name}"+(post!=null ? " for "+post.Name : ""),
                position:item.Source.Position);
            return null;
        }

        public void CancelProduction(int index,int side=1)
        {
            var f=Of(side);
            if (index<0 || index>=f.Queue.Count || Winner!=0) return;
            var item=f.Queue[index];
            item.Request?.Cancel();
            Refund(f,index);
            // Cancelling the last purchase must not buy the same team again
            // on the next network tick, including an original one-off order.
            if (item.Outpost is Site post && !PostCovered(post,item.Role))
                SetPostRequest(post,item.Role,false);
        }

        // Automatic staffing is purchased at a friendly FOB. A manual assignment
        // can cover the request even on the last tick before production finishes.
        void RefundTraining(StaffRequest request)
        {
            if (request?.Training is not Production item) return;
            var f=Of(item.Source.Side);
            Refund(f,f.Queue.IndexOf(item));
        }

        void Refund(Force f,int index)
        {
            var item=f.Queue[index];
            // Closing a gap moves each later upgrade down one price tier.
            if (item.Fleet)
                for (int i=index+1;i<f.Queue.Count;i++)
                    if (f.Queue[i].Fleet)
                    {
                        f.Queue[i].Cost-=TruckPremium;
                        f.Supplies+=TruckPremium;
                    }
            f.Supplies+=item.Cost;
            f.Personnel+=item.Staff;
            RemoveOrder(f,index);
            Desk(f.Side).LogAt(Ticks,item.Name+" cancelled / refunded");
        }

        static void RemoveOrder(Force f,int index)
        {
            var item=f.Queue[index];
            f.Reserved-=item.Slots;
            if (item.Request!=null) item.Request.Training=null;
            f.Queue.RemoveAt(index);
            if (item.Waiting) return;
            for (int i=index;i<f.Queue.Count;i++)
                if (f.Queue[i].Source==item.Source)
                {
                    f.Queue[i].Waiting=false;
                    break;
                }
        }

        // Visit followers first so a promoted head starts on the next tick.
        void Produce(Force f)
        {
            for (int i=f.Queue.Count-1;i>=0;i--)
            {
                var item=f.Queue[i];
                if (item.Source.Lost || item.Destination?.Lost==true) { Refund(f,i); continue; }
                if (item.Waiting || item.UnderAttack) continue;
                if (item.Left>0 && --item.Left>0) continue;
                // A team can recover between the last staffing review and
                // dispatch. Refund the spare order and keep the request.
                if (item.Outpost is Site post && item.Request!=null && PostCovered(post,item.Role,item.Request))
                {
                    Refund(f,i);
                    continue;
                }
                if (item.BlockedSince>=0 && (Ticks-item.BlockedSince)%Production.TicksPerSecond!=0) continue;
                if (item.Fleet)
                {
                    ++f.Inbound.Fleet;
                    Desk(f.Side).LogAt(Ticks,$"Convoy upgraded / Deliveries every {f.Inbound.Interval}s");
                }
                else
                {
                    bool needsSlot=f.Count>=f.Slots && !ReplacesExcavator(f,item.Role,dispatch:true);
                    if (needsSlot || !TryExit(f,item,out var leg))
                    {
                        item.NeedsSlot=needsSlot;
                        if (item.BlockedSince<0)
                        {
                            item.BlockedSince=Ticks;
                            Desk(f.Side).LogAt(Ticks,$"{item.Source.Name} / {item.BlockReason} / refund in {Production.RefundSeconds}s",
                                true,item.Source.Position);
                        }
                        else if (Ticks-item.BlockedSince>=Production.RefundSeconds*Production.TicksPerSecond)
                        {
                            Refund(f,i);
                            if (item.Request!=null)
                            {
                                item.Request.Due=Ticks+Production.RefundSeconds*Production.TicksPerSecond;
                                item.Request.Waiting=item.BlockReason+" · retrying";
                            }
                            Planner(f)?.PurchaseResult(item.Role,"Blocked",Ticks,needsSlot ? null : item.Source);
                        }
                        continue;
                    }
                    var unit=Muster(f,item.Role,item.Start(0),item.Source.Name,item,leg);
                    unit.ExitPost=item.Outpost;
                    if (item.Destination is { Type:Works.ForwardBase } destination)
                        StartSupply(Desk(f.Side).Units[unit.Id],item.Source,destination,null);
                    else if (item.Request!=null)
                    {
                        item.Request.Assign(unit,Desk(f.Side).Units[unit.Id]);
                        item.Request.Waiting="Leaving FOB";
                    }
                    else if (item.Outpost==null && f.HasRally && f.Depot==item.Source) unit.ExitRally=f.Rally;
                }
                RemoveOrder(f,i);
            }
        }

        // Reserve enough clear ground for the whole section before creating
        // anyone. A blocked gate can use another approach, never a distant spawn.
        internal bool TryExit(Force f,Production item,out Vector2 leg)
        {
            var stats=item.Stats;
            System.Span<Vector2> starts=stackalloc Vector2[stats.Members];
            float radius=stats.Human ? .49f : Production.VehicleRadius;
            bool Clear(Vector2 a,Vector2 b,Vector2 front,bool gate=false)
            {
                if (f.Inbound.Reserved(b,radius) || Underfoot(f,b,radius)) return false;
                var end=gate ? a+front*3 : b;
                if (stats.Human ? WreckInWay(item.Role,a,end,front,radius) :
                    HullBlocked(item.Role,a,end,front)) return false;
                if (f.Inbound.Visible && Battlefield.DistanceToLine(f.Inbound.Position,a,b)<radius+3) return false;
                // Freight advances after the road snapshot. Use the current pose
                // for the lane and check the overhangs at the spawn point.
                foreach (var side in sides)
                foreach (var site in side.Sites)
                {
                    if (site.Lost || site.Run is not { Idle:false, Wrecked:false } run ||
                        !Map.Size.Inside(run.Position)) continue;
                    if (Battlefield.DistanceToLine(run.Position,a,b)<radius+Production.VehicleRadius) return false;
                    if (!gate) continue;
                    if (stats.Human ? InRect(a,run.Position,Vector2.SignedAngle(run.Facing,Vector2.right),
                            2*run.Driver.HalfLength,2*RoadUser.HalfWidth,radius) :
                        Routes.Overlap(item.Role,a,front,Role.Hauler,run.Position,run.Facing)) return false;
                }
                bool point=a.Equals(b);
                foreach (var p in people)
                {
                    if (!p.Mobile || p.Inside) continue;
                    float gap=radius+(p.Team.Stats.Human ? .46f : Production.VehicleRadius);
                    if ((point ? Vector2.Distance(p.Position,a) : Battlefield.DistanceToLine(p.Position,a,b))<gap) return false;
                    if (p.Team.Side==f.Side && p.TravelPending && DistanceSquared(p.Goal,b)<gap*gap) return false;
                }
                return true;
            }

            int gates=item.Main ? 9 : 4;
            for (int gate=0;gate<gates;gate++)
            {
                item.Gate=gate;
                var front=item.Front;
                bool open=true;
                for (int j=0;j<stats.Members && open;j++)
                {
                    var a=starts[j]=item.Start(j,front);
                    open=Map.Routes.OpenSegment(a,a+front*3,stats.Travel) && Clear(a,a,front,true);
                }
                if (!open) continue;
                // At home, navigate around scenery to a free gathering point
                // near the yard. At a forward base sweep a short fan directly
                // away from the building to clear the apron before rallying.
                int lanes=item.Main ? 24 : 9;
                for (int i=0;i<lanes;i++)
                {
                    if (item.Main)
                    {
                        float angle=i*2.39996f;
                        var offset=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle))*(12+i*.35f);
                        leg=f.Yard+offset-starts[0];
                        if (Vector2.Dot(front,leg)<6) continue;
                    }
                    else leg=front*(stats.Human ? 6 : 10)+Vector2.Perpendicular(front)*Production.Spread(i)*(stats.Human ? 2 : 3.5f);
                    open=true;
                    for (int j=0;j<stats.Members && open;j++)
                    {
                        var a=starts[j];
                        var b=a+leg;
                        open=item.Main ? Map.Routes.Reachable(a,b,stats.Travel) && Clear(b,b,front) :
                            Map.Routes.OpenSegment(a,b,stats.Travel) && Clear(a,b,front);
                    }
                    if (open) return true;
                }
            }
            item.Gate=0;
            leg=default;
            return false;
        }

        Section Muster(Force f,Role role,Vector2 entry,string source,Production order=null,Vector2 leg=default)
        {
            var s=Add(f.Side,order?.Stats ?? Profile.Roster[(int)role],NextCall(f,role,order?.Stats),entry,order:order,leg:leg);
            Desk(f.Side).Units[s.Id].Place=s.Accepted.Place=source;
            Desk(f.Side).LogAt(Ticks,order?.Main==true ? $"{s.Call} inbound to {source}" : $"{s.Call} ready at {source}",
                position:order?.Source.Position ?? entry);
            return s;
        }

        bool Parked(int side,Role role,Vector2 at)
        {
            const int reach=12;
            foreach (var truck in vehicles)
                if (truck.Team.Side==side && truck.Team.Role==role && truck.Mobile && !truck.TravelPending &&
                    (truck.Position-at).sqrMagnitude<=reach*reach) return true;
            return false;
        }

        static bool LocalStock(Force f,Site site,Vector2 at,int reach) =>
            site.Side==f.Side && site.Ammo>0 && site.Node && DistanceSquared(site.Position,at)<=reach*reach && ServiceOpen(site);

        internal static bool ServiceOpen(Site site) => !site.Lost && site.Capture<=0 && site.Host?.Collapsed!=true;

        static float WorkRate(Force f,Blueprint plan,Vector2 at)
        {
            if (plan.Type!=Works.Trench && f.Faction==Faction.Union)
                foreach (var site in f.Sites)
                    if (LocalStock(f,site,at,f.ResupplyReach))
                        return plan.DirectRate*(1+f.WorkshopPercent/100f);
            return plan.DirectRate;
        }

        internal bool FieldStation(Section truck)
        {
            if (truck.Role!=Role.Hauler || truck.Company.Faction!=Faction.Frontier || truck.Reserve<=0 ||
                truck.Safe || truck.Wiped || truck.Isolated || truck.Supply!=null || truck.InboundOrder || truck.Work!=null ||
                Ticks<truck.TransferUntil || truck.AwaitingOrder(Desk(truck.Side).Units[truck.Id])) return false;
            var driver=truck.Leader;
            return driver.Mobile && driver.HasTeamOrder && !driver.TravelPending &&
                driver.Duty is Duty.Waiting or Duty.Holding && driver.Velocity.sqrMagnitude<.01f &&
                !Map.OnRoad(driver.Position);
        }

        bool FieldStationAt(Force f,Vector2 at)
        {
            if (f.Faction!=Faction.Frontier) return false;
            int reach=f.TruckReach;
            foreach (var driver in vehicles)
                if (driver.Team.Side==f.Side && driver.Team.Role==Role.Hauler &&
                    DistanceSquared(driver.Position,at)<=reach*reach && FieldStation(driver.Team)) return true;
            return false;
        }

        static void Transfer(ref int from,ref int to,int capacity,int rate)
        {
            int amount=Mathf.Min(from,Mathf.Min(rate,capacity-to));
            from-=amount;
            to+=amount;
        }

        // Personal vehicle loads and cargo share the sender's transfer budget.
        // A parked carrier can supply another vehicle, never its own load.
        static int ReceiveStores(Section s,ref int stores,int budget,bool allowCargo,int keep=0)
        {
            int before=stores;
            if (!s.Stats.Human && s.Leader.NeedsVehicleAmmo)
            {
                budget=Mathf.Max(budget,s.Stats.RoundCost);
                budget-=s.Leader.ReloadVehicle(ref stores,budget);
            }
            // A vehicle's own weapon may draw the last round, its cargo may not.
            if (s.Stats.Cargo>0) budget=Mathf.Min(budget,Mathf.Max(0,stores-keep));
            if ((s.Stats.Human || allowCargo) && s.Reserve<s.Capacity)
                Transfer(ref stores,ref s.Reserve,s.Capacity,budget);
            return before-stores;
        }

        public const int InfantryReach=35;

        static bool ReloadInfantry(Person p,Profile member,ref int stores,int budget)
        {
            int cost=member.RoundCost;
            int rounds=Mathf.Min(member.PersonalStores-p.Ammo,Mathf.Min(stores,budget)/cost);
            if (rounds<=0) return false;
            stores-=rounds*cost;
            p.Ammo+=rounds;
            return true;
        }

        static bool IssueLocalAmmo(Section s,int turn,ref (int issued,int nextDry) draw,bool dry)
        {
            if (!s.Stats.Human || s.Wiped || s.Safe || s.Isolated) return false;
            // Stocks only decrease during the dry rounds. A skipped weapon cannot qualify later.
            for (int i=dry ? draw.nextDry : 0;i<s.People.Length;i++)
            {
                var p=s.People[(i+turn)%s.People.Length];
                if (!p.Mobile || dry && p.Ammo!=0) continue;
                var member=s.Stats.Member(p.Slot);
                if (p.Ammo>=member.PersonalStores) continue;
                int slot=1<<p.Slot;
                int paid=(draw.issued & slot)!=0 ? member.RoundCost : 0;
                int budget=dry ? member.RoundCost : Person.Refill-paid;
                if (budget<member.RoundCost) continue;
                foreach (var site in s.Company.Sites)
                {
                    if (!LocalStock(s.Company,site,p.Position,InfantryReach) ||
                        !ReloadInfantry(p,member,ref site.Ammo,budget)) continue;
                    draw.issued|=slot;
                    if (dry)
                    {
                        draw.nextDry=i+1;
                        return draw.nextDry<s.People.Length;
                    }
                    break;
                }
            }
            if (dry) draw.nextDry=s.People.Length;
            return false;
        }

        // Half-second stock transfers. A truck on a line reserves its load
        // for the chosen recipient. Unassigned trucks still serve nearby units.
        internal void Distribute(Force f)
        {
            roadsCounted=false;
            var teams=Teams(f.Side);
            foreach (var s in teams)
                if (s.Supply!=null) AdvanceSupply(s,s.Supply);

            // Report a depleted shelf once after all nearby squads have drawn from it.
            System.Span<int> stock=stackalloc int[f.Sites.Count];
            for (int i=1;i<f.Sites.Count;i++) stock[i]=f.Sites[i].Ammo;

            // Share even the last delivery one dry weapon per squad at a time.
            // Track paid slots through top-ups and reserve draws this tick only.
            int turn=Ticks/10;
            System.Span<(int issued,int nextDry)> draws=stackalloc (int,int)[teams.Count];
            draws.Clear();
            bool again;
            do
            {
                again=false;
                for (int i=0;i<teams.Count;i++)
                {
                    var s=teams[(i+turn)%teams.Count];
                    again|=IssueLocalAmmo(s,turn,ref draws[s.Id],dry:true);
                }
            } while (again);
            for (int i=0;i<teams.Count;i++)
            {
                var s=teams[(i+turn)%teams.Count];
                IssueLocalAmmo(s,turn,ref draws[s.Id],dry:false);
            }

            foreach (var s in teams)
            {
                if (s.Supply!=null || s.Wiped || s.Safe || s.Isolated) continue;
                var leader=s.Leader;
                if (!leader.Mobile) continue;
                bool freight=s.Stats.Cargo>0;
                bool vehicle=!s.Stats.Human;
                if (vehicle && leader.TravelPending) continue;
                var at=leader.Position;
                if (s.Reserve<s.Capacity || vehicle && leader.NeedsVehicleAmmo)
                {
                    foreach (var depot in f.Sites)
                    {
                        if (!LocalStock(f,depot,at,f.ResupplyReach)) continue;
                        if (ReceiveStores(s,ref depot.Ammo,freight?FreightRate:18,true,Floor(f,depot))==0) continue;
                        if (vehicle) s.BeginTransfer(Ticks);
                        break;
                    }
                    if (vehicle ? leader.NeedsVehicleAmmo : s.Reserve<s.Capacity)
                        foreach (var truck in vehicles)
                        {
                            if (truck.Team==s || truck.Team.Side!=f.Side || truck.Team.Stats.Cargo==0 || truck.Team.Supply!=null || truck.TravelPending ||
                                !truck.Mobile || truck.Team.Reserve==0) continue;
                            int reach=truck.Team.Stats.ArmoredSupply ? f.ArmorSupplyReach : f.TruckReach;
                            if ((truck.Position-at).sqrMagnitude>reach*reach) continue;
                            if (ReceiveStores(s,ref truck.Team.Reserve,truck.Team.Stats.ArmoredSupply?6:TruckRate,false)==0) continue;
                            if (vehicle) s.BeginTransfer(Ticks);
                            truck.Team.BeginTransfer(Ticks);
                            break;
                        }
                }
                if (vehicle) continue;
                for (int i=0;i<s.People.Length && s.Reserve>0;i++)
                {
                    var p=s.People[(i+turn)%s.People.Length];
                    if (!p.Mobile || (draws[s.Id].issued & (1<<p.Slot))!=0 || DistanceSquared(p.Position,at)>=225) continue;
                    ReloadInfantry(p,s.Stats.Member(p.Slot),ref s.Reserve,Person.Refill);
                }
            }
            for (int i=1;i<f.Sites.Count;i++)
            {
                var site=f.Sites[i];
                if (site.Ammo==stock[i] || !Site.LowSupply(site.Ammo,site.Goal) ||
                    site.Ammo>0 && Site.LowSupply(stock[i],site.Goal)) continue;
                if (RadioCut(site)) site.NextReport=Ticks;
                else
                {
                    ReportStock(f,site,site.Type==Works.Outpost ? 4 : 2);
                    site.NextReport=Ticks+600;
                }
            }
        }
    }
}
