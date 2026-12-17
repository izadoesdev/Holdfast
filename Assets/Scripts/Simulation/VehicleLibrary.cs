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
        public readonly float IdlePitch, FullPitch, Volume;
        public readonly VehicleGun Gun;
        public bool Tracked => PivotRate>0;
        public float TargetSize => Gun?.TargetSize ?? .9f;
        public float Sight => Gun==null ? Person.NormalSight : VehicleLibrary.Optics;
        public string Engine => Tracked ? "EngineTrack" : "EngineTruck";
        public string RunningGear => Tracked ? "Tracks" : "Tyres";

        internal VehicleSpec(string model,float speed,AxleLayout axles,VehicleGun gun=null,
            float idle=.72f,float full=1.32f,float gauge=0,float pivot=0,float moving=0)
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
            Volume=Tracked ? (gun?.Burst==1 ? .16f : .13f) : gun==null ? .08f : .1f;
        }
    }

    public sealed class VehicleGun
    {
        public readonly float Traverse, Accuracy, MovementPenalty, TargetSize;
        public readonly int SettleTicks, Burst, IntervalTicks, ReloadTicks, ReloadSpread;
        public float Range => VehicleLibrary.ArmorRange;

        internal VehicleGun(float traverse,int settle,float accuracy,float movementPenalty,
            float size=.9f,int burst=3,int interval=5,int reload=0,int spread=0)
        {
            Traverse=traverse;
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

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class VehicleLibrary
    {
        public const float ArmorRange=110, Optics=145;
        public const float TrackThrust=1.55f, TrackBrake=2.35f, WheelThrust=2.25f, WheelBrake=3.25f;
        public const float RackRate=117, CornerAcceleration=2.6f;
        public const float TruckThrust=2.55f, ConvoySpeed=6.77f;

        // Same role, same road and combat envelope across the two armies.
        // The Dorna has two steering axles and two fixed axles.
        static readonly AxleLayout carrier=new(1.7f,1.58f,1.069f);
        static readonly AxleLayout relay=new(1.68f,(.48f+1.79f)*.5f,1.052f);
        static readonly AxleLayout van=new(1.505f,1.468f,.924f);
        static readonly AxleLayout workshop=new(1.99f,1.85f,.987f);
        static readonly AxleLayout dorna=new(2.63f,(.98f+2.48f)*.5f,1.206f);
        public static readonly AxleLayout Truck=new(2.736f,(1.556f+3.019f)*.5f,1.035f);

        // Accuracy is the base probability before range, target, movement and crew modifiers.
        static readonly VehicleGun cannon=new(40,8,.90f,.35f,1,burst:1,interval:0,reload:120,spread:40);
        static readonly VehicleGun autocannon=new(60,5,.36f,.30f);
        static readonly VehicleGun pintle=new(90,4,.27f,.48f);
        static readonly VehicleGun station=new(90,4,.31f,.38f,.78f);

        static VehicleSpec Tank(string name,float idle,float full) =>
            new(name,4.6f,default,cannon,idle,full,1.49f,40,23);
        static VehicleSpec Carrier(string name,AxleLayout axles,float idle) => new(name,7.7f,axles,pintle,idle);
        static VehicleSpec FightingVehicle(string name,float idle) =>
            new(name,6.4f,default,autocannon,idle,1.28f,1.255f,48,26);
        static VehicleSpec Digger(string name,float idle) =>
            new(name,3.35f,default,null,idle,1.12f,1.127f,36,20);
        static VehicleSpec Supply(string name,float idle) => new(name,6.8f,Truck,idle:idle,full:1.21f);
        static VehicleSpec Radio(string name,float idle) => new(name,8.1f,relay,station,idle);
        static VehicleSpec Rescue(string name,float idle) => new(name,8.4f,van,idle:idle);
        static VehicleSpec Repair(string name,float idle) => new(name,6.2f,workshop,idle:idle);

        public static readonly IReadOnlyList<VehicleSpec> Field=Array.AsReadOnly(new[]
        {
            Tank("Tank",.84f,1.14f), Tank("RivalTank",.73f,1.08f),
            FightingVehicle("IFV",.73f), FightingVehicle("RivalIFV",.81f),
            Carrier("Warden",carrier,.78f), Carrier("RivalWarden",carrier,.82f), Carrier("FreeWarden",dorna,.68f),
            Radio("AFV",.76f), Radio("RivalAFV",.72f),
            Digger("Mole",.68f), Digger("RivalMole",.71f), Digger("FreeMole",.74f),
            Supply("Hauler",.72f), Supply("RivalHauler",.67f), Supply("FreeHauler",.75f),
            Rescue("Ambulance",.81f), Rescue("RivalAmbulance",.86f),
            Repair("Workshop",.71f), Repair("RivalWorkshop",.77f),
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
