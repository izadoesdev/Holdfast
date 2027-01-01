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
        internal const int TicksPerSecond=(int)(1f/Skirmish.Step), RefundSeconds=30, ConvoySeconds=30, ConvoyStaff=3;
        internal const float VehicleRadius=3.2f, RankGap=1.5f;
        internal Profile Stats=Profile.Roster[0];
        public Role Role { get => Stats.Family; set => Stats=Profile.Roster[(int)value]; }
        public Site Source, Destination;
        public Site Outpost => Destination?.Plan.Ring==true ? Destination : null;
        internal StaffRequest Request;
        public int Left, Cost, Staff;
        // Orders are paid for in the order they were given, each as soon as its supplies and people are in.
        internal bool Paid;
        internal string Short => Paid ? null : Pad!=null ? WaitsForPad : Force.Short(Cost,Staff);
        // The helipad it was ordered for, until that stands. Meanwhile it holds no money and no place in line at a base,
        // and Source names only the base it was ordered from.
        internal Assignment Pad;
        internal const string WaitsForPad="Waits for the helipad";
        internal bool At(Site source) => Pad==null && Source==source;
        internal int BlockedSince=-1;
        // Report the last failed dispatch until the FOB tries again.
        internal string BlockReason => BlockedSince<0 ? null : Stats.Helicopter ? "Helipad taken" : "Base exit blocked";
        public bool Fleet;
        internal bool CanDirect => !Fleet && Destination==null && Request==null;
        internal const string Assigned="This unit already goes to a post or a supply truck";
        internal Request? Arrival;
        internal Vector2 MoveTo;
        internal Structure Enter;
        internal bool HoldFire, Reinforcement;
        // Each base works on one order at a time.
        public bool Waiting => Pad!=null || Force.QueueDepth(Source,this)>0;
        internal bool UnderAttack => Left>0 && Pad==null && (Source.Capture>0 || Destination?.Capture>0);
        internal bool FieldTruck => Destination==null && !Fleet && Stats==Profile.Roster[(int)Role.Hauler];
        public int Seconds => (Left+TicksPerSecond-1)/TicksPerSecond;
        internal int DurationTicks => TicksPerSecond*(Fleet ? ConvoySeconds : Skirmish.Duration(Role));
        internal float Progress => Mathf.Clamp01(1f-(float)Left/DurationTicks);

        internal Production(Force force,Site source)
        {
            Force=force;
            Source=source;
        }

        [LanLocal("Owning force")] internal readonly Force Force;
        // Landlocked districts bring reinforcements to the first base from the map edge, alongside the freight
        // lane. Other bases use their open face first and can send the unit round another side if blocked.
        internal bool Main => Source.MainYard;
        internal int Gate;
        internal Vector2 Front => Main ? Force.Inbound.Direction : Face(Gate);
        Vector2 Face(int gate) => Footprint.ToWorld(Vector2.down,Vector2.zero,Source.Yaw+90*gate);

        // The way out a vehicle parked like this keeps closed while a finished unit cannot leave this base.
        internal IPasser ExitPast(Vector2 at,Vector2 facing,Vector2 half)
        {
            if (Main || BlockedSince<0) return null;
            for (int gate=0;gate<4;gate++)
            {
                var exit=new Exit(Source.Position,Face(gate),Source.Plan.Radius+10);
                if (exit.Meets(at,facing,half)) return exit;
            }
            return null;
        }

        sealed class Exit : IPasser
        {
            readonly Routes.Strip way;
            public Vector2 Heading { get; }
            internal Exit(Vector2 from,Vector2 front,float length) { Heading=front; way=new(from,from+front*length,VehicleRadius); }
            public bool Meets(Vector2 at,Vector2 facing,Vector2 half) => way.Touches(at,facing,half);
        }

        internal const int MainGates=9, GateSpacing=7;
        static Vector2 MainDoor(Vector2 yard,FieldSize size,Vector2 front,int gate) => front.y==0 ?
            new Vector2(front.x>0 ? 0 : size.Width,yard.y+8+Spread(gate)*GateSpacing) :
            new Vector2(yard.x+Spread(gate)*GateSpacing,front.y>0 ? 0 : size.Height);

        // Keep a turning apron between the two outer gates. A truck can enter
        // in one file and leave the gatehouse in another.
        internal static Routes.Strip Apron(Vector2 yard,FieldSize size,Vector2 front)
        {
            var a=MainDoor(yard,size,front,MainGates-1);
            var b=MainDoor(yard,size,front,MainGates-2);
            return new Routes.Strip(a,b,(b-a).magnitude*.5f,VehicleRadius);
        }

        Vector2 Door(int member,Vector2 front)
        {
            Vector2 door;
            if (!Main) door=Source.Position+front*Source.Plan.Edge(Gate);
            else door=MainDoor(Source.Position,Force.Size,front,Gate);
            return door+Vector2.Perpendicular(front)*(Spread(member%3)*RankGap);
        }

        // One or two ranks of up to three, with the leader at the front.
        internal Vector2 Start(int member) => Start(member,Front);

        internal Vector2 Start(int member,Vector2 front)
        {
            if (Stats.Helicopter) return Source.Position;
            var stats=Stats;
            float offset=stats.Human ? RankGap+((stats.Members-1)/3-member/3)*RankGap : 3.65f;
            if (!Main && !stats.Human) offset=Mathf.Max(offset,Routes.WreckSize(stats,stats.VehicleFor(Force.Faction)).x+.1f);
            return Door(member,front)+front*offset;
        }

        internal static int Spread(int i) => (i+1)/2*(i%2==0 ? -1 : 1);

        internal int RefundIn(int tick) => BlockedSince<0 ? -1 :
            Mathf.Max(0,RefundSeconds-(tick-BlockedSince)/TicksPerSecond);
        // The paid complement stays fixed even if the yard fills up while the order is travelling.
        internal bool Mounted => Role==Role.IFV && Staff>Stats.PersonnelFor(Force.Faction);
        internal int Units => Fleet ? 0 : Mounted ? 2 : 1;
        public string Name => Fleet ? "Convoy upgrade" : Stats.OrderName(Force.Faction,Mounted);
    }

    internal sealed partial class Person
    {
        public int Ammo, BlastAmmo;
        internal int LoadLimit => Member.Sidearm.StoresFor(Team.Equipment);
        internal bool LastBlast;
        const int BankCost=6;
        internal static int MissileCost => Profile.Roster[(int)Role.AntiArmor].RoundCost;
        internal bool NeedsVehicleAmmo => VehicleRefillCost>0;
        internal int UnsafeUntil, SupplyFrom, SupplyReady, SupplySeen=-1;
        internal const int QuietTicks=10*Production.TicksPerSecond, HandoverTicks=45*Production.TicksPerSecond;

        // A crew must stay alongside the same supplier. Each side can interrupt the job.
        internal bool CanReceiveFrom(Person driver,int tick)
        {
            if (Team.Role is not (Role.Tank or Role.IFV) && !Profile.TankHunter(Team.Role) && !Profile.Battery(Team.Role)) return true;
            // Belts and smoke alone can pass on the regular supply round.
            int cost=Rearm(heavyOnly:true).minimum;
            if (cost==0 || driver.Team.Reserve<cost) return true;
            if (tick<UnsafeUntil || tick<driver.UnsafeUntil || TravelPending || driver.TravelPending ||
                Velocity.sqrMagnitude>.04f || driver.Velocity.sqrMagnitude>.04f) return false;
            if (SupplySeen==tick && SupplyFrom!=driver.Key) return false;
            if (SupplySeen<0 || tick-SupplySeen>10 || SupplyFrom!=driver.Key ||
                UnsafeUntil>SupplySeen || driver.UnsafeUntil>SupplySeen)
            {
                SupplyFrom=driver.Key;
                SupplyReady=tick+HandoverTicks;
            }
            SupplySeen=tick;
            return tick>=SupplyReady;
        }

        internal int VehicleRefillCost => Rearm().minimum;

        // Every magazine of a vehicle, in the order it is filled. With nothing to spend this is the bill: the smallest
        // indivisible refill gates unloading, the total travels in the same roll call.
        internal (int minimum,int total,int spent) Rearm(int budget=0,bool heavyOnly=false)
        {
            if (Team.Stats.Human) return default;
            bool firing=Team.Mission!=null && Profile.Battery(Team.Role);
            if (firing) budget=0;
            int minimum=int.MaxValue, total=0, spent=0;
            int Take(int missing,int cost)
            {
                if (missing<=0) return 0;
                minimum=Mathf.Min(minimum,cost);
                total+=missing*cost;
                int count=Mathf.Min(missing,(budget-spent)/cost);
                spent+=count*cost;
                return count;
            }
            int taken=Take(LoadLimit-Ammo,Team.Stats.RoundCost);
            // Fill the smaller pool first. An odd round goes to Punch on ties.
            if (taken>0 && Team.Stats.BlastFor(Team.Equipment)>0)
                BlastAmmo=Mathf.Clamp((Ammo+taken)/2,BlastAmmo,BlastAmmo+taken);
            Ammo+=taken;
            if (!heavyOnly) Crew.SmokeSpent-=Take(Crew.SmokeSpent,BankCost);
            Crew.InterceptorsSpent-=Take(Crew.InterceptorsSpent,VehicleCrew.InterceptorCost);
            Crew.FlaresSpent-=Take(Crew.FlaresSpent,VehicleCrew.FlareCost);
            if (Stations!=null)
            {
                for (int i=0;i<Stations.Length;i++)
                {
                    ref readonly var gun=ref Team.Vehicle.Secondary[i];
                    if (heavyOnly && gun.Weapon==Weapon.MountedGun) continue;
                    Stations[i].Ammo+=Take(gun.Gun.Capacity-Stations[i].Ammo,gun.RoundCost);
                }
                SpareMissiles+=Take(Team.Vehicle.SpareMissiles-SpareMissiles,MissileCost);
            }
            return (firing || minimum==int.MaxValue ? 0 : minimum,total,spent);
        }

        internal int ReloadVehicle(ref int stores,int amount)
        {
            int spent=Rearm(Mathf.Min(stores,amount)).spent;
            stores-=spent;
            return spent;
        }

        internal const int Refill=6;
        internal const int GrenadeCost=6;
        internal int GrenadeLoad => Team.Stats.AssaultSquad ? 2 : 0;
        internal bool FullLoad => Ammo>=LoadLimit && Grenades>=GrenadeLoad && PieceCost==0;
        // What the next thing costs that comes in one piece, from the shelf and not out of a squad's pouches: a missile,
        // a round for the launcher on his back, the team's charge. Zero if he has them all.
        internal int PieceCost => !Mobile ? 0 :
            MissingRound ? Team.Stats.ShoulderCost(Team.Equipment,Slot) :
            Team.ChargeSpent && Team.Stats.BearsCharge(Slot) ? Skirmish.DemolitionCost : 0;
        bool MissingRound => Team.Stats.Human && BlastAmmo<Team.Stats.ShoulderLoad(Team.Equipment,Slot);

        // A piece arrives whole, whatever the pace of loose rounds.
        internal bool TakePiece(ref int stores)
        {
            int cost=PieceCost;
            if (cost==0 || stores<cost) return false;
            stores-=cost;
            if (MissingRound)
            {
                ++BlastAmmo;
                // His loader takes every second one.
                if (Member.CarriesLauncher) Sling+=Mathf.Clamp(BlastAmmo/2-Sling,0,1);
            }
            else Team.ChargeSpent=false;
            return true;
        }
        // Count rounds here. Conversion to stores happens only on refill.
        // Conventional infantry carry about three minutes at close cadence.
        internal static int StartingStores(Weapon weapon)
        {
            var clock=FireClock.For(weapon==Weapon.Machinegun ? FireClass.Medium :
                weapon==Weapon.Marksman ? FireClass.Marksman : FireClass.Rifle,steady:true);
            const int minutes=3;
            return Refill*((minutes*clock.Rate+Refill-1)/Refill);
        }
    }

    public sealed partial class Force
    {
        internal Commander Support;
        internal int HandoverReach(Profile driver) => driver.ArmoredSupply ? ArmorSupplyReach : TruckReach;
    }

    internal sealed partial class Section
    {
        public int Reserve;
        // The one to be handed the next missile, launcher or charge, but nobody twice in one delivery.
        internal Person NextPiece(int issued=0)
        {
            foreach (var p in People) if ((issued & (1<<p.Slot))==0 && p.PieceCost>0) return p;
            return null;
        }
        // Parked, loaded and on no supply line, it hands its stores to anyone who comes close. Recruits
        // and repairs come from the same trucks.
        internal bool SuppliesNearby => Stats.Cargo>0 && Supply==null && Reserve>0 &&
            Leader is { Mobile:true, TravelPending:false } && !Leader.Crew.Disabled;
        internal int PurchaseTicket;
        internal Vector2? ExitRally;
        internal Site ExitPost;
        internal bool InboundOrder => ExitPost!=null || ExitRally.HasValue;
        internal int TransferUntil { get; private set; }
        internal void BeginTransfer(int tick) => TransferUntil=tick+Production.TicksPerSecond;
        public int Capacity => Stats.StockLimit(People.Length);
    }

    public sealed partial class Skirmish
    {
        public static int Duration(Role role) => Profile.Roster[(int)role].Seconds;

        // The supply map offers a truck only until one is free or on order.
        // Recruit and Support can still deliberately order several.
        internal bool NeedsFieldTruck(Force force) => !force.Queue.Exists(static job=>job.FieldTruck) &&
            !Desk(force.Side).Units.Exists(unit=>AvailableTruck(unit));

        // A disabled one still has a crew and can be repaired.
        internal bool HasExcavator(Force f) => Desk(f.Side).Units.Exists(static g=>g.Role==Role.Mole && g.Ready);

        internal OrderCheck CheckRecruit(Force f,Role role,bool fleet,Site post,
            out (Site source,int depth,int cost,int staff,bool mounted) order,bool mounted=false)
            => CheckRecruit(f,Profile.Find(role),fleet,post,out order,mounted);

        internal OrderCheck CheckRecruit(Force f,Profile unit,bool fleet,Site post,
            out (Site source,int depth,int cost,int staff,bool mounted) order,bool mounted=false)
        {
            var check=RecruitBill(f,unit,fleet,post,out order,mounted);
            return !fleet && check.Success && ExitsWatched(f,order.source,unit) ? check.Watched : check;
        }

        // The same without a look at the way out, which costs a sight line for every gun on report.
        internal OrderCheck RecruitBill(Force f,Profile unit,bool fleet,Site post,
            out (Site source,int depth,int cost,int staff,bool mounted) order,bool mounted=false)
        {
            order=default;
            if (Winner!=0) return new OrderCheck("Battle over");
            var role=unit.Family;
            if (fleet && (role!=Role.Hauler || post!=null)) return new OrderCheck("The convoy can't do that");
            if (!f.Offers(unit)) return new OrderCheck("Your army doesn't have this unit");
            // The quote stands when the order is refused, so a menu can show what it would take.
            (order.cost,order.staff,order.mounted)=f.RecruitOffer(unit,fleet,mounted);
            bool waits=false;
            if (unit.Helicopter)
            {
                var (pad,coming)=PadFor(f,post);
                waits=coming!=null;
                if (pad==null && !waits) return new OrderCheck("Choose an operational helipad");
                post=pad;
            }
            order.source=waits ? f.Depot : f.ProductionSite(out order.depth,fleet,post,
                direct:unit.Helicopter || post?.Plan.Base==true && role!=Role.Hauler);
            if (fleet)
            {
                if (order.source==null) return new OrderCheck("Your HQ is lost");
            }
            else if (post?.Plan.Base==true)
            {
                if (post.Side!=f.Side || post==f.Sites[0] || post.Lost || !f.Sites.Contains(post))
                    return new OrderCheck("Choose a friendly forward base");
                if (role!=Role.Hauler && !post.Linked && post!=f.SupplyRoot)
                    return new OrderCheck("Forward base not linked");
            }
            else if (!unit.Helicopter && post!=null && PostError(f,role,post) is string reason) return new OrderCheck(reason);

            if (order.source==null) return new OrderCheck("This base is lost");
            var bill=f.Payable(order.cost,order.staff,recruits:true);
            if (!bill.Success) return bill;
            return new OrderCheck(null,bill.Missing,role==Role.Hauler && post?.Priority==Urgency.Paused ?
                "Its truck waits until the road is resumed" : null);
        }

        // Where a helicopter ordered now would come in: a pad that works, or else the first one on order. Neither means
        // that one has to be built.
        internal (Site pad,Assignment coming) PadFor(Force f,Site post=null)
        {
            if ((post ?? Landing.NearestPad(f,f.Yard)) is Site pad) return (Landing.Serves(f,pad) ? pad : null,null);
            return (null,f.Works.Find(static job=>job.Plan.Pad));
        }

        // A helipad and the helicopter it is built for, as one order. The quote stands when it is refused.
        internal OrderCheck CheckPadFor(Force f,Profile unit,
            out ((int cost,int staff) pad,(int cost,int staff) craft) price)
        {
            var plan=Blueprint.Of(Works.Helipad);
            var (cost,staff,_)=f.RecruitOffer(unit);
            price=((plan.Cost,plan.Staff),(cost,staff));
            if (!unit.Helicopter || !f.Offers(unit)) return new OrderCheck("Your army doesn't have this unit");
            var check=CheckBuild(f,Works.Helipad);
            return check.Success ? f.Payable(plan.Cost+cost,plan.Staff+staff,recruits:true) : check;
        }

        internal OrderCheck CommissionPadFor(Force f,Profile unit,Vector2 at,float yaw,IList<Group> crews=null,bool queue=false)
        {
            var check=CheckPadFor(f,unit,out var price);
            if (!check.Success) return check;
            int first=f.Works.Count;
            check=Commission(f,Works.Helipad,at,null,yaw,crews,queue);
            if (!check.Success) return check;
            var pad=f.Works[first];
            pad.ForAircraft=true;
            Enqueue(f,new Production(f,f.Depot) { Stats=unit, Pad=pad, Cost=price.craft.cost, Staff=price.craft.staff });
            return check;
        }

        // Asked for whoever looks at this machine, never by the rules: his picture knows which of the reported vehicles burnt out.
        internal bool ExitsWatched(Force f,Site source,Profile unit) => f==Own && source!=f.Sites[0] &&
            GunsAtExit(f,source,unit,key=>Picture(f.Side)?.WreckIndex(key)>=0) is >0 and <int.MaxValue;

        internal OrderCheck Purchase(Force f,Profile unit,bool fleet=false,Site post=null,StaffRequest request=null,bool mounted=false)
        {
            var check=CheckRecruit(f,unit,fleet,post,out var order,mounted);
            if (!check.Success) return check;
            // An explicit truck destination creates a supply line. Other units deploy here directly.
            if (post==order.source) post=null;
            if (post?.Plan.Base==true && unit!=Profile.Roster[(int)Role.Hauler]) return new OrderCheck("Choose a supply truck");
            // The order keeps both endpoints even if the deployment base changes.
            var item=new Production(f,order.source) { Stats=unit, Destination=post, Request=request, Fleet=fleet,
                Cost=order.cost, Staff=order.staff,
                Pad=unit.Helicopter && !Landing.Serves(f,order.source) ? PadFor(f).coming : null };
            if (request!=null) request.Training=item;
            Enqueue(f,item,post);
            return default;
        }

        void Enqueue(Force f,Production item,Site post=null)
        {
            item.Left=item.DurationTicks;
            item.Ticket=++f.LastTicket;
            f.Queue.Add(item);
            PayOrders(f);
            Desk(f.Side).LogAt(Ticks,DeskUpdate.Info,item.Pad!=null ? item.Name+" ordered / "+Production.WaitsForPad :
                $"{item.Name} queued at {item.Source.Name}"+(post!=null ? " for "+post.Name : ""),
                position:item.Pad?.Start ?? item.Source.Position);
        }

        // The pad stands: from here on they are two separate things, and the helicopter is paid and built like any other order.
        static void OpenPad(Force f,Assignment job,Site pad)
        {
            foreach (var item in f.Queue)
                if (item.Pad==job) (item.Pad,item.Source)=(null,pad);
        }

        // Nobody can come to a pad that is not built any more.
        void DropPad(Force f,Assignment job)
        {
            for (int i=f.Queue.Count-1;i>=0;i--)
                if (f.Queue[i].Pad==job) Refund(f,i);
        }

        // A pad placed for a helicopter goes with the last one that waits for it.
        internal static bool TakesPad(Force f,Production item) =>
            item.Pad is { ForAircraft:true } && !f.Queue.Exists(other=>other!=item && other.Pad==item.Pad);

        // What cancelling gives back: both of a pair while the pad is not finished.
        internal static (int supplies,int people) Returned(Force f,Production item) =>
            TakesPad(f,item) ? Returned(item.Pad) : item.Paid ? (item.Cost,item.Staff) : default;
        internal static (int supplies,int people) Returned(Assignment job) =>
            (job.CancellationRefund,job.Funded ? job.Staff : 0);

        internal string ArrivalOrder(Force force,BattleOrder order)
        {
            if (Winner!=0) return BattleOrder.Stale;
            foreach (var job in force.Queue)
            {
                if (job.Ticket!=order.Ticket) continue;
                if (!job.CanDirect) return Production.Assigned;
                if (order.Kind is Request.HoldFire or Request.FireAtWill)
                {
                    if (!HasFireControl(job.Stats)) return "Select an armed unit";
                    job.HoldFire=order.Kind==Request.HoldFire;
                    return null;
                }
                bool unload=order.Kind is Request.Unload or Request.DropOff;
                if (unload && !job.Mounted) return "Select a vehicle with soldiers in it";
                if (order.Kind==Request.Garrison && !job.Stats.Human) return "Select infantry first";
                if (order.House is { Holdable:false }) return "Nobody can go into that building";
                bool moving=order.Kind is Request.Move or Request.DropOff;
                var point=moving ? MoveGoal(order.Point) : default;
                if (moving && MoveError(job.Stats,point) is string error) return error;
                job.Arrival=order.Kind;
                job.MoveTo=point;
                job.Enter=order.House;
                return null;
            }
            // A guest can still be aiming when the host dispatches this exact purchase.
            var unit=ArrivalByTicket(force,order.Ticket);
            return unit==null ? BattleOrder.Stale : order.SendToArrival(this,unit);
        }

        internal Group ArrivalByTicket(Force force,int ticket)
        {
            foreach (var team in Teams(force.Side))
                if (team.PurchaseTicket==ticket) return Desk(force.Side).Units[team.Id];
            return null;
        }

        // Sites come first, where a crew stands and waits. The first order that is short keeps the ones behind it waiting:
        // otherwise cheap ones would eat up its price.
        static void PayOrders(Force f)
        {
            foreach (var job in f.Works)
                if (!job.Funded && !(job.Funded=f.Pay(job.Paid,job.Staff))) return;
            foreach (var item in f.Queue)
                if (!item.Paid && item.Pad==null && !(item.Paid=f.Pay(item.Cost,item.Staff))) return;
        }

        public void CancelProduction(int index,int side=1)
        {
            var f=Of(side);
            if (index<0 || index>=f.Queue.Count || Winner!=0) return;
            var item=f.Queue[index];
            if (TakesPad(f,item)) { Cancel(item.Pad); return; }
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

        void Refund(Force f,int index,string why=null)
        {
            var item=f.Queue[index];
            if (item.Fleet)
                for (int i=index+1;i<f.Queue.Count;i++)
                    if (f.Queue[i].Fleet)
                    {
                        f.Queue[i].Cost-=Force.TruckPremium;
                        if (f.Queue[i].Paid) f.Supplies+=Force.TruckPremium;
                    }
            if (item.Paid)
            {
                f.Supplies+=item.Cost;
                f.Personnel+=item.Staff;
            }
            RemoveOrder(f,index);
            Desk(f.Side).LogAt(Ticks,DeskUpdate.Info,item.Name+(why==null ? " cancelled" : " cancelled / "+why)+(item.Paid ? " / refunded" : null),why!=null);
        }

        static void RemoveOrder(Force f,int index)
        {
            var item=f.Queue[index];
            if (item.Request!=null) item.Request.Training=null;
            f.Queue.RemoveAt(index);
        }

        // Visit followers first so a promoted head starts on the next tick.
        void Produce(Force f)
        {
            PayOrders(f);
            for (int i=f.Queue.Count-1;i>=0;i--)
            {
                var item=f.Queue[i];
                if (item.Pad==null && item.Source.Lost || item.Destination?.Lost==true) { Refund(f,i); continue; }
                if (!item.Paid || item.Waiting || item.UnderAttack) continue;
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
                    int extra=DeliverySchedule.WaitingStores(f.Inbound.Fleet);
                    Desk(f.Side).LogAt(Ticks,DeskUpdate.Built,$"Convoy upgraded / Deliveries every {TimeLabel.Seconds(f.Inbound.Interval)}"+
                        (extra>0 ? $" / +{extra} supplies per load" : ""));
                }
                else
                {
                    if (item.Stats.Helicopter && MakesRoom(f,item.Source)) { item.BlockedSince=-1; continue; }
                    if (!TryExit(f,item,out var leg))
                    {
                        if (item.BlockedSince<0)
                        {
                            item.BlockedSince=Ticks;
                            Desk(f.Side).LogAt(Ticks,DeskUpdate.ExitBlocked,$"{item.Source.Name} / {item.BlockReason} / refund in {TimeLabel.Seconds(Production.RefundSeconds)}",
                                true,item.Source.Position);
                        }
                        else if (Ticks-item.BlockedSince>=Production.RefundSeconds*Production.TicksPerSecond)
                        {
                            Refund(f,i,item.BlockReason);
                            if (item.Request!=null)
                            {
                                item.Request.Due=Ticks+Production.RefundSeconds*Production.TicksPerSecond;
                                item.Request.Waiting=item.BlockReason+" · retrying";
                            }
                            Planner(f)?.PurchaseResult(item.Role,"Blocked",Ticks,item.Source);
                        }
                        continue;
                    }
                    var unit=Muster(f,item.Role,item.Start(0),item.Source.Name,item,leg);
                    if (item.Mounted) Muster(f,Role.Line,unit.Position,item.Source.Name,carrier:unit);
                    if (unit.Stats.Human) unit.ExitPost=item.Outpost;
                    else unit.ExitRally=item.Outpost?.Host.Door;
                    if (item.Destination is { Plan: { Base:true } } destination)
                        StartSupply(Desk(f.Side).Units[unit.Id],item.Source,destination,null);
                    else if (item.Request!=null)
                    {
                        item.Request.Assign(unit,Desk(f.Side).Units[unit.Id]);
                        item.Request.Waiting="Leaving base";
                    }
                    else if (item.CanDirect)
                    {
                        unit.PurchaseTicket=item.Ticket;
                        if (f.Depot==item.Source) unit.ExitRally=f.Rally;
                        if (item.Reinforcement && item.Arrival==null && !unit.ExitRally.HasValue)
                            unit.ExitRally=ReinforceStreet(Desk(f.Side).Units[unit.Id]);
                        if (item.Arrival is Request kind)
                        {
                            var order=new BattleOrder(kind){Point=item.MoveTo,House=item.Enter};
                            if (order.SendToArrival(this,Desk(f.Side).Units[unit.Id]) is string error)
                                Desk(f.Side).LogAt(Ticks,DeskUpdate.Info,unit.Call+" / "+error,true,unit.Position,unit:unit.Id);
                        }
                        if (item.HoldFire) unit.DirectFire(Ticks,hold:true);
                    }
                }
                RemoveOrder(f,i);
            }
        }

        // Parked where its own side has to pass, in the convoy's lane or a base's exit, a vehicle makes room
        // as it would for any other driver.
        IPasser LaneToClear(Section s)
        {
            var half=Routes.WreckSize(s);
            var inbound=s.Company.Inbound;
            if (inbound.Blocked && inbound.Reserved(s.Position,s.Leader.Facing,half)) return inbound;
            foreach (var order in s.Company.Queue)
                if (order.ExitPast(s.Position,s.Leader.Facing,half) is { } exit) return exit;
            return null;
        }

        // Reserve enough clear ground for the whole section before creating
        // anyone. A blocked gate can use another approach, never a distant spawn.
        // Out of a base in the field they take the open side that the fewest gun vehicles their headquarters has on report see.
        internal bool TryExit(Force f,Production item,out Vector2 leg) => WayOut(f,item,true,out leg,out _);

        // How many of those will see this unit come out of a base. If wrecks and walls leave it no way out, no base is worse.
        internal int GunsAtExit(Force f,Site source,Profile unit,System.Predicate<int> burnt=null) =>
            unit.Helicopter || !source.Plan.Base ? 0 :
            WayOut(f,new Production(f,source) { Stats=unit },false,out _,out int guns,burnt) ? guns : int.MaxValue;

        // The way out at this moment, or once everybody who stands or drives there has moved on.
        bool WayOut(Force f,Production item,bool now,out Vector2 leg,out int guns,System.Predicate<int> burnt=null)
        {
            guns=0;
            var stats=item.Stats;
            if (stats.Helicopter)
            {
                leg=default;
                return ServiceOpen(item.Source) && Helicopters.LandingError(f,item.Source.Position,stats.VehicleFor(f.Faction).Airframe.Length,pad:item.Source)==null;
            }
            System.Span<Vector2> starts=stackalloc Vector2[stats.Members];
            float radius=stats.Human ? .49f : Production.VehicleRadius;
            // A road arrival can face any direction at the yard. Gates and short exits have a known heading.
            var hull=stats.Human ? default : Routes.WreckSize(stats,stats.VehicleFor(f.Faction));
            float parkingRadius=item.Main && !stats.Human ? hull.magnitude : 0;
            bool Clear(Vector2 a,Vector2 b,Vector2 front,bool gate=false)
            {
                if (f.Inbound.Reserved(b,radius) || Underfoot(f,b,radius)) return false;
                var end=gate ? a+front*3 : b;
                if (stats.Human ? WreckInWay(item.Role,a,end,front,radius) :
                    HullBlocked(hull,a,end,front,wrecksOnly:!now,radius:gate ? 0 : parkingRadius) ||
                    gate && Map.Routes.Hits((a+end)*.5f,front,Routes.Sweep(hull,front,end-a))) return false;
                if (!now) return true;
                if (f.Inbound.Visible && Battlefield.DistanceToLine(f.Inbound.Position,a,b)<radius+3) return false;
                bool point=a.Equals(b);
                foreach (var p in people)
                {
                    if (!p.Mobile || p.Airborne || p.Inside) continue;
                    float gap=radius+(p.Team.Stats.Human ? .46f : Production.VehicleRadius);
                    if ((point ? Vector2.Distance(p.Position,a) : Battlefield.DistanceToLine(p.Position,a,b))<gap) return false;
                    // Whoever means to stay there has the place. A truck on its rounds only stops by.
                    if (p.Team.Side==f.Side && p.TravelPending && p.Team.Supply==null && DistanceSquared(p.Goal,b)<gap*gap) return false;
                }
                return true;
            }

            int chosen=-1;
            // If the whole apron is cut off, search along our rear border to the first connected gate.
            int edge=f.Inbound.Direction.y==0 ? Map.Height : Map.Width;
            int gates=item.Main ? 2*edge/Production.GateSpacing+1 : 4;
            bool connected=false;
            leg=default;
            guns=int.MaxValue;
            for (int gate=0;gate<gates && guns>0 && !(item.Main && chosen>=0);gate++)
            {
                item.Gate=gate;
                var front=item.Front;
                if (item.Main)
                {
                    var start=item.Start(0,front);
                    if (Map.Layout.NearestYard(start)!=MatchRules.IndexOf(f.Side) ||
                        !Map.Routes.Reachable(start,Map.Apron(f.Side),stats.Travel)) continue;
                    if (!connected)
                    {
                        connected=true;
                        gates=gate+Production.MainGates;
                    }
                }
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
                    Vector2 way;
                    if (item.Main)
                    {
                        float angle=i*2.39996f;
                        var offset=(front*BattleMath.Cos(angle)-Vector2.Perpendicular(front)*BattleMath.Sin(angle))*(12+i*.35f);
                        way=f.Yard+offset-starts[0];
                        if (Vector2.Dot(front,way)<6) continue;
                    }
                    else way=front*(stats.Human ? 6 : 10)+Vector2.Perpendicular(front)*Production.Spread(i)*(stats.Human ? 2 : 3.5f);
                    open=true;
                    for (int j=0;j<stats.Members && open;j++)
                    {
                        var a=starts[j];
                        var b=a+way;
                        open=item.Main ? Map.Routes.Reachable(a,b,stats.Travel) && Clear(b,b,front) :
                            Map.Routes.OpenSegment(a,b,stats.Travel) && Clear(a,b,front);
                    }
                    if (!open) continue;
                    int watching=f.Heavy.ArmourOn(starts[0],starts[0]+way,burnt);
                    if (watching<guns) { chosen=gate; guns=watching; leg=way; }
                    break;
                }
            }
            item.Gate=Mathf.Max(0,chosen);
            return chosen>=0;
        }

        internal Section Muster(Force f,Role role,Vector2 entry,string source,Production order=null,Vector2 leg=default,Section carrier=null)
        {
            var s=Add(f.Side,order?.Stats ?? Profile.Roster[(int)role],NextCall(f,role,order?.Stats),entry,order:order,leg:leg,carrier:carrier);
            Desk(f.Side).Units[s.Id].Place=s.Accepted.Place=source;
            Desk(f.Side).LogAt(Ticks,DeskUpdate.Info,order?.Main==true ? $"{s.Call} inbound to {source}" : $"{s.Call} ready at {source}",
                position:order?.Source.Position ?? entry,unit:s.Id);
            return s;
        }

        internal const int AmbulanceReach=12;
        Person ParkedAmbulance(int side,Vector2 at)
        {
            foreach (var truck in vehicles)
                if (truck.Team.Side==side && truck.Team.Role==Role.Ambulance && truck.Mobile && !truck.Crew.Disabled && !truck.TravelPending &&
                    (truck.Position-at).sqrMagnitude<=AmbulanceReach*AmbulanceReach) return truck;
            return null;
        }

        // A site of another army's is only asked about where Stores lists it.
        static bool LocalStock(Force f,Site site,Vector2 at,int reach) =>
            site.Ammo>0 && site.Node && DistanceSquared(site.Position,at)<=reach*reach && (site.Side!=f.Side || ServiceOpen(site));

        // Whose shelves an army's men and parked trucks can help themselves to: its own, and those of the enemy's sites
        // that it has overrun and nobody is taking back.
        [LanLocal("Listed anew at every use")] readonly List<Site> stores=new();
        List<Site> Stores(Force f)
        {
            stores.Clear();
            stores.AddRange(f.Sites);
            foreach (var other in sides)
                if (other.Alliance!=f.Alliance)
                    foreach (var site in other.Sites)
                        if (site.Lost && site.Capture>=1 && (site.Claimant==0 || site.Claimant==f.Alliance) && site.Host?.Collapsed!=true)
                            stores.Add(site);
            return stores;
        }

        internal static bool ServiceOpen(Site site) => !site.Lost && site.Capture<=0 && site.Host?.Collapsed!=true;

        // American tools and spare parts at a stocked site: so much more done by the same hands. Digging stays as it is.
        static float Workshop(Force f,Vector2 at)
        {
            if (f.Faction==Faction.Union)
                foreach (var site in f.Sites)
                    if (LocalStock(f,site,at,f.ResupplyReach)) return 1+f.WorkshopPercent/100f;
            return 1;
        }

        internal bool FieldStation(Section truck)
        {
            if (truck.Role!=Role.Hauler || !truck.Vehicle.FieldStation || !truck.SuppliesNearby ||
                truck.Safe || truck.Wiped || truck.Isolated || truck.InboundOrder || truck.Work!=null ||
                Ticks<truck.TransferUntil) return false;
            var driver=truck.Leader;
            return driver.HasTeamOrder && driver.Duty is Duty.Waiting or Duty.Holding &&
                driver.Velocity.sqrMagnitude<.01f && !Map.OnRoad(driver.Position);
        }

        bool FieldStationAt(Force f,Vector2 at,bool listening=false)
        {
            int reach=f.TruckReach;
            foreach (var driver in vehicles)
                if (driver.Team.Side==f.Side && driver.Team.Role==Role.Hauler &&
                    DistanceSquared(driver.Position,at)<=reach*reach && FieldStation(driver.Team) &&
                    (!listening || !Interference.Jammed(f.Side,driver.Position))) return true;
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
            int cost=s.Stats.Human ? 0 : s.Leader.VehicleRefillCost;
            if (cost>0)
            {
                budget=Mathf.Max(budget,cost);
                budget-=s.Leader.ReloadVehicle(ref stores,budget);
            }
            // A vehicle's own weapon may draw the last round, its cargo may not.
            if (s.Stats.Cargo>0) budget=Mathf.Min(budget,Mathf.Max(0,stores-keep));
            if ((s.Stats.Human || allowCargo) && s.Reserve<s.Capacity)
                Transfer(ref stores,ref s.Reserve,s.Capacity,budget);
            return before-stores;
        }

        public const int InfantryReach=35;

        // A truck hands over a complete missile, launcher or charge before topping up
        // the rifle reserve, even when that reserve is full.
        static int ReceiveTruckStores(Section s,ref int stores,int budget,bool allowCargo,ref int issued)
        {
            int before=stores;
            if (s.NextPiece(issued) is { } p && p.TakePiece(ref stores)) issued|=1<<p.Slot;
            ReceiveStores(s,ref stores,Mathf.Max(0,budget-(before-stores)),allowCargo);
            return before-stores;
        }

        static bool ReloadInfantry(Person p,ref int stores,int budget,bool grenades=true)
        {
            int cost=p.Member.Sidearm.RoundCost;
            int rounds=Mathf.Min(p.LoadLimit-p.Ammo,Mathf.Min(stores,budget)/cost);
            // Grenades come with a delivery, once the magazines are full. The squad's own load holds none.
            if (rounds<=0)
            {
                if (!grenades || p.Grenades>=p.GrenadeLoad || p.Ammo<p.LoadLimit || Mathf.Min(stores,budget)<Person.GrenadeCost) return false;
                stores-=Person.GrenadeCost;
                ++p.Grenades;
                return true;
            }
            stores-=rounds*cost;
            p.Ammo+=rounds;
            return true;
        }

        static bool IssueLocalAmmo(Section s,List<Site> sites,int turn,ref (int issued,int nextDry) draw,bool dry)
        {
            if (!s.Stats.Human || s.Wiped || s.Safe || s.Isolated) return false;
            // Stocks only decrease during the dry rounds. A skipped weapon cannot qualify later.
            for (int i=dry ? draw.nextDry : 0;i<s.People.Length;i++)
            {
                var p=s.People[(i+turn)%s.People.Length];
                if (!p.Mobile || dry && p.Ammo!=0) continue;
                var member=p.Member.Sidearm;
                if (p.FullLoad) continue;
                int slot=1<<p.Slot;
                int paid=(draw.issued & slot)!=0 ? member.RoundCost : 0;
                int budget=dry ? member.RoundCost : Person.Refill-paid;
                if (budget<member.RoundCost) continue;
                foreach (var site in sites)
                {
                    if (!LocalStock(s.Company,site,p.Position,InfantryReach) ||
                        !ReloadInfantry(p,ref site.Ammo,budget) && (dry || !p.TakePiece(ref site.Ammo))) continue;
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

        // Brake on the current road. The original order keeps its destination, including through the stop.
        void HelpOnWay(Section truck,List<Section> teams)
        {
            var driver=truck.Leader;
            var desk=Desk(truck.Side);
            var unit=desk.Units[truck.Id];
            if (!driver.HasTeamOrder || truck.AwaitingOrder(unit)) return;
            bool helping=truck.PausedFor==OrderPause.Helping;
            if (!helping && (!driver.Walking || driver.OnLocalStep || truck.PausedFor!=OrderPause.None || truck.InboundOrder ||
                truck.Accepted.Kind!=Intent.Move || truck.Accepted.Purpose is not (MovePurpose.Direct or MovePurpose.Other or MovePurpose.Service) ||
                truck.RunOrder==truck.LastOrder || truck.ArrivalOrder==truck.LastOrder || truck.Accepted.Escort!=0)) return;
            var planner=Planner(truck.Company) ?? truck.Company.Support;
            var stop=helping && driver.TravelPending ? driver.Asked : driver.BrakePoint(Map.Routes);
            bool help=planner!=null && !unit.HasPassengers && !truck.Evacuating && planner.FreeToHelp(unit) &&
                !driver.UnderFire(Ticks) && HelpInReach(truck,teams,desk,stop) &&
                !Contested(desk,stop,Ticks) && !Watched(truck,stop) && planner.picture.OutOfSight(stop);
            if (help==helping) return;
            if (help && truck.PauseOrder(OrderPause.Helping,Ticks) && driver.Accept(Map,stop,truck.LastOrder)) return;
            if (truck.ResumeOrder(OrderPause.Helping,Ticks) && !driver.Accept(Map,truck.Destination,truck.LastOrder))
                truck.Respond("There is no way to get there",OrderReply.Unreachable);
        }

        bool HelpInReach(Section truck,List<Section> teams,CommandPost desk,Vector2 stop)
        {
            bool aid=truck.Role==Role.Ambulance;
            if (!aid && truck.Reserve==0) return false;
            int reach=aid ? AmbulanceReach : truck.Company.HandoverReach(truck.Stats);
            foreach (var team in teams)
            {
                if (!team.Stats.Human || team.Safe || team.Isolated || team.Wiped || team.Carrier!=null) continue;
                if (aid)
                {
                    foreach (var p in team.People)
                        if (p.Health is Condition.Injured or Condition.Unable && p.Grounded && !p.Recovered &&
                            !p.UnderFire(Ticks) && DistanceSquared(p.Position,stop)<=reach*reach) return true;
                }
                else if (team.Leader.Mobile && DistanceSquared(team.Leader.Position,stop)<=reach*reach)
                {
                    var group=desk.Units[team.Id];
                    if (team.Reserve<team.Capacity && (group.LowAmmo || group.ShortReserve || truck.PausedFor==OrderPause.Helping && Ticks<truck.TransferUntil)) return true;
                }
            }
            return false;
        }

        // Half-second stock transfers. A truck on a line reserves its load
        // for the chosen recipient. Unassigned trucks still serve nearby units.
        internal void Distribute(Force f)
        {
            var teams=Teams(f.Side);
            // Human armies have the same service desk, without an army or economy planner.
            if (!f.Beaten && Planner(f)==null && Ticks%Commander.ServiceReview==0)
            {
                var desk=Desk(f.Side);
                var support=f.Support??=resident.Opponent(f,desk);
                support.Think(desk,Ticks,planEconomy:false);
                Dispatch(support,f,desk,teams);
            }
            System.Span<(int issued,int nextDry)> draws=stackalloc (int,int)[teams.Count];
            draws.Clear();
            foreach (var s in teams)
            {
                if (s.Supply!=null) AdvanceSupply(s,s.Supply,draws);
                BringLoot(f,s);
            }

            // Report a depleted shelf once after all nearby squads have drawn from it.
            System.Span<int> stock=stackalloc int[f.Sites.Count];
            for (int i=1;i<f.Sites.Count;i++) stock[i]=f.Sites[i].Ammo;

            // Share even the last delivery one dry weapon per squad at a time.
            // Track paid slots through top-ups and reserve draws this tick only.
            int turn=Ticks/10;
            var shelves=Stores(f);
            bool again;
            do
            {
                again=false;
                for (int i=0;i<teams.Count;i++)
                {
                    var s=teams[(i+turn)%teams.Count];
                    again|=IssueLocalAmmo(s,shelves,turn,ref draws[s.Id],dry:true);
                }
            } while (again);
            for (int i=0;i<teams.Count;i++)
            {
                var s=teams[(i+turn)%teams.Count];
                IssueLocalAmmo(s,shelves,turn,ref draws[s.Id],dry:false);
            }

            foreach (var s in teams)
            {
                if (s.Supply!=null || s.Wiped || s.Safe || s.Isolated) continue;
                var leader=s.Leader;
                if (!leader.Mobile || leader.Crew.Disabled) continue;
                if (leader.Flight!=null)
                {
                    Helicopters.ServiceFlight(leader);
                    continue;
                }
                if (s.Role==Role.Ambulance || s.Stats==Profile.Roster[(int)Role.Hauler]) HelpOnWay(s,teams);
                bool freight=s.Stats.Cargo>0;
                bool vehicle=!s.Stats.Human, served=false;
                if (vehicle && leader.TravelPending) continue;
                var at=leader.Position;
                bool piece=s.Stats.Human && s.NextPiece(draws[s.Id].issued)!=null;
                if (s.Reserve<s.Capacity || vehicle && leader.NeedsVehicleAmmo || piece)
                {
                    foreach (var depot in shelves)
                    {
                        if (!LocalStock(f,depot,at,f.ResupplyReach)) continue;
                        // Nothing of theirs is left behind for their troops. What a truck lifts there it brings home as loot.
                        bool theirs=depot.Side!=f.Side;
                        int held=s.Reserve;
                        if (ReceiveStores(s,ref depot.Ammo,freight?FreightRate:18,true,theirs ? 0 : Floor(f,depot))==0) continue;
                        if (theirs && freight) s.Loot+=Mathf.Max(0,s.Reserve-held);
                        served=true;
                        if (vehicle) s.BeginTransfer(Ticks);
                        break;
                    }
                    if (vehicle ? leader.NeedsVehicleAmmo : s.Reserve<s.Capacity || piece)
                        foreach (var truck in vehicles)
                        {
                            if (truck.Team==s || truck.Team.Side!=f.Side || !truck.Team.SuppliesNearby) continue;
                            int reach=f.HandoverReach(truck.Team.Stats);
                            if ((truck.Position-at).sqrMagnitude>reach*reach || vehicle && !leader.CanReceiveFrom(truck,Ticks)) continue;
                            if (ReceiveTruckStores(s,ref truck.Team.Reserve,truck.Team.Stats.ArmoredSupply?6:TruckRate,
                                false,ref draws[s.Id].issued)==0) continue;
                            served=true;
                            if (vehicle) s.BeginTransfer(Ticks);
                            truck.Team.BeginTransfer(Ticks);
                            break;
                        }
                }
                if (vehicle) continue;
                for (int i=0;i<s.People.Length && s.Reserve>0;i++)
                {
                    var p=s.People[(i+turn)%s.People.Length];
                    if (!p.Mobile || (draws[s.Id].issued & (1<<p.Slot))!=0 ||
                        DistanceSquared(p.Position,at)>=225) continue;
                    // Only an anti-tank crew carries spare rounds for its launcher among its stores.
                    if (!s.Stats.AntiTankLauncher || !p.TakePiece(ref s.Reserve)) ReloadInfantry(p,ref s.Reserve,Person.Refill,served);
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
                    ReportStock(f,site,site.Plan.Ring ? 4 : 2);
                    site.NextReport=Ticks+600;
                }
            }
        }
    }
}
