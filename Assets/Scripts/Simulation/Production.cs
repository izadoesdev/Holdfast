using UnityEngine;

namespace Siltline
{
    public sealed class Production
    {
        internal const int QueueLimit=4, TicksPerSecond=(int)(1f/Skirmish.Step), RefundSeconds=30, ConvoySeconds=30;
        public Role Role;
        public Site Source;
        public int Left, Cost, Staff;
        internal int BlockedSince=-1;
        public bool Fleet, Waiting;
        public int Seconds => (Left+TicksPerSecond-1)/TicksPerSecond;
        internal int DurationTicks => TicksPerSecond*(Fleet ? ConvoySeconds : Skirmish.Duration(Role));
        internal float Progress => Mathf.Clamp01(1f-(float)Left/DurationTicks);
        internal bool Main;
        internal Vector2 Front => Footprint.ToWorld(Vector2.down,Vector2.zero,Source.Yaw);

        // Local -Z is the open face. Match the authored tent gaps, ladder and
        // school steps (including the compound's offset hall) in Art/works.py.
        internal Vector2 Door(int member)
        {
            float x=Source.Type switch
            {
                Works.Barracks => member%2==0 ? -2.942f : 2.942f,
                Works.Lookout => -3.25f,
                Works.FieldSchool => -3.5f+(member%2==0 ? -.66f : .66f),
                Works.ForwardBase => -.603f,
                _ => 0
            };
            return Footprint.ToWorld(new Vector2(x*Source.Plan.Scale,-Source.Plan.Depth*.5f),Source.Position,Source.Yaw);
        }

        internal Vector2 Start(int member)
        {
            var front=Front;
            var right=Vector2.Perpendicular(front);
            // The original yards have a circular nav mask and stores just
            // right of the steps. Form one rank on the clear side of the path.
            if (Main) return Door(member)+front*3.3f-right*(1.35f+member*1.04f);
            if (Source.Type==Works.MotorPool) return Door(member)+front*3.45f;
            int file=Source.Type==Works.Barracks || Source.Type==Works.FieldSchool ? 2 : 1;
            return Door(member)+front*(1.55f+member/file*1.1f);
        }
        internal int RefundIn(int tick) => BlockedSince<0 ? -1 :
            Mathf.Max(0,RefundSeconds-(tick-BlockedSince)/TicksPerSecond);
        internal int Slots => Fleet ? 0 : 1;
        public string Name => Fleet ? "Convoy truck" : Profile.Roster[(int)Role].Name;
    }

    internal sealed partial class Person
    {
        public const int Pouch=48;
        public int Ammo=Pouch;
    }

    internal sealed partial class Section
    {
        public int Reserve;
        internal Vector2? ExitRally;
        internal int TransferUntil { get; private set; }
        internal void BeginTransfer(int tick) => TransferUntil=tick+Production.TicksPerSecond;
        public int Capacity => Stats.StockLimit(People.Length);
    }

    public sealed partial class Skirmish
    {
        public static int Duration(Role role) => role switch
        {
            Role.Medic => 9, Role.Engineer or Role.Scout => 12,
            Role.Line or Role.Ambulance => 16, Role.Workshop or Role.Mortar => 20,
            Role.Guard => 21, Role.Sniper => 34, Role.Specialist => 22,
            Role.Warden => 32,
            Role.Tank => 48, Role.IFV => 36, Role.AFV => 28, _ => 18
        };

        internal static int TruckPrice(Force f) => 150+(f.Inbound.Fleet-1)*75;
        public int FleetPrice => TruckPrice(Company);
        public string FleetError() => OrderError(Company,Role.Hauler,true,out _);
        public string RecruitError(Role role) => RecruitError(Company,role);
        internal string RecruitError(Force f,Role role) => OrderError(f,role,false,out _);

