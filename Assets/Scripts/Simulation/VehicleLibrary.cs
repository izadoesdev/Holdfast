using System;
using System.Collections.Generic;

namespace Siltline
{
    // Game units are metres, seconds and degrees. Real reference vehicles and
    // the reasons for scaling them are listed in the fleet notes in README.
    public sealed class VehicleSpec
    {
        public readonly string Model;
        public readonly AxleLayout Axles;
        public readonly float Speed, HalfTrack, PivotRate, MovingTurnRate;
        public readonly float IdlePitch, FullPitch, Volume, Slew;
        public readonly string Engine;
        public readonly (float Pitch,float Roll,float Spring,float Tread) Ride;
        public readonly VehicleGun Gun;
        public bool Tracked => PivotRate>0;
        public float TargetSize => Gun?.TargetSize ?? .9f;
        public float Sight => Gun==null ? Person.NormalSight : VehicleLibrary.Optics;
        public string RunningGear => Model==VehicleLibrary.Shunter ? "Rail" : Tracked ? "Tracks" : "Tyres";

        internal VehicleSpec(string model,float speed,AxleLayout axles,VehicleGun gun=null,
            float idle=.72f,float full=1.32f,float gauge=0,float pivot=0,float moving=0,
            float slew=0,string engine="EngineTruck")
        {
            Model=model;
            Speed=speed;
            Axles=axles;
            HalfTrack=gauge>0 ? gauge : axles.HalfTrack;
            PivotRate=pivot;
            MovingTurnRate=moving;
            Gun=gun;
            IdlePitch=idle;
            FullPitch=full;
            Slew=slew;
            Engine=engine;
            Volume=Tracked ? (model.EndsWith("Tank",StringComparison.Ordinal) ? .16f : .13f) : gun==null ? .08f : .1f;
            Ride=model switch
            {
                "Ambulance" or "RivalAmbulance"=>(1.04f,1.12f,.94f,.1715f),
                "Workshop" or "RivalWorkshop"=>(.92f,.97f,.88f,.1985f),
                "AFV" or "RivalAFV"=>(.77f,.72f,1.08f,.222f),
                "Warden" or "RivalWarden"=>(.86f,.78f,1.14f,.231f),
                "FreeWarden"=>(.86f,.78f,1.14f,.255f),
                "Tank" or "RivalTank"=>(.32f,.28f,.78f,.42f),
                "IFV"=>(.46f,.41f,.91f,.342f),
                "RivalIFV"=>(.46f,.41f,.91f,.277f),
                "Mole" or "RivalMole" or "FreeMole"=>(.26f,.23f,1.21f,.394f),
                _=>(1f,1f,1f,.2185f)
            };
        }
    }

    public sealed class VehicleGun
    {
        public readonly float Traverse, Elevation, Recoil, RecoverySeconds, Accuracy, MovementPenalty, TargetSize;
        public readonly int Capacity, SettleTicks, Burst, IntervalTicks, ReloadTicks, ReloadSpread;
        public float Range => VehicleLibrary.ArmorRange;

        internal VehicleGun(float traverse,int settle,float accuracy,float movementPenalty,
            float size=.9f,float elevation=26,float recoil=.145f,float recovery=.24f,int burst=3,int interval=5,
            int reload=0,int spread=0,int capacity=180)
        {
            Traverse=traverse;
            Elevation=elevation;
            Recoil=recoil;
            RecoverySeconds=recovery;
            Capacity=capacity;
            SettleTicks=settle;
            Accuracy=accuracy;
            MovementPenalty=movementPenalty;
            TargetSize=size;
            Burst=burst;
            IntervalTicks=interval;
            ReloadTicks=reload;
            ReloadSpread=spread;
        }
    }

