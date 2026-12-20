using System;
using System.Collections.Generic;
using UnityEngine;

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
        // Spotting and the driver's obstacle horizon are independent.
        public float Sight => Gun==null ? Person.NormalSight : Gun.Range+15;
        internal float RoadSight => Gun==null ? Person.NormalSight : 145;
        public string RunningGear => Tracked ? "Tracks" : "Tyres";
        internal VehiclePlates Plates { get; private set; }
        internal void LoadPlates()
        {
            if (Plates!=null) return;
            var model=Resources.Load<GameObject>("Field/Models/"+Model);
            if (!model && Slew>0) return;
            if (!model) throw new InvalidOperationException("Missing vehicle plates for "+Model);
            Plates=new VehiclePlates(this,model.transform);
        }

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

    // Art/machines.py exports the impact markers in the flat bind pose. Keep
    // only metre coordinates (forward, up, left), never a posed or visible rig.
    internal sealed class VehiclePlates
    {
        internal readonly Bounds Hull,Turret,Cargo,Envelope;
        internal readonly Vector2 Pivot;
        internal readonly Vector3 Cradle;
        internal readonly float Barrel;
        internal readonly Bounds[] Fixed;
        internal readonly float Reach;
        internal readonly WheelBed Support;

        internal VehiclePlates(VehicleSpec spec,Transform model)
        {
            string prefix=spec.Model+"_";
            Transform Part(string suffix) => model.Find(prefix+suffix);
            static Vector3 Local(Transform part)
            {
                var p=part.localPosition;
                return new Vector3(Mathf.Round(-p.z*10000),Mathf.Round(p.y*10000),Mathf.Round(p.x*10000))*.0001f;
            }
            Bounds Plate(string name)
            {
                var a=Local(Part("Hit"+name+"Min"));
                var b=Local(Part("Hit"+name+"Max"));
                return new Bounds((a+b)*.5f,Vector3.Max(a,b)-Vector3.Min(a,b));
            }

            // Use the same unposed wheel and roller centres as the suspension.
            var axles=new List<Vector3>();
            string joint=prefix+(spec.Tracked ? "Roll" : "Wheel");
            for (int i=0;i<model.childCount;i++)
            {
                var child=model.GetChild(i);
                if (!child.name.StartsWith(joint,StringComparison.Ordinal)) continue;
                var p=Local(child);
                axles.Add(new Vector3(p.z,p.y,-p.x));
            }
            float stroke=spec.Tracked ? -Local(Part("TrackSpec")).x : WheelBed.TyreStroke;
            Support=new WheelBed(axles.ToArray(),spec.Ride.Tread,stroke);
            Hull=Plate("Hull");
            var parts=new List<Bounds>(10) { Hull,Plate("Engine") };
            var envelope=Hull;
            if (spec.Gun!=null)
            {
                Pivot=Local(Part("Turret")).Ground();
                Cradle=Local(Part("Cradle"))-Pivot.World(0);
                // Mounted guns put the emitter pivot at the face of the barrel.
                Barrel=Local(Part("Emitter")).x-Pivot.x-Cradle.x;
                var turret=Plate("Turret");
                turret.center-=Pivot.World(0);
                Turret=turret;
                float radius=Radius(turret);
                envelope.Encapsulate(new Bounds(Pivot.World(turret.center.y),new Vector3(2*radius,turret.size.y,2*radius)));
            }
            if (Part("Freight"))
            {
                Cargo=Plate("Cargo");
                envelope.Encapsulate(Cargo);
            }
            if (spec.Tracked)
            {
                parts.Add(Plate("TrackL"));
                parts.Add(Plate("TrackR"));
                if (Part("Cab")) parts.Add(Plate("Cab"));
            }
            else
            {
                // The two track markers on wheeled models span every axle.
                for (int i=0;Part("Wheel0"+i) is Transform part;i++)
                {
                    var hub=Local(part);
                    var size=new Vector3(hub.y,hub.y,spec.Ride.Tread)*2;
                    parts.Add(new Bounds(hub,size));
                    hub.z=-hub.z;
                    parts.Add(new Bounds(hub,size));
                }
            }
            Fixed=parts.ToArray();
            foreach (var part in Fixed) envelope.Encapsulate(part);
            Envelope=envelope;
            Reach=Radius(envelope);

            static float Radius(Bounds box) => Vector2.Max(-box.min.Ground(),box.max.Ground()).magnitude;
        }
    }

    // Fit the rigid body to the ground under its running gear. A shot and the
    // visible suspension use the same footprint, but only the latter uses reports.
    internal readonly struct WheelBed
    {
        readonly Vector3[] axles;
        readonly Vector2 centre;
        readonly float lateral, skew, tread, stroke;
        internal readonly float Longitudinal;
        internal const float TyreStroke=.155f;

        internal WheelBed(Vector3[] points,float tread=0,float stroke=TyreStroke)
        {
            this=default;
            axles=points;
            this.tread=tread;
            this.stroke=stroke;
            if (points.Length==0) return;
            foreach (var p in axles) centre+=p.Ground();
            centre/=axles.Length;
            foreach (var p in axles)
            {
                var arm=p.Ground()-centre;
                Longitudinal+=arm.y*arm.y;
                lateral+=arm.x*arm.x;
                skew+=arm.x*arm.y;
            }
        }

        internal static float Surface(Battlefield map,Vector2 at,bool viewed,Vector2 halfTread=default)
        {
            if (map.Routes.Crossing(at) is { Open:true } span && span.Contains(at,span.HalfWidth))
            {
                // The middle of a tank track can miss the board even though
                // its inner half runs on it. Project width across the span.
                float width=Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(span.Axis),halfTread));
                float offset=Mathf.Abs(span.Across(at));
                bool board=Mathf.Abs(offset-BridgeSpan.TrackOffset)<=BridgeSpan.TrackWidth*.5f+width;
                return span.Height(at)+(board ? BridgeSpan.TrackLift : 0);
            }
            return viewed ? map.GroundHeight(at) : map.PhysicalHeight(at);
        }

        internal (float Height,Vector2 Slope) Fit(Battlefield map,Vector2 at,Vector2 facing,bool viewed)
        {
            if (axles==null || axles.Length==0) return (Surface(map,at,viewed),Vector2.zero);
            var across=Vector2.Perpendicular(facing);
            var halfTread=across*tread;
            Span<float> levels=stackalloc float[axles.Length];
            float sum=0,fore=0,side=0;
            for (int i=0;i<axles.Length;i++)
            {
                var p=axles[i];
                levels[i]=Surface(map,at+across*p.x-facing*p.z,viewed,halfTread);
                // Subtract a common reference to keep a flat apron exactly flat.
                float rise=levels[i]-levels[0];
                sum+=rise;
                fore+=rise*(p.z-centre.y);
                side+=rise*(p.x-centre.x);
            }
            // An off-centre sidecar needs the cross term. Two inline wheels
            // have no lateral span and provide only a longitudinal grade.
            float determinant=Longitudinal*lateral-skew*skew;
            float bank=determinant>0 ? (Longitudinal*side-skew*fore)/determinant : 0;
            float grade=Longitudinal>0 ? (fore-skew*bank)/Longitudinal : 0;
            float height=levels[0]+sum/axles.Length-grade*centre.y-bank*centre.x;
            // A deep hole can unload a wheel, but the opposite rim cannot
            // compress its springs past their stops and pass through the hull.
            for (int i=0;i<axles.Length;i++)
                height=Mathf.Max(height,levels[i]-grade*axles[i].z-bank*axles[i].x-stroke);
            return (height,across*bank-facing*grade);
        }
    }

    internal sealed partial class Person
    {
        Battlefield bedMap;
        Vector2 bedPoint,bedFacing;
        int bedRevision;
        (float Height,Vector2 Slope) physicalBed;

        internal (float Height,Vector2 Slope) PhysicalBed(Battlefield map)
        {
            if (bedMap!=map || bedRevision!=map.PhysicalRevision || !bedPoint.Equals(Position) || !bedFacing.Equals(Facing))
            {
                bedMap=map;
                bedRevision=map.PhysicalRevision;
                bedPoint=Position;
                bedFacing=Facing;
                physicalBed=(Team.Vehicle.Plates?.Support ?? default).Fit(map,Position,Facing,false);
            }
            return physicalBed;
        }
    }

    public sealed class VehicleGun
    {
        public readonly float Traverse, Elevation, Recoil, RecoverySeconds, Accuracy, MovementPenalty, TargetSize;
        public readonly int Capacity, SettleTicks, Burst, IntervalTicks, ReloadTicks, ReloadSpread;
        public readonly float Range;

        internal VehicleGun(float traverse,int settle,float accuracy,float movementPenalty,
            float size=.9f,float elevation=26,float recoil=.145f,float recovery=.24f,int burst=3,int interval=5,
            int reload=0,int spread=0,int capacity=180,float range=VehicleLibrary.AutocannonRange)
        {
            Range=range;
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
            "ScoutDrone"=>new("DJI Mavic 3 Enterprise, normal mode",DroneNormalSpeed*3.6f),
            "Reaper"=>new("MQ-9A Block 5",240*1.852f),
            _=>throw new ArgumentException("Unknown vehicle model",nameof(model))
        };

        public const int DeliveryTravelTicks=220, DeliveryUnloadTicks=60;
        public const float RailHeight=.133f;

        public const float DroneRadius=144, DroneHeight=14, DroneOrbit=42, DroneOrbitRate=.28f, DroneLink=180;
        public const float DroneTransferSeconds=3, DroneReleaseHeight=2, DroneSpoolSeconds=.36f;

        // Mavic 3 Enterprise, normal mode. Metres, metres per second and degrees.
        public const float DroneMotorDiagonal=.3801f, DroneRotorDiameter=.2388f;
        public const float DroneUnfoldedWidth=.283f, DroneFoldedLength=.221f, DroneFoldedWidth=.0963f;
        public const float DroneNormalSpeed=15, DroneMaxTilt=30, DroneMaxYawRate=200;

        // Mavic 3M proxy: 173 blade passes per second in hover, two blades per rotor.
        public const float DroneRotorHz=173*.5f;
        public const float DroneMotorRadius=.015f; // Motor housing including the arm fairing.

        public const int ReaperTravelSeconds=30, ReaperStationSeconds=105, ReaperRefitSeconds=120;
        public const int ReaperStrikeSeconds=3, ReaperPrice=750;
        public const float ReaperRadius=240;

        // Vehicle engagements use a tenth of the reference distances on this district.
        public const float ArmorRange=3000/10f, AutocannonRange=2000/10f, MountedRange=1800/10f;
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
            Role.Tank=>20, Role.Warden or Role.IFV=>12, Role.AFV=>9, Role.Badger=>8, _=>1
        };

        // The Dorna has two steering axles and two fixed axles.
        static readonly AxleLayout carrier=new(1.7f,1.58f,1.069f);
        static readonly AxleLayout protectedTruck=new(1.68f,(.48f+1.79f)*.5f,1.052f);
        static readonly AxleLayout van=new(1.505f,1.468f,.924f);
        static readonly AxleLayout workshop=new(1.99f,1.85f,.987f);
        static readonly AxleLayout dorna=new(2.63f,(.98f+2.48f)*.5f,1.206f);
        public static readonly AxleLayout Truck=new(2.736f,(1.556f+3.019f)*.5f,1.035f);

        // Accuracy is the base probability before range, target, movement and crew modifiers.
        static readonly VehicleGun cannon=new(Reference("Tank").SlewDegreesPerSecond.Value,8,.90f,.35f,1,
            elevation:16,recoil:.49f,recovery:.56f,burst:1,interval:0,reload:120,spread:40,capacity:24,range:ArmorRange);
        static readonly VehicleGun autocannon=new(Reference("IFV").SlewDegreesPerSecond.Value,5,.36f,.30f,elevation:35,recoil:.26f);
        static readonly VehicleGun pintle=new(Reference("Warden").SlewDegreesPerSecond.Value,4,.24f,.55f,
            elevation:38,recoil:.024f,recovery:.09f,burst:6,interval:2,capacity:240,range:MountedRange);
        static readonly VehicleGun station=new(90,4,.27f,.36f,.78f,
            elevation:41,recoil:.029f,recovery:.09f,burst:8,interval:2,capacity:300,range:MountedRange);

        static VehicleSpec Tank(string name,float idle,float full,string engine) =>
            new(name,4.6f,default,cannon,idle,full,1.49f,40,23,engine:engine);
        static VehicleSpec Carrier(string name,AxleLayout axles,float idle) => new(name,7.7f,axles,pintle,idle);
        static VehicleSpec FightingVehicle(string name,float idle,string engine) =>
            new(name,6.4f,default,autocannon,idle,1.28f,1.255f,48,26,engine:engine);
        static VehicleSpec Digger(string name,float idle) =>
            new(name,3.35f,default,null,idle,1.12f,1.127f,36,20,Reference(name).SlewDegreesPerSecond.Value,"EngineCrawler");
        static VehicleSpec Supply(string name,float idle) => new(name,6.8f,Truck,idle:idle,full:1.21f);
        static VehicleSpec Mrap(string name,float idle) => new(name,8.1f,protectedTruck,station,idle);
        static VehicleSpec Rescue(string name,float idle,string engine) => new(name,8.4f,van,idle:idle,engine:engine);
        static VehicleSpec Repair(string name,float idle,string engine) => new(name,6.2f,workshop,idle:idle,engine:engine);

        public static readonly IReadOnlyList<VehicleSpec> Field=Array.AsReadOnly(new[]
        {
            Tank("Tank",.84f,1.14f,"EngineTurbine"), Tank("RivalTank",.73f,1.08f,"EngineTrack"),
            FightingVehicle("IFV",.73f,"EngineBlower"), FightingVehicle("RivalIFV",.81f,"EngineTrack"),
            Carrier("Warden",carrier,.78f), Carrier("RivalWarden",carrier,.82f), Carrier("FreeWarden",dorna,.68f),
            Mrap("AFV",.76f), Mrap("RivalAFV",.72f),
            Digger("Mole",.68f), Digger("RivalMole",.71f), Digger("FreeMole",.74f),
            Supply("Hauler",.72f), Supply("RivalHauler",.67f), Supply("FreeHauler",.75f),
            Rescue("Ambulance",.81f,"EngineTruck"), Rescue("RivalAmbulance",.86f,"EnginePetrol"),
            Repair("Workshop",.71f,"EngineTruck"), Repair("RivalWorkshop",.77f,"EnginePetrol"),
            new VehicleSpec("FreeFieldBus",5.4f,Truck,idle:.65f,full:1.16f)
        });

        static readonly Dictionary<string,VehicleSpec> models=Index();
        static Dictionary<string,VehicleSpec> Index()
        {
            var result=new Dictionary<string,VehicleSpec>(Field.Count,StringComparer.Ordinal);
            for (int i=0;i<Field.Count;i++)
            {
                var spec=Field[i];
                result.Add(spec.Model,spec);
            }
            return result;
        }

        // Same tracked running gear and collision markers, with the IFV turret removed.
        static readonly VehicleSpec badger=new("IFV",6.4f,default,null,.73f,1.28f,1.255f,48,26,engine:"EngineBlower");
        public static VehicleSpec For(string model) => models[model];
        internal static (VehicleSpec union,VehicleSpec frontier,VehicleSpec free) Variants(Profile profile)
        {
            VehicleSpec Resolve(Faction faction) => profile.Family==Role.Badger ? badger :
                For(profile==Profile.FieldBus ? profile.FreeModel : profile.ModelFor(faction));
            return (Resolve(Faction.Union),Resolve(Faction.Frontier),Resolve(Faction.FreeTowns));
        }

        public static VehicleSpec For(Profile profile,Faction faction)
        {
            if (profile.Human) return For(profile.ModelFor(faction));
            var variants=profile.Vehicles;
            return faction switch { Faction.Frontier=>variants.frontier, Faction.FreeTowns=>variants.free, _=>variants.union };
        }
    }
}