        string OrderError(Force f,Role role,bool fleet,out (Site source,bool waiting,int cost,int staff) order)
        {
            order=default;
            if (fleet)
            {
                if (role!=Role.Hauler) return "Invalid convoy order";
                if (Winner!=0 || f.Sites[0].Lost) return "Main FOB unavailable";
                if (f.Inbound.Fleet>=4) return "Fleet complete";
                foreach (var item in f.Queue) if (item.Fleet) return "Truck on order";
            }
            else if (Winner!=0) return "Battle over";

            var type=Blueprint.Trains(role);
            var source=f.ProductionSite(type,out int depth);
            if (source==null) return "Build a "+Blueprint.Of(type).Name.ToLowerInvariant()+" first";
            if (depth>=Production.QueueLimit) return source.Name+" queue full";
            if (!fleet && f.Count+f.Reserved>=f.Slots) return "Build a forward base or barracks to house more units";
            var profile=Profile.Roster[(int)role];
            order=(source,depth>0,fleet?TruckPrice(f):profile.Cost,fleet?3:profile.Personnel);
            if (fleet && f.Supplies<order.cost) return "Insufficient supplies";
            if (f.Personnel<order.staff) return fleet ? $"Need {order.staff} personnel" : $"Need {order.staff-f.Personnel} more personnel";
            if (f.Supplies<order.cost) return $"Need {order.cost-(int)f.Supplies} more supplies";
            return null;
        }

        public string Enqueue(Role role,bool fleet=false) => OrderUnit(Company,role,fleet);

        internal string OrderUnit(Force f,Role role,bool fleet=false)
        {
            string error=OrderError(f,role,fleet,out var order);
            if (error!=null) return error;
            var item=new Production { Role=role, Source=order.source, Fleet=fleet, Waiting=order.waiting,
                Cost=order.cost, Staff=order.staff, Main=order.source==f.Sites[0] };
            item.Left=item.DurationTicks;
            f.Supplies-=item.Cost;
            f.Personnel-=item.Staff;
            f.Reserved+=item.Slots;
            f.Queue.Add(item);
            Desk(f.Side).LogAt(Ticks,$"{item.Name} queued at {item.Source.Name}");
            return null;
        }

        public void CancelProduction(int index)
        {
            if (index<0 || index>=Company.Queue.Count || Winner!=0) return;
            Refund(Company,index);
        }

        void Refund(Force f,int index)
        {
            var item=f.Queue[index];
            f.Supplies+=item.Cost;
            f.Personnel+=item.Staff;
            RemoveOrder(f,index);
            Desk(f.Side).LogAt(Ticks,item.Name+" cancelled / refunded");
        }

        static void RemoveOrder(Force f,int index)
        {
            var item=f.Queue[index];
            f.Reserved-=item.Slots;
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
                if (item.Source.Lost || item.Fleet && f.Sites[0].Lost) { Refund(f,i); continue; }
                if (item.Waiting) continue;
                if (item.Left>0 && --item.Left>0) continue;
                if (item.BlockedSince>=0 && (Ticks-item.BlockedSince)%Production.TicksPerSecond!=0) continue;
                if (item.Fleet)
                {
                    ++f.Inbound.Fleet;
                    Desk(f.Side).LogAt(Ticks,$"Fleet ready / next cycle {f.Inbound.Interval}s");
                }
                else
                {
                    if (f.Count>=f.Slots || !TryExit(f,item,out var leg))
                    {
                        if (item.BlockedSince<0)
                        {
                            item.BlockedSince=Ticks;
                            Desk(f.Side).LogAt(Ticks,$"{item.Source.Name} blocked / refund in {Production.RefundSeconds}s",true);
                        }
                        else if (Ticks-item.BlockedSince>=Production.RefundSeconds*Production.TicksPerSecond)
                        {
                            Refund(f,i);
                            Planner(f)?.PurchaseResult(item.Role,"Blocked",Ticks);
                        }
                        continue;
                    }
                    var unit=Muster(f,item.Role,item.Start(0),item.Source.Name,item);
                    unit.Destination=unit.Position+leg;
                    foreach (var person in unit.People)
                        person.Accept(Map,person.Position+leg,person.LastOrder);
                    if (f==Company && HasRally) unit.ExitRally=Rally;
                }
                RemoveOrder(f,i);
            }
        }

