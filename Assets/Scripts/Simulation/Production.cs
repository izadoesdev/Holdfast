using UnityEngine;

namespace Siltline
{
    public sealed class Production
    {
        public Role Role;
        public Site Source;
        public int Left, Cost, Staff;
        internal int BlockedSince=-1;
        public bool Fleet, Waiting;
        public int Seconds => (Left+19)/20;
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
        public int Capacity => Stats.StockLimit(People.Length);
    }

    public sealed partial class Skirmish
    {
        public static int Duration(Role role) => role switch
        {
            Role.Scout or Role.Medic => 9, Role.Engineer or Role.Kite => 12,
            Role.Line => 12, Role.Guard or Role.Ambulance => 16, Role.Workshop => 20,
            Role.Sniper => 19, Role.Specialist => 22,
            Role.Warden => 32, Role.Kestrel => 38,
            Role.Tank => 48, Role.IFV => 36, Role.AFV => 28, _ => 18
        };

        internal static int TruckPrice(Force f) => 150+(f.Inbound.Fleet-1)*75;
        public int FleetPrice => TruckPrice(Company);
        public string FleetError() => FleetError(Company);
        string FleetError(Force f)
        {
            if (Winner!=0 || f.Sites[0].Lost) return "Main FOB unavailable";
            if (f.Inbound.Fleet>=4) return "Fleet complete";
            foreach (var item in f.Queue) if (item.Fleet) return "Truck on order";
            if (f.ProductionSite(Works.MotorPool,out var depth)==null) return "Build a motor pool first";
            if (depth>=4) return "Motor pool queue full";
            if (f.Supplies<TruckPrice(f)) return "Insufficient supplies";
            return f.Personnel<3 ? "Need 3 personnel" : null;
        }

        public string Enqueue(Role role,bool fleet=false) => OrderUnit(Company,role,fleet);

        internal string OrderUnit(Force f,Role role,bool fleet=false)
        {
            if (fleet && role!=Role.Hauler) return "Invalid convoy order";
            string error=fleet ? FleetError(f) : RecruitError(f,role);
            if (error!=null) return error;
            var type=Blueprint.Trains(role);
            var source=f.ProductionSite(type,out int depth);
            var profile=Profile.Roster[(int)role];
            var item=new Production { Role=role, Source=source, Fleet=fleet, Waiting=depth>0,
                Left=20*(fleet?30:Duration(role)), Cost=fleet?TruckPrice(f):profile.Cost, Staff=fleet?3:profile.Personnel };
            f.Supplies-=item.Cost;
            f.Personnel-=item.Staff;
            if (!fleet) f.Reserved++;
            f.Queue.Add(item);
            Desk(f.Side).LogAt(Ticks,$"{item.Name} queued at {source.Name}");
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
            if (!item.Fleet) f.Reserved--;
            f.Queue.RemoveAt(index);
            Desk(f.Side).LogAt(Ticks,item.Name+" cancelled / refunded");
        }

        // Backwards iteration keeps the head of each building's queue in place
        // until all its followers have been skipped for this tick.
        void Produce(Force f)
        {
            for (int i=f.Queue.Count-1;i>=0;i--)
            {
                var item=f.Queue[i];
                if (item.Source.Lost || item.Fleet && f.Sites[0].Lost) { Refund(f,i); continue; }
                int j=0;
                while (j<i && f.Queue[j].Source!=item.Source) ++j;
                item.Waiting=j<i;
                if (item.Waiting || (item.Left>0 ? --item.Left>0 : Ticks%20!=0)) continue;
                if (item.Fleet)
                {
                    ++f.Inbound.Fleet;
                    Desk(f.Side).LogAt(Ticks,$"Fleet ready / next cycle {f.Inbound.Interval}s");
                }
                else
                {
                    if (f.Count>=f.Slots || !FindBay(f,item.Role,out var at,item.Source))
                    {
                        if (item.BlockedSince<0)
                        {
                            item.BlockedSince=Ticks;
                            Desk(f.Side).LogAt(Ticks,item.Source.Name+" blocked / refund in 30s",true);
                        }
                        else if (Ticks-item.BlockedSince>=600)
                        {
                            Refund(f,i);
                            if (f==Rival) resident.PurchaseResult(item.Role,"Blocked",Ticks);
                        }
                        continue;
                    }
                    --f.Reserved;
                    var unit=Muster(f,item.Role,at,item.Source.Name);
                    if (f==Company && HasRally) Move(Groups[unit.Id],Rally);
                }
                f.Queue.RemoveAt(i);
            }
        }

        Section Muster(Force f,Role role,Vector2 entry,string source)
        {
            var s=Add(f.Side,role,NextCall(f,role),entry);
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
                        if (depot.Lost || depot.Type is not (Works.ForwardBase or Works.Depot) || depot.Ammo<=0 ||
                            (depot.Position-s.Position).sqrMagnitude>400) continue;
                        Transfer(ref depot.Ammo,ref s.Reserve,s.Capacity,freight?36:18);
                        break;
                    }
                    if (!freight)
                        foreach (var truck in vehicles)
                        {
                            if (truck.Team.Side!=f.Side || truck.Team.Stats.Cargo==0 || truck.Walking ||
                                !truck.Mobile || truck.Team.Reserve==0 || (truck.Position-s.Position).sqrMagnitude>225) continue;
                            Transfer(ref truck.Team.Reserve,ref s.Reserve,s.Capacity,truck.Team.Role==Role.IFV?6:15);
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
