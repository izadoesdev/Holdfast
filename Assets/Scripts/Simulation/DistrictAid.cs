using System.Collections.Generic;
using System.Linq;

namespace Siltline
{
    internal enum AidRoute { Road, Air, River, Rail }

    internal sealed class AidLoad
    {
        internal readonly bool AddsPeople;
        internal readonly int Benefit, Cost;
        readonly Dictionary<AidRoute,DistrictAid[]> routes;

        internal AidLoad((int recruits,int stores) change,IEnumerable<DistrictAid> services)
        {
            AddsPeople=change.recruits>0;
            Benefit=AddsPeople ? change.recruits : change.stores;
            Cost=AddsPeople ? -change.stores : -change.recruits;
            routes=services.GroupBy(a=>a.Route).ToDictionary(r=>r.Key,r=>r.ToArray());
        }

        internal DistrictAid[] Vehicles(AidRoute route) => routes[route];

        internal DistrictAid Resolve(AidRoute route,Vale layout,DistrictAid remembered,DistrictAid booked)
        {
            if (!routes.TryGetValue(route,out var vehicles) || !DistrictAid.Available(route,layout)) return null;
            bool Matches(DistrictAid service) => service?.Load==this && service.Route==route;
            if (Matches(remembered)) return remembered;
            return Matches(booked) ? booked : vehicles[0];
        }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal sealed class DistrictAid
    {
        internal readonly string Model, Building, Crew, Kit;
        internal readonly string Name, BuildingName, CrewName, KitName;
        internal readonly AidRoute Route;
        internal readonly int Recruits, Stores;
        internal int Id { get; private set; }
        internal AidLoad Load { get; private set; }
        internal static readonly AidLoad[] MorePeople, MoreSupplies;
        DistrictAid[] Vehicles => Load.Vehicles(Route);
        internal int VehicleIndex => System.Array.IndexOf(Vehicles,this);
        internal int VehicleCount => Vehicles.Length;

        internal DistrictAid Step(int delta)
        {
            int index=(VehicleIndex+delta%VehicleCount)%VehicleCount;
            var next=Vehicles[index<0 ? index+VehicleCount : index];
            UnityEngine.Debug.Assert(next.Load==Load && next.Route==Route,"Changing vehicle changed the load or route");
            return next;
        }

        DistrictAid(AidRoute route,string model,string name,int seats,string building,string crew,string kit)
        {
            Route=route;
            Model=model;
            Name=name;
            Building=building;
            Crew=crew;
            Kit=kit;
            BuildingName=Label(building);
            CrewName=Label(crew);
            KitName=Label(kit);
            // One passenger takes the space of 20 supplies on the scheduled shipment.
            Recruits=seats;
            Stores=-20*seats;
        }

        static string Label(string key)
        {
            for (int i=key.Length-1;i>0;i--)
                if (char.IsLower(key[i-1]) && !char.IsLower(key[i])) key=key.Insert(i," ");
            return key;
        }

        internal bool Available(Vale layout) => Available(Route,layout);
        internal static bool Available(AidRoute route,Vale layout) => route switch
        {
            AidRoute.Rail=>layout.Id==District.Frostmill,
            AidRoute.River=>layout.HasRiver,
            _=>true
        };

        // The order is shared across clients, including routes absent on the local map.
        internal static readonly DistrictAid[] All =
        {
            new(AidRoute.Road,"DistrictBus","District bus",4,"VolunteerOffice","DistrictVolunteer","TaranBell"),
            new(AidRoute.Road,"Logger","Logging truck",-3,"Sawmill","MillHand","TaranOak"),
            new(AidRoute.Road,"FireEngine","Fire engine",3,"EmergencyHQ","VeteranFireCaptain","TaranThunder"),
            new(AidRoute.Road,"Kitchen","Field kitchen",-2,"PublicKitchen","DistrictVolunteer","TaranOak"),
            new(AidRoute.Road,"Shield","Shield van",2,"Watchtower","TownWatch","OrskaSentinel"),
            new(AidRoute.Road,"UtilityTruck","Utility truck",-1,"Substation","CableSplicer","Vardan04"),
            new(AidRoute.Road,"Motorcycle","Motorcycle",1,"Newspaper","PostRunner","OrskaCompact"),
            new(AidRoute.Road,"SchoolBus","School bus",4,"School","TownWatch","MeretCountry"),
            new(AidRoute.Road,"WaterTender","Water tender",-3,"PumpingStation","HoseTender","TaranThunder"),
            new(AidRoute.Road,"MobileHospital","Mobile hospital",3,"Hospital","WardNurse","OrskaService"),
            new(AidRoute.Road,"Milk","Milk tanker",-2,"Cooperative","DistrictVolunteer","MeretTwin"),
            new(AidRoute.Road,"Estate","Estate wagon",2,"Council","CouncilChair","OrskaChief"),
            new(AidRoute.Road,"Postal","Postal van",-1,"Shop","PostRunner","Meret12"),
            new(AidRoute.Road,"Sidecar","Sidecar",1,"TrainingGround","PartisanGuide","Vardan81S"),
            new(AidRoute.Road,"Bison","Bison coach",4,"Reception","CouncilChair","OrskaChief"),
            new(AidRoute.Road,"Mixer","Concrete mixer",-3,"ConstructionYard","WorksForeman","Vardan72"),
            new(AidRoute.Road,"RoadCrew","Road crew",3,"ConstructionYard","WorksForeman","Vardan72"),
            new(AidRoute.Road,"HeavyPickup","Heavy pickup",-2,"Factory","MillHand","Vardan58"),
            new(AidRoute.Road,"SurveyVan","Survey van",2,"WeatherStation","MountainWatch","MeretHighland"),
            new(AidRoute.Road,"Timber","Timber pickup",-1,"Sawmill","ForestWarden","MeretWoodsman"),
            new(AidRoute.Road,"ScoutCar","Scout car",1,"Watchtower","RidgePathfinder","VardanRidge"),
            new(AidRoute.Road,"CraneTruck","Crane truck",-3,"Factory","WorksForeman","KorvenK12"),
            new(AidRoute.Road,"Bastion","Bastion carrier",3,"Barracks","FormerRegular","Vardan47"),
            new(AidRoute.Road,"Boar","Boar flatbed",-2,"Warehouse","FormerRegular","Vardan81"),
            new(AidRoute.Road,"Crown","Crown radio van",2,"Radio","RadioOperator","VardanLark"),
            new(AidRoute.Road,"Jackal","Jackal service van",-1,"FuelStation","GarageHand","KorvenK7"),
            new(AidRoute.Road,"Lynx","Lynx runabout",1,"Parliament","TownWatch","OrskaPatrol"),
            new(AidRoute.Road,"Hammer","Hammer freighter",-3,"Warehouse","DieselFitter","Vardan63"),
            new(AidRoute.Road,"Transit","Transit van",3,"Shelter","DistrictVolunteer","OrskaMetro"),
            new(AidRoute.Road,"Tractor","Farm tractor",-2,"Farmhouse","MillHand","MeretCountry"),
            new(AidRoute.Road,"Snowcat","Snowcat",2,"MountainRescue","RescueClimber","MeretAlpine"),
            new(AidRoute.Road,"Plow","Snow plow",-1,"MountainRescue","RidgePathfinder","MeretHighland"),
            new(AidRoute.Road,"Snowmobile","Snowmobile",1,"MountainRescue","MountainWatch","MeretAlpine"),
            new(AidRoute.Road,"Meteor","Meteor hauler",-3,"Warehouse","GarageHand","Vardan96"),
            new(AidRoute.Road,"Generator","Generator truck",-2,"GeneratorShed","CableSplicer","Vardan89"),
            new(AidRoute.Road,"Dorna","Dorna pickup",-1,"Cooperative","GarageHand","Vardan44"),
            new(AidRoute.Road,"Rally","Rally car",1,"MotorPool","GarageHand","KorvenFalcon"),
            new(AidRoute.Road,"Harvester","Harvester",-3,"Cooperative","MillHand","MeretTwin"),
            new(AidRoute.Road,"Loader","Yard loader",-2,"Sawmill","MillHand","TaranAsh"),
            new(AidRoute.Road,"Mule","Mule cart",-1,"Farmhouse","SaplingPlanter","MeretCountry"),
            new(AidRoute.Road,"Quad","Forest quad",1,"Farmhouse","SaplingPlanter","MeretRanger"),
            new(AidRoute.Road,"Dozer","Dozer",-3,"Scrapyard","WorksForeman","KorvenMammoth"),
            new(AidRoute.Road,"Forester","Forestry tractor",-2,"Sawmill","ForestWarden","MeretWoodsman"),
            new(AidRoute.Road,"Recovery","Recovery truck",-1,"MotorPool","DieselFitter","Vardan63"),
            new(AidRoute.Road,"Refuse","Refuse truck",-2,"Scrapyard","GarageHand","Vardan96"),
            new(AidRoute.Road,"TowTruck","Tow truck",-1,"Scrapyard","DieselFitter","KorvenK12"),
            new(AidRoute.Road,"Ox","Ox pump carrier",-2,"PumpingStation","HoseTender","VardanPike"),
            new(AidRoute.Road,"Funeral","Parish hearse",-1,"ChurchHall","DistrictVolunteer","TaranAsh"),
            new(AidRoute.Road,"Grader","Road grader",-2,"ConstructionYard","WorksForeman","Vardan12"),
            new(AidRoute.Road,"Atlas","Atlas bulldozer",-2,"ConstructionYard","DieselFitter","KorvenMammoth"),

            new(AidRoute.Air,"Crane","Crane airlift",4,"Airstrip","FormerRegular","Vardan81"),
            new(AidRoute.Air,"Lifeline","Lifeline rescue",3,"Hospital","AmbulanceDriver","TaranBell"),
            new(AidRoute.Air,"Heron","Heron shuttle",2,"MountainRescue","RescueClimber","MeretRanger"),
            new(AidRoute.Air,"Sparrow","Sparrow liaison",1,"Airstrip","RidgePathfinder","VardanLark"),
            new(AidRoute.Air,"Surveyor","Surveyor drone",-1,"WeatherStation","RadioOperator","KorvenFalcon"),
            new(AidRoute.Air,"Parcel","Parcel drone",-1,"Shop","PostRunner","OrskaCompact"),
            new(AidRoute.Air,"Gull","Gull survey plane",-2,"Airstrip","MountainWatch","VardanPike"),
            new(AidRoute.Air,"Courier","Courier freight",-3,"Airstrip","StationPorter","Vardan44"),

            new(AidRoute.River,"Ferry","District ferry",4,"Dock","FerryDeckhand","TaranBell"),
            new(AidRoute.River,"FloatingClinic","Floating clinic",3,"Hospital","WardNurse","OrskaService"),
            new(AidRoute.River,"RescueBoat","Rescue boat",2,"EmergencyHQ","RescueClimber","TaranThunder"),
            new(AidRoute.River,"Motorboat","Motorboat",1,"Dock","RiverPilot","OrskaPatrol"),
            new(AidRoute.River,"Rowboat","Rowboat",1,"Farmhouse","PartisanGuide","MeretCountry"),
            new(AidRoute.River,"Skiff","Market skiff",-1,"Shop","FerryDeckhand","Meret12"),
            new(AidRoute.River,"Trawler","Trawler",-2,"PublicKitchen","RiverPilot","Vardan58"),
            new(AidRoute.River,"Tug","Harbor tug",-2,"Dock","DieselFitter","Vardan04"),
            new(AidRoute.River,"Barge","Supply barge",-3,"Warehouse","FerryDeckhand","KorvenMammoth"),

            new(AidRoute.Rail,"Passenger","Passenger coach",4,"RailDepot","RailConductor","OrskaMetro"),
            new(AidRoute.Rail,"Sleeper","Sleeper car",3,"Shelter","StationPorter","TaranAsh"),
            new(AidRoute.Rail,"HospitalCar","Hospital car",3,"Hospital","WardNurse","OrskaService"),
            new(AidRoute.Rail,"CommandCar","Command car",2,"Council","RadioOperator","VardanLark"),
            new(AidRoute.Rail,"Trolley","Rail trolley",2,"RailDepot","CableSplicer","Vardan12"),
            new(AidRoute.Rail,"RailBike","Rail bike",1,"RailDepot","PostRunner","KorvenK7"),
            new(AidRoute.Rail,"WorkshopCar","Workshop car",-1,"Factory","WorksForeman","Vardan72"),
            new(AidRoute.Rail,"Shunter","Shunter",-2,"RailDepot","RailConductor","Vardan89"),
            new(AidRoute.Rail,"Freight","Freight wagon",-3,"Warehouse","StationPorter","KorvenMammoth")
        };

        static DistrictAid()
        {
            for (int i=0;i<All.Length;i++) All[i].Id=i;

            // Only the load rows are sorted. Vehicles keep their shared catalog order.
            var loads=new List<AidLoad>();
            foreach (var group in All.GroupBy(a=>(a.Recruits,a.Stores)))
            {
                var load=new AidLoad(group.Key,group);
                foreach (var service in group) service.Load=load;
                loads.Add(load);
            }
            loads.Sort((a,b)=>a.Benefit.CompareTo(b.Benefit));
            MorePeople=loads.Where(load=>load.AddsPeople).ToArray();
            MoreSupplies=loads.Where(load=>!load.AddsPeople).ToArray();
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