        internal bool TryExit(Force f,Production item,out Vector2 leg,int laneIndex=-1)
        {
            var stats=Profile.Roster[(int)item.Role];
            var front=item.Front;
            var right=Vector2.Perpendicular(front);
            float radius=stats.Human ? .49f : 3.2f;
            // Only straight, swept paths out of the doorway. Fan to either
            // side when earlier arrivals are parked beyond the apron.
            int end=laneIndex<0 ? 9 : laneIndex+1;
            for (int i=laneIndex<0?0:laneIndex;i<end;i++)
            {
                float side=(i+1)/2*(i%2==0 ? -1 : 1);
                leg=front*(stats.Human ? 6 : 10)+right*side*(stats.Human ? 2 : 3.5f);
                bool open=true;
                for (int j=0;j<stats.Members && open;j++)
                {
                    var a=item.Start(j);
                    var b=a+leg;
                    if (!Map.Routes.OpenSegment(a,b,stats.Travel) || f.Inbound.Reserved(b,radius) ||
                        Underfoot(f,b,radius)) { open=false; break; }
                    if (f.Inbound.Visible && Battlefield.DistanceToLine(f.Inbound.Position,a,b)<radius+3)
                    { open=false; break; }
                    foreach (var p in people)
                    {
                        if (p.Team.Safe || p.Inside || !p.Mobile) continue;
                        float gap=radius+(p.Team.Stats.Human ? .46f : 3.2f);
                        if (Battlefield.DistanceToLine(p.Position,a,b)<gap)
                        { open=false; break; }
                    }
                }
                if (open) return true;
            }
            leg=default;
            return false;
        }

        Section Muster(Force f,Role role,Vector2 entry,string source,Production order=null)
        {
            var s=Add(f.Side,role,NextCall(f,role),entry,order:order);
            Desk(f.Side).Units[s.Id].Place=source;
            Desk(f.Side).LogAt(Ticks,$"{s.Call} ready at {source}");
            return s;
        }

        bool Parked(int side,Role role,Vector2 at)
        {
            foreach (var truck in vehicles)
                if (truck.Team.Side==side && truck.Team.Role==role && truck.Mobile && !truck.Walking &&
                    (truck.Position-at).sqrMagnitude<=144) return true;
            return false;
        }

        static void Transfer(ref int from,ref int to,int capacity,int rate)
        {
            int amount=Mathf.Min(from,Mathf.Min(rate,capacity-to));
            from-=amount;
            to+=amount;
        }

        // Half-second stock transfers. A detached member cannot draw on a
        // distant section reserve. No supply job changes a unit's move order.
        internal void Distribute(Force f)
        {
            foreach (var s in Teams(f.Side))
            {
                if (s.Wiped || s.Safe || s.Isolated || !s.Leader.Mobile) continue;
                bool freight=s.Stats.Cargo>0;
                if (freight ? s.Leader.Walking : !s.Stats.Human) continue;
                if (s.Reserve<s.Capacity)
                {
                    foreach (var depot in f.Sites)
                    {
                        if (depot.Lost || depot.Type is not (Works.ForwardBase or Works.Depot or Works.Outpost) || depot.Ammo<=0 ||
                            (depot.Position-s.Position).sqrMagnitude>400) continue;
                        Transfer(ref depot.Ammo,ref s.Reserve,s.Capacity,freight?36:18);
                        if (freight) s.BeginTransfer(Ticks);
                        break;
                    }
                    if (!freight && s.Reserve<s.Capacity)
                        foreach (var truck in vehicles)
                        {
                            if (truck.Team.Side!=f.Side || truck.Team.Stats.Cargo==0 || truck.Walking ||
                                !truck.Mobile || truck.Team.Reserve==0 || (truck.Position-s.Position).sqrMagnitude>225) continue;
                            Transfer(ref truck.Team.Reserve,ref s.Reserve,s.Capacity,truck.Team.Role==Role.IFV?6:15);
                            truck.Team.BeginTransfer(Ticks);
                            break;
                        }
                }
                if (freight) continue;
                for (int i=0;i<s.People.Length && s.Reserve>0;i++)
                {
                    var p=s.People[(i+Ticks/10)%s.People.Length];
                    if (p.Mobile && p.Ammo<=Person.Pouch-6 && (p.Position-s.Position).sqrMagnitude<225)
                        Transfer(ref s.Reserve,ref p.Ammo,Person.Pouch,6);
                }
            }
        }
    }
}