    // The source table in README identifies the exact variant, test load and
    // measurement convention. Null means no defensible number for that fit.
    public readonly struct VehicleReference
    {
        public readonly string Analogue;
        public readonly float? SpeedKmh, SlewDegreesPerSecond, RatedRpm;
        internal VehicleReference(string analogue,float? speedKmh,float? rpm=null,float? slew=null)
        {
            Analogue=analogue;
            SpeedKmh=speedKmh;
            RatedRpm=rpm;
            SlewDegreesPerSecond=slew;
        }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class VehicleLibrary
    {
        // Reference speeds use the documented road, line or air setting.
        // Slew is upper-structure rotation on excavators, weapon yaw on armour.
        public static VehicleReference Reference(string model) => model switch
        {
            "Tank"=>new("M1A1 Abrams",41.5f*1.609344f,slew:40),
            "RivalTank"=>new("T-72M1 Jaguar",60,2000),
            "IFV"=>new("YPR-765 PRI",60,slew:60),
            "RivalIFV"=>new("BMP-2",65,2600,30),
            "Warden"=>new("M1151A1 B1 with optional ITDS",113,3400,8*6),
            "RivalWarden"=>new("Tigr-M ASN-233115 chassis",110,2600),
            "AFV"=>new("Type 82 CCV",100,2700),
            "RivalAFV"=>new("DURO IIIP shelter",100),
            "Hauler"=>new("M1085A1 Long Cargo",58*1.609344f,2400),
            "RivalHauler"=>new("URAL-4320-50911-40",85,2100),
            "Ambulance"=>new("U 1300 L KrKw",80,2800),
            "RivalAmbulance"=>new("AS-1 on GAZ-63AS",65,2800),
            "Workshop"=>new("GAZ-33081 Sadko",85,2400),
            "RivalWorkshop"=>new("GAZ-66 workshop, 66-11 chassis data",90,3200),
            "Mole"=>new("Cat 320 07H",5.7f,2200,11.25f*6),
            "RivalMole"=>new("Hitachi ZX210LC-7",5.5f,2000,11.4f*6),
            "FreeMole"=>new("JCB JS220 LC",5.6f,slew:12.9f*6),
            "FreeWarden"=>new("Tatra T 813 Kolos",80,2000),
            "FreeHauler"=>new("KAMAZ-43118 AMC",90,2300),
            "FreeFieldBus"=>new("Vicinity 30 ft B30A",null),
            "FreeDistrictBus"=>new("PAZ-4234-04",95,2300),
            "FreeLogger"=>new("KAMAZ-65117 V8",100,1900),
            Shunter=>new("TGM4B",65,1200),
            "FreePassenger"=>new("Saxon BCC 716",null),
            "FreeFreight"=>new("Roos-t 645",100),
            "ScoutDrone"=>new("DJI Mavic 3 Enterprise, normal mode",DroneNormalSpeed*3.6f),
            "Reaper"=>new("MQ-9A Block 5",240*1.852f),
            _=>throw new ArgumentException("Unknown vehicle model",nameof(model))
        };

        // Scheduled transports use the dispatch clock. Vehicles in the same train
        // have one traction source, with independent axles under each body.
        public const int DeliveryTravelTicks=220, DeliveryUnloadTicks=60;
        public const float RailStart=-44, RailEnd=108, CoupledCentres=8.68f, RailHeight=.133f;
        public const string Shunter="FreeShunter";
        public const float ShunterHalfBase=2.3f, CoachHalfBase=2.88f;
        // Speed here is the reference for engine load. The delivery clock
        // governs the trip. Both rail loads use the same shunter.
        public static readonly VehicleSpec DistrictBus=new("FreeDistrictBus",ConvoySpeed,
            new AxleLayout(2.55f,2.32f,.98f),idle:.65f,full:1.1f,engine:"EngineCrawler");
        public static readonly VehicleSpec Logger=new("FreeLogger",ConvoySpeed,
            new AxleLayout(3.29f,(1.87f+3.12f)*.5f,1.079f),idle:.8f,full:1.4f);
        public static readonly VehicleSpec Locomotive=new(Shunter,Reference(Shunter).SpeedKmh.Value/3.6f,
            default,idle:.55f,full:60f/70);
        public static IReadOnlyList<DistrictAid> Deliveries { get; }=Array.AsReadOnly(DistrictAid.All);

        public const float DroneRadius=144, DroneHeight=14, DroneOrbit=42, DroneOrbitRate=.28f;
        public const float DroneTransferSeconds=3, DroneReleaseHeight=2, DroneSpoolSeconds=.36f;

        // Mavic 3 Enterprise, normal mode. Metres, metres per second and degrees.
        public const float DroneMotorDiagonal=.3801f, DroneRotorDiameter=.2388f;
        public const float DroneUnfoldedWidth=.283f, DroneFoldedLength=.221f, DroneFoldedWidth=.0963f;
        public const float DroneNormalSpeed=15, DroneMaxTilt=30, DroneMaxYawRate=200;

        // Mavic 3M proxy: 173 blade passes per second in hover, two blades per rotor.
        public const float DroneRotorHz=173*.5f;
        public const float DroneMotorRadius=.015f; // Motor housing including the arm fairing.

        public const int ReaperTravelSeconds=30, ReaperStationSeconds=90, ReaperRefitSeconds=120;
        public const int ReaperStrikeSeconds=3, ReaperPrice=4*DeliverySchedule.Stores;

        public const float ArmorRange=110, Optics=145;
        public const float TrackThrust=1.55f, TrackBrake=2.35f, WheelThrust=2.25f, WheelBrake=3.25f;
        public const float RackRate=117, CornerAcceleration=2.6f;
        public const float TruckThrust=2.55f, ConvoySpeed=6.77f;
        public const float TrackDetourRadius=4.6f, TrackReverseSpeed=1.8f, EmergencyBrake=8.5f;
        // Load is the fraction of payload on board. A full truck needs more
        // distance to reach cruising speed and more distance to stop.
        public static float TruckAcceleration(float load) => TruckThrust/(1+.35f*load);
        public static float TruckBrake(float load) => WheelBrake/(1+.12f*load);
        public static int Durability(Role role) => role switch
        {
            Role.Tank=>20, Role.Warden or Role.IFV=>12, Role.AFV=>9, _=>1
        };

        // Same role, same road and combat envelope across the two armies.
        // The Dorna has two steering axles and two fixed axles.
        static readonly AxleLayout carrier=new(1.7f,1.58f,1.069f);
        static readonly AxleLayout relay=new(1.68f,(.48f+1.79f)*.5f,1.052f);
        static readonly AxleLayout van=new(1.505f,1.468f,.924f);
        static readonly AxleLayout workshop=new(1.99f,1.85f,.987f);
        static readonly AxleLayout dorna=new(2.63f,(.98f+2.48f)*.5f,1.206f);
        public static readonly AxleLayout Truck=new(2.736f,(1.556f+3.019f)*.5f,1.035f);

        // Accuracy is the base probability before range, target, movement and crew modifiers.
        static readonly VehicleGun cannon=new(Reference("Tank").SlewDegreesPerSecond.Value,8,.90f,.35f,1,
            elevation:16,recoil:.49f,recovery:.56f,burst:1,interval:0,reload:120,spread:40,capacity:24);
        static readonly VehicleGun autocannon=new(Reference("IFV").SlewDegreesPerSecond.Value,5,.36f,.30f,elevation:35,recoil:.26f);
        static readonly VehicleGun pintle=new(Reference("Warden").SlewDegreesPerSecond.Value,4,.27f,.48f);
        static readonly VehicleGun station=new(90,4,.31f,.38f,.78f);

        static VehicleSpec Tank(string name,float idle,float full,string engine) =>
            new(name,4.6f,default,cannon,idle,full,1.49f,40,23,engine:engine);
        static VehicleSpec Carrier(string name,AxleLayout axles,float idle) => new(name,7.7f,axles,pintle,idle);
        static VehicleSpec FightingVehicle(string name,float idle,string engine) =>
            new(name,6.4f,default,autocannon,idle,1.28f,1.255f,48,26,engine:engine);
        static VehicleSpec Digger(string name,float idle) =>
            new(name,3.35f,default,null,idle,1.12f,1.127f,36,20,Reference(name).SlewDegreesPerSecond.Value,"EngineCrawler");
        static VehicleSpec Supply(string name,float idle) => new(name,6.8f,Truck,idle:idle,full:1.21f);
        static VehicleSpec Radio(string name,float idle) => new(name,8.1f,relay,station,idle);
        static VehicleSpec Rescue(string name,float idle,string engine) => new(name,8.4f,van,idle:idle,engine:engine);
        static VehicleSpec Repair(string name,float idle,string engine) => new(name,6.2f,workshop,idle:idle,engine:engine);

        public static readonly IReadOnlyList<VehicleSpec> Field=Array.AsReadOnly(new[]
        {
            Tank("Tank",.84f,1.14f,"EngineTurbine"), Tank("RivalTank",.73f,1.08f,"EngineTrack"),
            FightingVehicle("IFV",.73f,"EngineBlower"), FightingVehicle("RivalIFV",.81f,"EngineTrack"),
            Carrier("Warden",carrier,.78f), Carrier("RivalWarden",carrier,.82f), Carrier("FreeWarden",dorna,.68f),
            Radio("AFV",.76f), Radio("RivalAFV",.72f),
            Digger("Mole",.68f), Digger("RivalMole",.71f), Digger("FreeMole",.74f),
            Supply("Hauler",.72f), Supply("RivalHauler",.67f), Supply("FreeHauler",.75f),
            Rescue("Ambulance",.81f,"EngineTruck"), Rescue("RivalAmbulance",.86f,"EnginePetrol"),
            Repair("Workshop",.71f,"EngineTruck"), Repair("RivalWorkshop",.77f,"EnginePetrol"),
            new VehicleSpec("FreeFieldBus",5.4f,Truck,idle:.65f,full:1.16f)
        });

        static readonly Dictionary<string,VehicleSpec> models=Index();
        static Dictionary<string,VehicleSpec> Index()
        {
            var result=new Dictionary<string,VehicleSpec>(StringComparer.Ordinal);
            foreach (var spec in Field) result.Add(spec.Model,spec);
            return result;
        }

        public static VehicleSpec For(string model) => models[model];
        public static VehicleSpec For(Profile profile,Faction faction) =>
            For(profile==Profile.FieldBus ? profile.FreeModel : profile.ModelFor(faction));
    }
}
