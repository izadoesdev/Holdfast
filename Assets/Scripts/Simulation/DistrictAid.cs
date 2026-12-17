namespace Siltline
{
    internal enum AidRoute { Road, Rail }
    internal enum AidLoad { People, Supplies }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class DistrictAid
    {
        internal readonly string Model, Building, Crew, Kit;
        internal readonly string Name, BuildingName, CrewName, KitName;
        internal readonly AidRoute Route;
        internal readonly AidLoad Load;
        internal int Id { get; private set; }
        internal int Recruits => Load==AidLoad.People ? 4 : -3;
        // One passenger takes the space of 20 supplies on the scheduled shipment.
        internal int Stores => -20*Recruits;

        DistrictAid(AidRoute route,AidLoad load,string model,string name,string building,string crew,string kit)
        {
            Route=route;
            Load=load;
            Model=model;
            Name=name;
            Building=building;
            Crew=crew;
            Kit=kit;
            BuildingName=Label(building);
            CrewName=Label(crew);
            KitName=Label(kit);
        }

        static string Label(string key)
        {
            for (int i=key.Length-1;i>0;i--)
                if (char.IsLower(key[i-1]) && !char.IsLower(key[i])) key=key.Insert(i," ");
            return key;
        }

        internal bool Available(Vale layout) => Route==AidRoute.Road || layout.Id==District.Frostmill;

        internal static readonly DistrictAid Bus=new(AidRoute.Road,AidLoad.People,
            "DistrictBus","District bus","VolunteerOffice","DistrictVolunteer","TaranBell");
        internal static readonly DistrictAid Logger=new(AidRoute.Road,AidLoad.Supplies,
            "Logger","Logging truck","Sawmill","MillHand","TaranOak");
        internal static readonly DistrictAid Passenger=new(AidRoute.Rail,AidLoad.People,
            "Passenger","Passenger coach","RailDepot","RailConductor","OrskaMetro");
        internal static readonly DistrictAid Freight=new(AidRoute.Rail,AidLoad.Supplies,
            "Freight","Freight wagon","Warehouse","StationPorter","KorvenMammoth");

        // Clients share these IDs even in districts without rail.
        internal static readonly DistrictAid[] All={Bus,Logger,Passenger,Freight};

        static DistrictAid()
        {
            for (int i=0;i<All.Length;i++) All[i].Id=i;
        }
    }

    public sealed partial class Force
    {
        internal DistrictAid BookedAid, AidInTransit;
        internal DistrictAid RoadCarrier => AidInTransit is { Route:AidRoute.Road } ? AidInTransit : null;
        internal DistrictAid NextAid => Inbound.BookingDelivery==Inbound.Deliveries+1 ? BookedAid : AidInTransit;
        internal int NextStores => DeliveryStores+(NextAid?.Stores ?? 0);

        // Only the two visibility transitions matter. Booking another load during
        // the return leg must neither replace this vehicle nor vanish with it.
        internal void AdvanceAid()
        {
            AidInTransit=Inbound.Visible ? BookedAid : null;
            if (Inbound.Visible) BookedAid=null;
        }
    }

    public sealed partial class Skirmish
    {
        internal string BookAid(int id,int delivery,DistrictAid expected,int side=1)
        {
            var force=Of(side);
            if (!force.FreeTowns || Winner!=0 || force.Sites[0].Lost) return "District aid unavailable";
            if (delivery!=force.Inbound.BookingDelivery) return "Delivery already dispatched";
            if (force.BookedAid!=expected) return "Booking changed / check the current load";
            if (id < -1 || id>=DistrictAid.All.Length) return "Unknown district service";
            var aid=id<0 ? null : DistrictAid.All[id];
            if (aid!=null && !aid.Available(Map.Layout)) return "No route in this district";
            if (aid==force.BookedAid) return aid==null ? "No booking to cancel" : "Already booked";
            force.BookedAid=aid;
            Desk(side).LogAt(Ticks,$"Delivery {delivery} / {aid?.Name ?? "Standard load"}",position:force.Yard);
            return null;
        }
    }
}
