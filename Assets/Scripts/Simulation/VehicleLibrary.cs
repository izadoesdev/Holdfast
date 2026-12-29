using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum VehicleArmor : byte { None, Light, Tank }

    // Game units are metres, seconds and degrees. See docs/ROSTER.md for
    // variants and docs/DEVELOPMENT.md for the original movement calibration.
    public sealed class VehicleSpec
    {
        public readonly string Model;
        // National chassis override the crew, seats and standard load only where they differ.
        internal readonly int? Crew, Seats, Stores;
        internal readonly int OpenTicks;
        internal readonly bool TruckSweep, Tailgate;
        internal readonly Rotorcraft Airframe;
        public readonly VehicleArmor Armor;
        public readonly int Durability, CabHitsToDisable;
        public bool Armored => Armor!=VehicleArmor.None;
        internal bool Burning(int injuries) => (Durability-injuries)*3<=Durability;
        internal string Build => Model;
        internal readonly byte MainCaliber;
        internal readonly int HeavyRpm, ExtraTyres;
        internal readonly float SkidArm, ReverseSpeed;
        internal readonly VehicleReference Book;
        public readonly AxleLayout Axles;
        // Off the road the shaking holds a vehicle back, not its power.
        public readonly float Speed, OffRoadSpeed, HalfTrack, PivotRate, MovingTurnRate;
        // Leaving the road it coasts down to what the ground allows, no faster than it would pull away.
        internal float GroundSpeed(bool road,float current,float load=0) => road ? Speed :
            Mathf.Max(OffRoadSpeed,Mathf.Min(Speed,current)-Pull(load,current)*Skirmish.Step);
        // What a metre off the road costs in percent of one on it, by the time both take.
        internal int OffRoadPrice => Mathf.RoundToInt(100*Speed/OffRoadSpeed);
        internal int ToGateTicks(int seat) =>
            Profile.RiseTicks+Mathf.CeilToInt(Plates.TailgateWalk[seat]/(Profile.AisleSpeed*Skirmish.Step));
        // Seconds for a way worth that many metres of road (see Routes.Ride and Routes.Least), bends, start and halt included.
        internal float DriveTime(float road) => road/(Laws.Underway*Speed);
        // The load is the current freight and passengers in tonnes.
        internal float Mass(float load) => Ride.Kerb ? Ride.Tonnes+load : Ride.Tonnes;
        internal float Pull(float load=0,float speed=0) => Laws.Pull(Book.Kilowatts,Mass(load),Tracked,speed);
        internal readonly bool Autoloader, Artillery, FacesAft, FieldStation;
        internal readonly (float Travel,float Recovery) BatterySlide;
        // Display only. Port is the mouth of the chute in the level model.
        // Lock and discharge are fractions of this shot's actual reload.
        internal readonly (float Angle,float Lock,float Discharge,Vector3 Port,float Length,float Diameter) Loading;
        public readonly float IdlePitch, FullPitch, Volume, Slew;
        // Cubic metres of the bucket in the maker's data sheet. See docs/FORMULAS.md.
        internal readonly float Bucket;
        // Its arm hangs behind the rear axle and swings a quarter turn to either side of straight back.
        // How far behind the middle of the hull a backhoe's arm turns.
        internal readonly float Backhoe;
        internal bool DigsAft => Backhoe>0;
        // Its own size where the class size does not fit.
        internal readonly Vector2? Half;
        public readonly string Engine;
        // Tread is the half-width of one tyre or shoe. Mass and payload are in tonnes.
        public readonly (float Tread,float Tonnes,float Payload,bool Kerb,bool Beam,float Impulse,float Auxiliary,
            (float Height,float PitchRadius,float RollRadius,float Hertz,float Damping) Body) Ride;
        public readonly VehicleGun Gun;
        internal readonly Vector3[] SmokeTubes;
        internal int SmokeBanks => SmokeTubes.Length>0 ? 2 : 0;
        internal MountSpec[] Secondary { get; private set; }
        internal readonly OpenSeat[] OpenSeats;
        internal int OpenStation { get; private set; }
        internal bool OpenGun => OpenSeats.Length>0 && OpenStation<0;
        public bool Tracked => PivotRate>0;
        // Spotting and the driver's obstacle horizon are independent.
        internal float ArmedRange { get; private set; }
        internal int TubeIndex { get; private set; }
        internal int MissileCapacity { get; private set; }
        internal bool MissilesOnly => Gun?.Capacity==0 && MissileCapacity>0;
        internal bool HasWeapon(int mount)
        {
            if (mount==(int)VehicleMount.Main) return Artillery || Gun!=null && !MissilesOnly;
            foreach (var station in Secondary)
                if ((int)station.Id==mount) return true;
            return false;
        }
        // Beyond loaded rails or a chambered missile. No confirmed spare rack for this ZBL-08.
        internal const byte CarrierTicksAt150=80;
        internal readonly byte MissileTicksAt150;
        internal readonly int SpareMissiles, MissileLoadTicks;
        internal readonly Laws.Optic Optics;
        internal const float RoadHorizon=130;
        internal float RoadSight => Gun==null ? RoadHorizon : 145;
        // Hull-relative yaw in degrees. Clear the cab, rear deck and fuel drums.
        readonly float depression;
        readonly (float shift,float start,float end,float floor) deck;
        internal float MinimumElevation(float yaw)
        {
            if (deck.end==0) return depression;
            float bearing=Mathf.Repeat(yaw+deck.shift,360);
            return bearing>=deck.start && bearing<=deck.end ? deck.floor : depression;
        }

        // How steeply the gun points down over this side of the deck at most, as rise over run.
        internal float LowestSlope(Vector2 facing,Vector2 aim,Vector2 bedSlope)
        {
            float floor=MinimumElevation(-BattleMath.SignedAngle(facing,aim));
            return floor<=-90 ? float.NegativeInfinity : BattleMath.Tan(floor*Mathf.Deg2Rad+BattleMath.Atan(Vector2.Dot(bedSlope,aim))+.001f);
        }

        internal bool ClearsDeck(Vector2 facing,Vector2 aim,float slope,Vector2 bedSlope)
        {
            float floor=MinimumElevation(-BattleMath.SignedAngle(facing,aim));
            return floor<=-90 || BattleMath.Atan(slope)-BattleMath.Atan(Vector2.Dot(bedSlope,aim))>=floor*Mathf.Deg2Rad;
        }

        public string RunningGear => Tracked ? "Tracks" : "Tyres";
        internal string LoadedEngine => Engine switch
        {
            // The governor holds a helicopter's turbine at one speed, on the pad and in the air.
            _ when Airframe.Radius>0=>Engine,
            "EnginePetrol"=>"EngineWheelsPull",
            _=>Engine+"Pull"
        };
        internal VehiclePlates Plates { get; private set; }
        internal (float Depth,float Pressure,float Resistance) Contact(in Laws.Soil soil,float load) =>
            ContactAtMass(soil,Mass(load));

        internal (float Depth,float Pressure,float Resistance) ContactAtMass(in Laws.Soil soil,float tonnes)
        {
            if (Airframe.Radius>0) return default;
            float length=Tracked ? Plates.TrackLength : soil.TyreLength(Plates.TyreDiameter);
            return Laws.Contact(soil,tonnes,
                Ride.Tread*2,length,Tracked ? 2 : Plates.Tyres);
        }

        internal void LoadPlates()
        {
            if (Plates!=null) return;
            var model=RuleData.Model(Model);
            if (!model && Slew>0) return;
            if (!model) throw new InvalidOperationException("Missing vehicle plates for "+Model);
            Plates=new VehiclePlates(this,model.transform);
        }

        internal VehicleSpec(string model,string engine,VehicleReference book,
            (float,float,float,bool,bool,float,float,(float,float,float,float,float)) ride,
            AxleLayout axles=default,VehicleGun gun=null,float idle=.72f,float full=1.32f,float gauge=0,
            float pivot=0,float moving=0,Vector3[] smoke=null,
            VehicleArmor armor=VehicleArmor.None,int durability=1,int cabHits=5,float bucket=0,Rotorcraft airframe=default,
            int? crew=null,int? seats=null,int? stores=null,int open=16,bool truckSweep=false,bool tailgate=false,
            byte caliber=0,float reverseKmh=VehicleLibrary.TrackReverseKmh,float floor=-90,
            (float shift,float start,float end,float floor) deck=default,Laws.Optic optics=null,bool auto=false,
            (float,float,float,Vector3,float,float) loading=default,int heavyRpm=600,
            byte flight=0,int spares=0,int reload=213,bool artillery=false,bool aft=false,
            (float,float) slide=default,bool fieldStation=false,float skid=0,int extraTyres=0,
            Vector2? half=null,float tail=0)
        {
            Model=model; Book=book; Ride=ride;
            Crew=crew; Seats=seats; Stores=stores; OpenTicks=open; TruckSweep=truckSweep;
            MainCaliber=caliber; ReverseSpeed=Laws.DriveScale*reverseKmh/3.6f; depression=floor; this.deck=deck;
            Autoloader=auto; Loading=loading; Optics=optics ?? Laws.Eye;
            HeavyRpm=gun?.Machine==FireClass.Heavy ? gun.Rpm : heavyRpm;
            MissileTicksAt150=flight; SpareMissiles=spares; MissileLoadTicks=reload;
            Artillery=artillery; FacesAft=aft; BatterySlide=slide; FieldStation=fieldStation;
            SkidArm=skid; ExtraTyres=extraTyres; Tailgate=tailgate;
            Bucket=bucket; Half=half; Backhoe=tail; Airframe=airframe; Armor=armor; Durability=durability;
            CabHitsToDisable=Armored ? 0 : cabHits;
            float roadSpeed=book.SpeedKmh.GetValueOrDefault()/3.6f;
            Speed=airframe.Radius>0 ? VehicleLibrary.FlightSpeed(airframe) : Laws.DriveScale*roadSpeed;
            OffRoadSpeed=airframe.Radius>0 ? Speed : Laws.DriveScale*book.OffRoadKmh/3.6f;
            Axles=axles;
            HalfTrack=gauge>0 ? gauge : axles.HalfTrack;
            PivotRate=pivot; MovingTurnRate=moving; Gun=gun;
            OpenSeats=OpenSeat.Places(Build);
            SmokeTubes=smoke ?? Array.Empty<Vector3>();
            IdlePitch=idle; FullPitch=full;
            Slew=book.SlewDegreesPerSecond ?? 0;
            Engine=engine;
            Volume=airframe.Radius>0 || armor==VehicleArmor.Tank ? .16f : Tracked ? .13f : gun==null ? .08f : .1f;
        }

        // MountSpec reads the carrier's gun rate by key, so bind after indexing the fleet.
        internal void BindMounts()
        {
            if (Secondary!=null) throw new InvalidOperationException("Mounts already bound for "+Model);
            Secondary=MountSpec.Fit(Build);
            OpenStation=Array.FindIndex(Secondary,m=>m.Exposed);
            ArmedRange=Gun?.Range ?? 0;
            TubeIndex=-1;
            for (int i=0;i<Secondary.Length;i++)
            {
                ArmedRange=Mathf.Max(ArmedRange,Secondary[i].Gun.Range);
                if (Secondary[i].Id==VehicleMount.Tube) TubeIndex=i;
                if (Secondary[i].Weapon==Weapon.Launcher) MissileCapacity+=Secondary[i].Gun.Capacity;
            }
        }
    }

    // Art/machines.py exports the impact markers in the flat bind pose. Keep
    // only metre coordinates (forward, up, left), never a posed or visible rig.
    internal sealed class VehiclePlates
    {
        internal readonly Bounds Hull,Turret,Cargo,Envelope;
        internal readonly Vector2 Pivot;
        internal readonly Vector2[] Crew;
        internal readonly Vector3 Rotor;
        internal readonly (float Forward,float Offset,float Sill,float Beam) Rope;
        internal readonly Vector3 Cradle;
        internal readonly Vector3[] Exits;
        internal readonly float[] TailgateWalk;
        // Both direct and indirect launchers spend the round before publishing it.
        internal int TubeAfter(int remaining) => Exits is { Length: >1 } ? Exits.Length-1-remaining : -1;
        internal readonly (Vector3 Base,Vector3 Cradle,Vector3 Tip)[] Stations;
        internal readonly Vector3 SmokeL,SmokeR;
        internal readonly float Barrel,TwinOffset;
        internal readonly Bounds[] Fixed;
        internal readonly int FirstTrack=-1;
        internal readonly float Reach;
        internal readonly WheelBed Support;
        internal readonly float TrackLength, TyreDiameter;
        // How far ahead of the middle the doors of a cab are, where its driver sits. Nought for a hull that is left by its hatches.
        internal readonly float CabDoor;
        internal readonly int Tyres;

        // Null joints mean the station turns with the main turret or gun.
        // A missile rail shares traverse but has its own elevation hinge.
        internal static (string Ring,string Cradle,string Tip) StationJoints(in MountSpec gun)
        {
            string tag=gun.Exit==VehicleMount.Main ? "" : gun.Exit.ToString();
            bool rail=gun.Exit is VehicleMount.MissileL or VehicleMount.MissileR;
            return (gun.Shared ? null : tag+"Turret",gun.Shared && !rail ? null : tag+"Cradle",
                rail ? tag : tag+"Emitter");
        }

        internal HullPart GearAt(Vector2 local,bool under)
        {
            if (!under)
            {
                bool covered=false;
                foreach (var box in Fixed)
                    if (BattleMath.Contains(box,local.World(box.center.y))) { covered=true; break; }
                if (!covered) return HullPart.None;
            }
            if (FirstTrack>=0)
            {
                var point=local.World(0);
                return BattleMath.SqrDistance(Fixed[FirstTrack],point)<=BattleMath.SqrDistance(Fixed[FirstTrack+1],point)
                    ? HullPart.LeftTrack : HullPart.RightTrack;
            }
            int wheel=Support.Nearest(new Vector2(local.y,-local.x));
            return wheel<0 ? HullPart.None : (HullPart)((int)HullPart.FirstWheel+wheel);
        }

        internal VehiclePlates(VehicleSpec spec,Transform model)
        {
            string prefix=spec.Model+"_";
            Transform Part(string suffix) => model.Find(prefix+suffix);
            static Vector3 Local(Transform part)
            {
                var p=part.localPosition;
                return new Vector3(Mathf.Round(-p.z*10000),Mathf.Round(p.y*10000),Mathf.Round(p.x*10000))*.0001f;
            }
            Vector3 Marker(string name) => Local(Part(name) ??
                throw new InvalidOperationException("Missing vehicle marker "+prefix+name));
            Bounds Plate(string name)
            {
                var a=Marker("Hit"+name+"Min");
                var b=Marker("Hit"+name+"Max");
                return new Bounds((a+b)*.5f,Vector3.Max(a,b)-Vector3.Min(a,b));
            }

            if (Part("CabDoorL")!=null) CabDoor=Marker("SeatDriver").x;
            if (spec.Tailgate)
            {
                float hinge=Marker("Gate").x;
                TailgateWalk=new float[Profile.Roster[(int)Role.Hauler].Seats];
                for (int i=0;i<TailgateWalk.Length;i++)
                    TailgateWalk[i]=Mathf.Abs(Marker("SeatPassenger"+i).x-hinge);
            }
            if (spec.Airframe.Crew>0)
            {
                Rotor=Marker("Rotor");
                Crew=new Vector2[spec.Airframe.Crew];
                Crew[0]=Marker("SeatDriver").Ground();
                Crew[1]=Marker(spec.Airframe.Seats>0 ? "SeatCopilot" : "SeatGunner").Ground();
                if (Crew.Length>2) Crew[2]=Marker("SeatChiefL").Ground();
                if (Crew.Length>3) Crew[3]=Marker("SeatChiefR").Ground();
                if (spec.Airframe.Seats>0)
                {
                    var beam=Marker("RopeL");
                    Rope=(beam.x,Mathf.Abs(beam.z),Marker("DoorL").y,beam.y);
                }
            }

            // Use the same unposed wheel and roller centres as the suspension.
            var axles=new List<Vector3>();
            string joint=prefix+(spec.Tracked ? "Roll" : "Wheel");
            string pad=prefix+"PadL";
            var track=spec.Tracked ? Marker("TrackSpec") : default;
            float pitch=Mathf.Abs(track.z),contactHeight=0;
            int shoes=1; // Central link is BeltL, the rest are PadL.
            if (spec.Tracked)
            {
                // A link centred on the end roller still bears on its heel.
                // Circular rise over half a pitch plus 5 mm tread relief.
                float sole=Marker("BeltL_Detail").y;
                float radius=Marker("Roll0_Detail").y-sole;
                contactHeight=sole+pitch*pitch/(8*radius)+.005f;
            }
            for (int i=0;i<model.childCount;i++)
            {
                var child=model.GetChild(i);
                string name=child.name;
                if (spec.Tracked && name.StartsWith(pad,StringComparison.Ordinal) && Local(child).y<=contactHeight)
                    ++shoes;
                if (!name.StartsWith(joint,StringComparison.Ordinal) && name!=prefix+"TailWheel" && name!=prefix+"NoseWheel") continue;
                var p=Local(child);
                axles.Add(new Vector3(p.z,p.y,-p.x));
            }
            if (spec.Tracked) TrackLength=shoes*pitch;
            else if (Part("SkidL"))
            {
                // Skid pivots bisect the two struts in Art/skidcraft.py.
                float arm=spec.SkidArm;
                if (arm<=0) throw new InvalidOperationException("Missing skid geometry for "+spec.Model);
                foreach (var skid in new[]{Marker("SkidL"),Marker("SkidR")})
                {
                    axles.Add(new Vector3(skid.z,0,-skid.x-arm));
                    axles.Add(new Vector3(skid.z,0,-skid.x+arm));
                }
            }
            else
            {
                Tyres=axles.Count+spec.ExtraTyres; // Dual rear tyres on shared hubs.
                TyreDiameter=2*axles[0].y;
            }
            float stroke=spec.Tracked ? -track.x : WheelBed.TyreStroke;
            Support=new WheelBed(axles.ToArray(),spec.Ride.Tread,stroke);
            Hull=Plate("Hull");
            var parts=new List<Bounds>(10) { Hull,Plate("Engine") };
            var envelope=Hull;
            if (Part("HitBedMin")) parts.Add(Plate("Bed"));
            if (spec.Gun!=null || spec.Artillery)
            {
                bool sightOnly=spec.MissilesOnly;
                var ringPivot=Marker(sightOnly ? "Gimbal" : "Turret");
                Pivot=ringPivot.Ground();
                var mainCradle=sightOnly ? ringPivot : Marker("Cradle");
                Cradle=mainCradle-Pivot.World(0);
                // Mounted guns put the emitter pivot at the face of the barrel.
                var emitter=sightOnly ? mainCradle : Marker("Emitter");
                Barrel=emitter.x-Pivot.x-Cradle.x;
                if (spec.Artillery || Part("Tube00"))
                {
                    var tubes=new List<Vector3>();
                    for (int i=0;Part("Tube"+i.ToString("00")) is Transform tube;i++)
                        tubes.Add(Local(tube)-mainCradle);
                    if (tubes.Count==0) tubes.Add(emitter-mainCradle);
                    Exits=tubes.ToArray();
                }
                if (Part("TwinEmitter") is Transform twin) TwinOffset=Local(twin).z-emitter.z;
                Stations=new (Vector3,Vector3,Vector3)[spec.Secondary.Length];
                for (int i=0;i<Stations.Length;i++)
                {
                    ref readonly var gun=ref spec.Secondary[i];
                    var (ring,hinge,tip)=StationJoints(gun);
                    var parent=gun.OnHull ? default : Pivot.World(0);
                    var anchor=ring==null ? parent : Marker(ring);
                    var cradle=hinge!=null ? Marker(hinge) : gun.OnHull ? Marker(tip) : mainCradle;
                    Stations[i]=(anchor-parent,cradle-anchor,Marker(tip)-cradle);
                }
                for (int i=0;i<spec.OpenSeats.Length;i++)
                {
                    var place=spec.OpenSeats[i];
                    if (place.Passenger) continue;
                    int station=spec.OpenStation;
                    var ring=station<0 ? Pivot : Stations[station].Base.Ground()+
                        (spec.Secondary[station].OnHull ? Vector2.zero : Pivot);
                    spec.OpenSeats[i]=new OpenSeat(place,ring,Marker(place.Joint).Ground(),
                        place.Lid is string lid ? Marker(lid).y : 0);
                }
                if (!sightOnly)
                {
                    var turret=Plate("Turret");
                    turret.center-=Pivot.World(0);
                    Turret=turret;
                    float radius=Radius(turret);
                    envelope.Encapsulate(new Bounds(Pivot.World(turret.center.y),new Vector3(2*radius,turret.size.y,2*radius)));
                }
                if (spec.SmokeBanks>0)
                {
                    SmokeL=Marker("SmokeL")-Pivot.World(0);
                    SmokeR=Marker("SmokeR")-Pivot.World(0);
                }
            }
            if (Part("Freight"))
            {
                Cargo=Plate("Cargo");
                envelope.Encapsulate(Cargo);
                // The floor and frame it stands on stay solid when the bed is empty.
                const float frame=.45f;
                parts.Add(new Bounds(Cargo.center-Vector3.up*(Cargo.extents.y+frame*.5f),new Vector3(Cargo.size.x,frame,Cargo.size.z)));
            }
            if (spec.Tracked)
            {
                FirstTrack=parts.Count;
                parts.Add(Plate("TrackL"));
                parts.Add(Plate("TrackR"));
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
            // The driver of an excavator sits in a cab of his own.
            if (Part("Bucket")) parts.Add(Plate("Cab"));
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
        readonly float lateral, skew, tread, stroke, equalizer;
        internal readonly float Longitudinal;
        internal const float TyreStroke=.155f;

        // The wheel or roller nearest to a point on this side of the hull.
        internal int Nearest(Vector2 point)
        {
            int nearest=-1;
            float closest=float.PositiveInfinity;
            for (int i=0;i<axles?.Length;i++)
            {
                var axle=axles[i].Ground();
                if (point.x*axle.x<0) continue;
                float distance=(point-axle).sqrMagnitude;
                if (distance>=closest) continue;
                closest=distance;
                nearest=i;
            }
            return nearest;
        }

        internal WheelBed(Vector3[] points,float tread=0,float stroke=TyreStroke,float equalizer=0)
        {
            this=default;
            axles=points;
            this.tread=tread;
            this.stroke=stroke;
            this.equalizer=equalizer;
            if (points.Length==0) return;
            foreach (var p in axles) centre+=p.Ground();
            centre/=axles.Length;
            foreach (var p in axles)
            {
                var arm=p.Ground()-centre;
                if (equalizer>0 && p.z>=0) arm.y=equalizer-centre.y;
                Longitudinal+=arm.y*arm.y;
                lateral+=arm.x*arm.x;
                skew+=arm.x*arm.y;
            }
        }

        internal static float Surface(Battlefield map,Vector2 at,bool viewed,Vector2 halfTread=default)
        {
            if (map.DeckAt(at) is {} span) return span.BoardHeight(at,halfTread);
            return viewed ? map.GroundHeight(at) : map.PhysicalHeight(at);
        }

        internal (float Height,Vector2 Slope) Fit(Battlefield map,Vector2 at,Vector2 facing,bool viewed,
            ReadOnlySpan<float> sunk=default)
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
                if (sunk.Length>0) levels[i]-=sunk[i];
                // Subtract a common reference to keep a flat apron exactly flat.
                float rise=levels[i]-levels[0];
                sum+=rise;
                // The displayed tandem bears on a walking beam. Sample both
                // footprints and their travel stops, apply load at the pivot.
                float z=equalizer>0 && p.z>=0 ? equalizer : p.z;
                fore+=rise*(z-centre.y);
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
        [LanLocal("Wheel contact cached by terrain revision and pose.")]
        (Battlefield Map, int Revision, Vector2 Point, Vector2 Facing, (float Height, Vector2 Slope) Support) bed;

        internal (float Height,Vector2 Slope) PhysicalBed(Battlefield map)
        {
            if (Flight!=null)
            {
                if (Airborne) return (Flight.Level,Vector2.zero);
                if (Skirmish.Aviation.FlightDeck(map,Team,Position) is float deck) return (deck,Vector2.zero);
            }
            if (bed.Map!=map || bed.Revision!=map.PhysicalRevision || !bed.Point.Equals(Position) || !bed.Facing.Equals(Facing))
                bed=(map,map.PhysicalRevision,Position,Facing,
                    (Team.Vehicle.Plates?.Support ?? default).Fit(map,Position,Facing,false));
            return bed.Support;
        }
    }

    public sealed class VehicleGun
    {
        public readonly float Traverse, Elevation, Recoil, RecoverySeconds;
        // Seconds to reach those rates, and to stop from them. A turret drive of 60°/s has to gain 120°/s² (MIL-T-63533). The
        // test of a tank's allows 400 mils to reach full speed, which takes 1.07 s at the 750 mils/s of an M1 (MIL-T-62222).
        internal readonly float SpinUp;
        internal const float LightSpin=.5f, TankSpin=1.07f;
        public readonly int Capacity, ReadyRounds, SettleTicks, Burst, ReloadTicks, ReloadSpread;
        internal readonly (int capacity,int swap) Feed;
        // Topping up the reserve must not change the feeding belt or the next barrel.
        internal int InFeed(in Magazine feed,int stock) => feed.Loaded>0 ? feed.Loaded : Mathf.Min(ReadyRounds,stock);
        internal bool ChangeFeed(ref Magazine feed,int left)
        {
            if (Feed.swap==0) return false;
            feed.Loaded=InFeed(feed,left+1)-1;
            return feed.Loaded==0 && left>0;
        }
        internal readonly int Rpm;
        readonly int BudgetInterval;
        internal readonly FireClass Machine;
        // The last shot lands before the crew reports and settles on the correction.
        readonly int burstAndReport;
        internal int CannonPeriod(float distance) => burstAndReport+Shot.AutocannonTicks(distance);

        // Every round knocks the gun off by one kick, and until the next its mount brings it back: all but a twentieth within
        // the time it settles in. So a long burst stays about where its second round went.
        internal float Climb(int rounds)
        {
            if (Machine is FireClass.Medium or FireClass.Heavy) return rounds;
            float left=BattleMath.Exp(-3*60000f/(Rpm*SettleTicks*FireClock.TickMs));
            return (1-BattleMath.Pow(left,rounds))/(1-left);
        }

        internal int MachineWait(int round,bool held,int period,bool opening,out byte offset)
        {
            // A hard area order sweeps at cyclic speed, re-laying at each new bearing.
            if (opening) period=(round+1)*60000/Rpm/FireClock.TickMs+SettleTicks;
            return FireClock.Wait(Rpm,round,held,period,out offset);
        }
        internal int Wait(int round,bool held,int pause,out byte offset) =>
            FireClock.Wait(Rpm,round,held,round*BudgetInterval+pause,out offset);
        internal float Sustained(float distance)
        {
            if (Machine is FireClass.Medium or FireClass.Heavy)
            {
                var clock=FireClock.For(Machine);
                return Feed.capacity>0 ? clock.Sustained(Feed,Rpm) :
                    Burst/(ReloadTicks*Skirmish.Step);
            }
            float ticks=ReloadTicks==0 ? CannonPeriod(distance) : ReloadTicks+Mathf.Max(0,ReloadSpread-1)*.5f;
            return Burst/(ticks*Skirmish.Step);
        }
        public readonly float Range;

        internal VehicleGun(float traverse,int settle,float elevation=26,float recoil=.145f,float recovery=.24f,int burst=3,int interval=5,
            int reload=0,int spread=0,int capacity=180,float range=VehicleLibrary.AutocannonRange,int rpm=600,FireClass? machine=null,
            int ready=0,(int capacity,int swap) feed=default,float spin=LightSpin)
        {
            Range=range;
            Traverse=traverse;
            Elevation=elevation;
            SpinUp=spin;
            Recoil=recoil;
            RecoverySeconds=recovery;
            Capacity=capacity;
            Feed=feed;
            ReadyRounds=ready>0 ? ready : Feed.capacity>0 ? Feed.capacity : capacity;
            SettleTicks=settle;
            if (machine.HasValue)
            {
                Machine=machine.Value;
                var clock=FireClock.For(Machine);
                burst=clock.Burst;
                reload=clock.Period(burst);
                interval=0;
            }
            Burst=burst;
            BudgetInterval=interval;
            Rpm=rpm;
            ReloadTicks=reload;
            ReloadSpread=spread;
            if (reload==0) burstAndReport=(burst-1)*60000/rpm/FireClock.TickMs+Laws.MessageTicks(2)+settle;
        }
    }

    // Use null for a lower bound, a related chassis or an unknown conversion.
    // These are reference figures, independent of district movement and aim tuning.
    public readonly struct VehicleReference
    {
        public readonly string Analogue, Call;
        public readonly float? SpeedKmh, SlewDegreesPerSecond, RatedRpm;
        // Engine power, and what it reaches on a dirt road. Sources in docs/FORMULAS.md.
        internal readonly float Kilowatts;
        internal readonly float OffRoadKmh;
        internal VehicleReference(string analogue,float? speedKmh,float? rpm=null,float? slew=null,string call=null,float power=0,float offRoad=0)
        {
            Analogue=analogue; Call=call ?? analogue;
            SpeedKmh=speedKmh; RatedRpm=rpm; SlewDegreesPerSecond=slew;
            Kilowatts=power; OffRoadKmh=offRoad;
        }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class VehicleLibrary
    {
        // Missing dirt-road maximums use the class median in FORMULAS.md. Cross-country speeds are unknown.
        // Neither maker of a backhoe loader prints how fast its arm swings. Set by eye: a quarter turn in a second and a half.
        const float Backhoe=60;
        const int TruckDirt=35, TankDirt=45, TrackedCarrierDirt=45, WheeledCarrierDirt=60;

        public static VehicleReference Reference(string model) => model switch
        {
            "ScoutDrone"=>new("RQ-28A",40),
            "RivalScoutDrone"=>new("DJI Mavic 3E",DroneNormalSpeed*3.6f,call:"Mavic 3E"),
            "ChinaScoutDrone"=>new("Autel EVO II Enterprise",72,call:"EVO II"),
            "FreeScoutDrone"=>new("Nazgul ECO XL5",null,call:"Nazgul"),
            "Reaper"=>new("MQ-9A Reaper",240*1.852f,call:"Reaper"),
            "RivalReaper"=>new("Orion",null),
            "ChinaReaper"=>new("GJ-2",null),
            "FreeReaper"=>new("Shaheen",null),
            _=>models.TryGetValue(model,out var spec) ? spec.Book : throw new ArgumentException("Unknown vehicle model",nameof(model))
        };

        public const int DeliveryTravelTicks=220, DeliveryUnloadTicks=60;

        // DJI Mavic 3E tele/wide equivalent focal lengths. Use the same
        // two-row scan for all low patrol cameras until each is measured.
        internal static readonly Laws.Optic PatrolCamera=new(162f/24,14);
        public const float DroneRadius=144, DroneHeight=40, DroneOrbit=42, DroneOrbitRate=DroneNormalSpeed/(2*DroneOrbit), DroneLink=180;
        public const float DroneTransferSeconds=3, DroneReleaseHeight=2, DroneSpoolSeconds=.36f;

        // Mavic 3 Enterprise, normal mode. Metres, metres per second and degrees.
        public const float DroneMotorDiagonal=.3801f;
        // It climbs and comes home at 6 m/s at most, and dives as fast as it flies. A smooth start and end take half as long again.
        internal const float DroneClimbSeconds=1.5f*(DroneHeight-DroneReleaseHeight)/6, DroneDiveSeconds=1.5f*(DroneHeight-DroneReleaseHeight)/DroneNormalSpeed;
        public const float DroneNormalSpeed=15, DroneMaxTilt=30, DroneMaxYawRate=200;

        // Mavic 3M proxy: 173 blade passes per second in hover, two blades per rotor.
        public const float DroneRotorHz=173*.5f;

        public const int ReaperTravelSeconds=30, ReaperStationSeconds=105, ReaperRefitSeconds=120;
        public const int ReaperStrikeSeconds=3, ReaperPrice=750;
        public const float ReaperRadius=240;

        // Vehicle engagements use a tenth of the reference distances on this district.
        internal const float MissileElevation=24, MissileCarrierRange=8000/RangeScale;
        public const float RangeScale=10, ArmorRange=3000/RangeScale, AutocannonRange=2000/RangeScale,
            MountedRange=1800/RangeScale;
        public const float RackRate=117, CornerAcceleration=2.6f;
        public const float TrackDetourRadius=4.6f, TrackReverseKmh=11.3f, WheelReverseSpeed=3.6f;
        // Every driver stops at the rate nine out of ten exceed (AASHTO), and in an emergency at the grip of dry pavement.
        internal const float ServiceBrake=3.4f, EmergencyBrake=.8f*Shell.Gravity;
        static readonly AxleLayout workshop=new(1.99f,1.85f,.987f);
        public static readonly AxleLayout Truck=new(2.736f,(1.556f+3.019f)*.5f,1.035f);

        // The three-man crews have to load by hand once the carousel is empty.
        internal static readonly int ManualCycle=FireClock.CycleTicks((1+2)*.5f);

        // Practical rates and loader times are recorded with each tank in docs/ROSTER.md.
        static VehicleGun Cannon(float slew,int settle,int reload,int capacity,int ready,int spread=0,float stroke=.3f) =>
            new(slew,settle,elevation:16,recoil:stroke,recovery:.56f,burst:1,interval:0,
                reload:reload,spread:spread,capacity:capacity,range:ArmorRange,ready:ready,spin:VehicleGun.TankSpin);
        // Estimated visible slide only. Keep the air mounts separate from ground cannon travel.
        const float HelicopterStroke=.026f;
        // What a crew fires at one target before it corrects.
        const int HelicopterBurst=10;
        static VehicleGun Autocannon(int rpm,float travel,float traverse=60,int capacity=180,(int capacity,int swap) feed=default,int burst=3) =>
            new(traverse,5,elevation:35,recoil:travel,recovery:Mathf.Min(.24f,60f/rpm),rpm:rpm,capacity:capacity,feed:feed,burst:burst);
        static readonly VehicleGun pintle=new(48,4,
            elevation:38,recoil:.024f,recovery:.09f,machine:FireClass.Heavy,capacity:240,range:MountedRange,feed:Magazine.Size(default,true));
        internal static int HeavyRpm(string build) => For(build).HeavyRpm;
        static VehicleGun Station(int rpm) => new(90,4,rpm:rpm,
            elevation:41,recoil:.029f,recovery:.09f,machine:FireClass.Heavy,capacity:300,range:MountedRange,feed:Magazine.Size(default,true));

        // Each FBX has two bank markers. Tube mouths relative to either marker in
        // metres forward, up and outboard, in the rows used by the model scripts.
        static Vector3[] Tubes(int count,Func<int,Vector3> mouth)
        {
            var tubes=new Vector3[count];
            for (int i=0;i<count;i++) tubes[i]=mouth(i);
            return tubes;
        }

        // One scale for whatever drives or flies.
        internal static float FlightSpeed(Rotorcraft craft) => craft.MaxSpeed*Laws.DriveScale;

        public static readonly IReadOnlyList<VehicleSpec> Field=Array.AsReadOnly(Fleet());
        static VehicleSpec[] Fleet()
        {
            // Running mass in tonnes, including kit. Supply trucks start at kerb weight.
            // Converted and specialist vehicles use the closest documented chassis/load.
            // Representative visual loads and support fractions are in docs/FORMULAS.md.
            float heavy=Laws.MountImpulse(.0483f,820,.016f), chain=Laws.MountImpulse(30);
            float smoothbore=Laws.MountImpulse(125);
            // Estimated body modes, not measured OEM data. CG height and pitch/roll radii of
            // gyration in metres from hull proportions, then unloaded Hz and damping ratio.
            // Carriers on torsion bars pitch near 1 Hz (Cranfield, CORE 40081469 p. 121).
            (float,float,float,bool,bool,float,float,(float,float,float,float,float)) Fit(float tread,float tonnes,
                (float,float,float,float,float) body,float? kerbPayload=null,bool beam=false,float impulse=0,float auxiliary=0) =>
                (tread,tonnes,kerbPayload??0,kerbPayload.HasValue,beam,impulse,auxiliary,body);
            VehicleSpec Helicopter(string model,string name,string engine,Rotorcraft craft,float gauge,string call=null,
                byte caliber=0,VehicleGun gun=null,Laws.Optic optics=null,float skid=0) =>
                new(model,engine,new(name,craft.MaxSpeed*3.6f,craft.Rpm,call:call),Fit(0,craft.MissionKg/1000,default),
                    gun:gun,idle:1,gauge:gauge,durability:Shot.BaseDamage(Weapon.Launcher,false),airframe:craft,skid:skid,
                    optics:optics,caliber:caliber,flight:gun==null ? (byte)0 : (byte)34);

            return new VehicleSpec[]
            {
                new("Tank","EngineTurbine",new("M1A2 SEPv3 Abrams",67.6f,call:"Abrams",power:1119,offRoad:48),
                    Fit(.3175f,69.3f,(1.25f,2.20f,1.27f,.96f,.33f),impulse:Laws.MountImpulse(120)),
                    gun:Cannon(40,8,6*Production.TicksPerSecond,42,18,Production.TicksPerSecond+1,stroke:.279f),gauge:1.49f,
                    pivot:40,moving:23,armor:VehicleArmor.Tank,durability:20,idle:.84f,full:1.14f,
                    smoke:Tubes(6,i=>new(.279f-.111f*i,-.048f+.028f*(i%2),-.033f+.021f*i)),reverseKmh:32,optics:new(3,1,true),
                    caliber:120,floor:-10,deck:(0,140,220,-3),heavyRpm:525),
                // The tube and two spares account for three of the 40 rounds.
                new("RivalTank","EngineTrack",new("T-90M",60,power:843,offRoad:TankDirt),
                    Fit(.29f,51,(1.04f,2.10f,1.19f,1.07f,.33f),impulse:smoothbore),
                    gun:Cannon(36,10,FireClock.CycleTicks((6+8)*.5f),40-3,22-1),gauge:1.395f,pivot:40,moving:23,
                    armor:VehicleArmor.Tank,durability:20,idle:.73f,full:1.08f,smoke:new Vector3[] {
                        new(.001f,-.189f,.021f),
                        new(.0165f,-.087f,-.054f), new(-.0145f,-.087f,.096f),
                        new(.032f,.015f,-.129f), new(.001f,.015f,.021f), new(-.03f,.015f,.171f) },reverseKmh:4.6f,auto:true,
                    optics:new(4,2,true),caliber:125,floor:-6,loading:(3.5f,.75f,.36f,new Vector3(0,2.32f,1.24f),.145f,.16f),
                    flight:24,spares:2,heavyRpm:675),
                new("ChinaTank","EngineTrack",new("ZTZ-99A",80,call:"Type 99",power:1119,offRoad:TankDirt),
                    Fit(.29f,58,(1.15f,2.25f,1.25f,.95f,.34f),impulse:smoothbore),
                    gun:Cannon(38,9,FireClock.CycleTicks((8+10)*.5f),41,22),gauge:1.49f,pivot:40,moving:23,
                    armor:VehicleArmor.Tank,durability:20,idle:.73f,full:1.08f,smoke:Tubes(5,i=>
                        new(.194f-.25f*(i%2)+.056f*(i/2),-.129f+.129f*(i/2),.03f-.03f*(i/2))),reverseKmh:17.3f,auto:true,
                    optics:new(4,2,true),caliber:125,floor:-7,deck:(0,140,220,-4),
                    loading:(3.5f,.75f,.36f,new Vector3(0,2.406f,1.11f),.145f,.16f),heavyRpm:570),
                new("FreeTank","EngineTrack",new("T-62",50,power:433,offRoad:Mathf.Min(TankDirt,35)),
                    Fit(.29f,37.5f,(1.02f,2.02f,1.12f,1.04f,.32f),impulse:Laws.MountImpulse(115)),
                    gun:Cannon(16,16,FireClock.CycleTicks((3+5)*.5f),40,2),gauge:1.32f,pivot:40,moving:23,armor:VehicleArmor.Tank,
                    durability:20,idle:.73f,full:1.08f,reverseKmh:7.3f,optics:new(new Laws.Optic(3.5f,2),800),caliber:115,floor:-6,
                    deck:(0,160,210,0),loading:(2.5f,.24f,.12f,new Vector3(0,2.166f,.877f),.728f,.14f)),
                new("Badger","EngineTrack",new("M1064A3",64,call:"Mortar Track",power:205,offRoad:TrackedCarrierDirt),
                    Fit(.1905f,12.81f,(1.03f,1.53f,1.01f,1.18f,.35f),impulse:Laws.MountImpulse(13.65f,318,.5f,.22f)),default,
                    gauge:1.0795f,pivot:48,moving:26,armor:VehicleArmor.Light,durability:8,stores:69,
                    artillery:true,aft:true,heavyRpm:525),
                new("ChinaBadger","EngineWheels",new("PLL-05",85,call:"Mortar APC",power:239,offRoad:WheeledCarrierDirt),
                    Fit(.178f,16.5f,(1.28f,1.98f,1.04f,1.40f,.38f),impulse:Laws.MountImpulse(13.65f,318,.5f,.33f)),
                    new(1.73f,1.12f,1.22f),armor:VehicleArmor.Light,durability:8,
                    smoke:Tubes(3,i=>new Vector3(-.046f,.119f,-.026f)*(i-1)),artillery:true,slide:(.18f,.45f),heavyRpm:570),
                new("RivalSokol","EngineTrack",new("2S1 Gvozdika",62,call:"Gvozdika",power:224,offRoad:30),
                    Fit(.175f,15.7f,(1.11f,2.20f,1.04f,1.13f,.34f),impulse:Laws.MountImpulse(21.76f,690,4,.55f)),default,
                    gauge:1.25f,pivot:48,moving:26,armor:VehicleArmor.Light,durability:8,artillery:true,
                    slide:(.68f,1)),
                new("Himars","EngineTruck",new("M142 HIMARS",94,call:"HIMARS",power:246,offRoad:TruckDirt),
                    Fit(.1975f,16.28f,(1.44f,2.19f,1.06f,1.40f,.40f),beam:true,impulse:.68f),new(2.44f,2.06f,1.0225f),idle:.73f,
                    full:1.21f,cabHits:7,artillery:true),
                new("RivalTOS1A","EngineTrack",new("TOS-1A",60,call:"TOS",power:626,offRoad:TankDirt),
                    Fit(.29f,44.3f,(1.44f,2.07f,1.27f,1.00f,.36f),impulse:.5f),default,gauge:1.395f,pivot:40,moving:23,
                    armor:VehicleArmor.Light,durability:16,smoke:Tubes(2,i=>new(0,0,i==0 ? -.072f : .072f)),
                    artillery:true),
                new("ChinaSokol","EngineTruck",new("PCL-181",90,call:"Gun Truck",power:298,offRoad:TruckDirt),
                    Fit(.212f,25,(1.49f,2.83f,1.10f,1.52f,.42f),impulse:Laws.MountImpulse(43,565,6,.37f)),
                    new(2.20f,(1.72f+3.27f)*.5f,1.227f),idle:.76f,full:1.21f,crew:6,truckSweep:true,artillery:true,slide:(.68f,1)),
                new("RivalKatyusha","EngineTruck",new("BM-21 Grad",75,call:"Grad",power:134,offRoad:35),
                    Fit(.195f,13.7f,(1.39f,2.25f,1.06f,1.43f,.38f),beam:true,impulse:.16f),new(2.399f,(1.126f+2.526f)*.5f,1f),
                    idle:.76f,full:1.21f,truckSweep:true,artillery:true),
                new("FreeBranik","EnginePetrol",new("HZJ79 with Type 63",124,call:"Rocket Truck",power:98,offRoad:WheeledCarrierDirt),
                    Fit(.104f,3.25f,(.99f,1.49f,.87f,1.36f,.38f),beam:true,impulse:.05f),new(1.59f,1.59f,.7575f),idle:.68f,
                    cabHits:3,artillery:true,aft:true),
                // TADS represents modern attack optics. The Gazelle uses the SA 342M daylight field.
                Helicopter("Apache","AH-64E Apache","EngineHawk",Laws.AH64E,1.016f,"Apache",caliber:30,
                    gun:Autocannon(625,capacity:1200,travel:HelicopterStroke,burst:HelicopterBurst),optics:new(3.5f,1,true)),
                Helicopter("BlackHawk","UH-60M Black Hawk","EngineHawk",Laws.UH60M,1.35382f,"Black Hawk"),
                Helicopter("Ka52","Ka-52","EngineHip",Laws.Ka52,1.335f,caliber:30,
                    gun:Autocannon(330,capacity:460,travel:HelicopterStroke,burst:HelicopterBurst),optics:new(3.5f,1,true)),
                Helicopter("Mi8","Mi-8AMTSh","EngineHip",Laws.Mi8,2.255f,"Mi-8"),
                Helicopter("Z10","Z-10","EngineHawk",Laws.Z10,1.236f,caliber:23,
                    gun:Autocannon(625,travel:HelicopterStroke,burst:HelicopterBurst),optics:new(3.5f,1,true)),
                Helicopter("Z8L","Z-8L","EngineHip",Laws.Z8L,1.998f,"Z-8"),
                Helicopter("Gazelle","SA 342 Gazelle","EngineGazelle",Laws.Gazelle,.981f,"Gazelle",skid:(1.138f+.417f)/2,
                    gun:new(60,0,recoil:0,capacity:0,range:0),optics:new(3.2f)),
                Helicopter("Huey","UH-1H Huey","EngineHuey",Laws.Huey,1.30175f,"Huey",skid:(1.751f+.710f)/2),
                new("IFV","EngineBlower",new("M2A3 Bradley",61,call:"Bradley",power:447,offRoad:TrackedCarrierDirt),
                    Fit(.2667f,29.03f,(1.24f,1.99f,1.17f,1.10f,.36f),impulse:Laws.MountImpulse(25)),default,
                    Autocannon(200,.026f,capacity:900,feed:FireClock.Feed(300,12*60)),idle:.73f,full:1.28f,gauge:1.2192f,pivot:48,
                    26,armor:VehicleArmor.Light,durability:12,
                    smoke:Tubes(4,i=>new(.07f-.057f*i,-.009f,-.101f+.095f*i)),open:36,optics:new(4,5,true),caliber:25,floor:-9,
                    flight:34,spares:5,reload:1064),
                new("RivalIFV","EngineBlower",new("BMP-3",70,power:373,offRoad:45),
                    Fit(.19f,18.7f,(1.05f,2.06f,1.10f,1.12f,.34f),impulse:chain,auxiliary:Laws.MountImpulse(100)),
                    gun:Autocannon(330,.335f,32.5f),idle:.81f,full:1.28f,gauge:1.33f,pivot:48,moving:26,
                    armor:VehicleArmor.Light,durability:12,smoke:Tubes(3,i=>new Vector3(-.083f,0,.083f)*(i-1)),open:24,
                    optics:new(3,2,true),caliber:30,floor:-5,loading:(0f,.65f,.18f,new Vector3(0,2.277f,.223f),.536f,.118f),
                    flight:24,spares:7,reload:532),
                // Two barrels, each averaging the midpoint of 5–8 rounds.
                new("FreeIFV","EngineBlower",new("MT-LB with ZU-23-2",62,call:"MT-LB",power:179,offRoad:30),
                    Fit(.175f,11.7f,(.97f,1.95f,1.04f,1.18f,.33f),impulse:Laws.MountImpulse(23)),
                    gun:Autocannon(2000,.024f,capacity:500,feed:FireClock.Feed(2*50,30),burst:5+8),idle:.81f,full:1.28f,
                    gauge:1.25f,pivot:48,moving:26,armor:VehicleArmor.Light,durability:12,crew:4,seats:6,
                    optics:InfantryKit.Mounted,caliber:23,floor:-10),
                new("ChinaIFV","EngineWheels",new("ZBL-08",100,power:328,offRoad:WheeledCarrierDirt),
                    Fit(.224f,21,(1.31f,2.31f,1.11f,1.35f,.39f),impulse:chain),new(2.57f,(1.05f+2.59f)*.5f,1.22f),
                    Autocannon(330,.335f),idle:.81f,full:1.28f,armor:VehicleArmor.Light,durability:12,
                    smoke:Tubes(6,i=>new(.091f-.069f*(i%3),-.108f+.117f*(i/3),-.106f+.108f*(i%3))),open:20,optics:new(4,5,true),
                    caliber:30,floor:-5,flight:44),
                new("FreeWarden","EnginePetrol",new("HZJ79 with DShK",124,call:"Technical",power:98,offRoad:WheeledCarrierDirt),
                    Fit(.104f,3.2f,(.85f,1.45f,.85f,1.36f,.38f),beam:true,impulse:heavy),new(1.59f,1.59f,.7575f),pintle,idle:.68f,
                    cabHits:3,open:12,optics:InfantryKit.Mounted,deck:(35,0,70,-8)),
                new("FreeSPG9","EnginePetrol",new("HZJ79 with SPG-9",124,call:"SPG-9",power:98,offRoad:WheeledCarrierDirt),
                    Fit(.104f,2.95f,(.83f,1.46f,.84f,1.40f,.37f),beam:true,impulse:Laws.MountImpulse(73,.025f)),
                    new(1.59f,1.59f,.7575f),
                    new VehicleGun(32,24,burst:1,reload:11*Production.TicksPerSecond,capacity:12,range:800/RangeScale),idle:.68f,
                    cabHits:3,optics:InfantryKit.Mounted,caliber:73),
                new("ChinaAFT10","EngineTrack",new("AFT-10",75,call:"Missile APC",power:500,offRoad:TrackedCarrierDirt),
                    Fit(.207f,24,(1.29f,2.15f,1.17f,1.09f,.36f),impulse:.04f),default,
                    new VehicleGun(30,55,recoil:0,burst:1,reload:275,capacity:8,range:MissileCarrierRange),gauge:1.335f,pivot:42,
                    moving:24,armor:VehicleArmor.Light,durability:12,flight:VehicleSpec.CarrierTicksAt150),
                new("AFV","EngineWheels",new("M1224 MaxxPro",105,call:"MaxxPro",power:246,offRoad:TruckDirt),
                    Fit(.1975f,17.17f,(1.51f,1.99f,1.04f,1.47f,.41f),impulse:heavy),new(1.943f,1.943f,1.075f),idle:.76f,
                    armor:VehicleArmor.Light,durability:9,open:32,optics:InfantryKit.Mounted,
                    gun:Station(525)),
                new("RivalAFV","EngineWheels",new("K-53949 Typhoon-K",100,call:"Typhoon",power:261,offRoad:TruckDirt),
                    Fit(.194f,15.7f,(1.39f,1.87f,1.01f,1.45f,.40f),impulse:heavy),new(1.9f,1.9f,1.032f),idle:.72f,
                    armor:VehicleArmor.Light,durability:9,open:24,seats:8,optics:new(InfantryKit.Mounted,1500,thermal:true),
                    floor:-20,gun:Station(675)),
                new("ChinaAFV","EngineWheels",new("CSK181 Mengshi",120,call:"Mengshi",power:149,offRoad:WheeledCarrierDirt),
                    Fit(.176f,8,(1.18f,1.73f,.94f,1.42f,.37f),impulse:heavy),new(2f,2f,.973f),idle:.76f,
                    armor:VehicleArmor.Light,durability:9,open:16,seats:8,optics:InfantryKit.Mounted,gun:Station(570)),
                // They drive to the site on their own wheels. The two JCBs dig over their tail.
                new("Mole","EngineTruck",new("JCB HMEE-I",88.5f,2300,Backhoe,call:"Digger",power:149,offRoad:TruckDirt),
                    Fit(.2225f,14.125f,(1.25f,2.50f,.99f,1.70f,.40f)),new(1.177f,1.884f,.98f),idle:.68f,full:1.12f,
                    bucket:.17f,cabHits:6,half:new(5.07f,1.26f),tail:3.17f),
                new("RivalMole","EngineTruck",new("UMG E195A on KamAZ-43118",90,2000,11.4f*6,call:"Digger",power:221,offRoad:TruckDirt),
                    Fit(.195f,19.6f,(1.60f,2.55f,1.05f,1.50f,.40f)),new(2.895f,(.795f+2.115f)*.5f,1.025f),idle:.71f,full:1.12f,
                    bucket:.8f,cabHits:6,half:new(4.31f,1.29f)),
                new("ChinaMole","EngineTruck",new("SANY SY155W",37,2000,10.7f*6,call:"Digger",power:120,offRoad:TruckDirt),
                    Fit(.254f,13.5f,(1.35f,2.05f,1.05f,1.80f,.45f)),new(1.69f,1.11f,.97f),idle:.68f,full:1.12f,
                    bucket:.58f,cabHits:6,half:new(3.42f,1.27f),extraTyres:4),
                new("FreeMole","EngineTruck",new("JCB 3CX Plus",41.8f,slew:Backhoe,call:"Digger",power:81,offRoad:TruckDirt),
                    Fit(.19f,8.6f,(1.05f,1.75f,.95f,1.90f,.42f)),new(1.06f,1.11f,.955f),idle:.74f,full:1.12f,
                    bucket:.17f,cabHits:6,half:new(2.88f,1.24f),tail:2.47f),
                new("Hauler","EngineTruck",new("M1085A1 Long Cargo",58*1.609344f,2400,call:"Truck",power:246,offRoad:TruckDirt),
                    Fit(.1975f,9.846f,(1.35f,2.56f,.99f,1.86f,.40f),kerbPayload:4.536f,beam:true),
                    new(3.036f,(1.464f+2.927f)*.5f,1.0225f),idle:.72f,full:1.21f,truckSweep:true,tailgate:true),
                new("RivalHauler","EngineTruck",new("Ural-4320-50911-40",85,2100,call:"Truck",power:169,offRoad:Mathf.Min(TruckDirt,40)),
                    Fit(.195f,9.64f,(1.28f,2.69f,1.00f,2.08f,.38f),kerbPayload:10,beam:true),
                    new(3.2805f,(1.2745f+2.6745f)*.5f,1.005f),idle:.67f,full:1.21f,truckSweep:true,tailgate:true,fieldStation:true),
                new("ChinaHauler","EngineTruck",new("Dongfeng EQ2102",90,call:"Truck",power:118,offRoad:TruckDirt),
                    Fit(.159f,6.92f,(1.22f,2.30f,.94f,1.89f,.38f),kerbPayload:Laws.FullLoadTonnes,beam:true),
                    new(2.47f,(1.005f+2.255f)*.5f,.938f),idle:.72f,full:1.21f,truckSweep:true,tailgate:true),
                new("FreeHauler","EngineTruck",new("KamAZ-43118",90,2300,call:"Truck",power:233,offRoad:TruckDirt),
                    Fit(.195f,9.7f,(1.30f,2.49f,.99f,2.14f,.39f),kerbPayload:11.9f,beam:true),
                    new(2.895f,(.795f+2.115f)*.5f,1.025f),idle:.75f,full:1.21f,truckSweep:true,tailgate:true),
                new("Ambulance","EngineTruck",new("M997A3 HMMWV",113,call:"Ambulance",power:142,offRoad:WheeledCarrierDirt),
                    Fit(.15875f,5.49f,(1.21f,1.59f,.94f,1.51f,.39f)),new(1.815f,1.487f,.90932f),idle:.81f,
                    cabHits:4,open:20),
                new("RivalAmbulance","EnginePetrol",new("UAZ-396295",127,call:"Ambulance",power:82.5f,offRoad:WheeledCarrierDirt),
                    Fit(.1125f,2.88f,(.96f,1.26f,.81f,1.49f,.36f),beam:true),new(1.1885f,1.1115f,.7325f),idle:.86f,
                    cabHits:3,open:20),
                new("ChinaAmbulance","EngineTruck",new("CTL-181A Mengshi",120,call:"Ambulance",power:149,offRoad:WheeledCarrierDirt),
                    Fit(.176f,10.5f,(1.37f,2.02f,1.00f,1.43f,.40f)),new(2.6765f,(.9235f+2.1235f)*.5f,.973f),idle:.81f,
                    cabHits:7,open:20),
                new("FreeAmbulance","EngineTruck",new("Toyota Hiace",106,call:"Ambulance",power:80,offRoad:TruckDirt),
                    Fit(.0975f,3.2f,(1.04f,1.55f,.84f,1.46f,.37f),beam:true),new(1.5f,1.61f,.8275f),idle:.81f,
                    cabHits:3,open:24),
                new("Workshop","EngineTruck",new("GAZ-33081 Sadko",85,2400,call:"Workshop",power:86,offRoad:TruckDirt),
                    Fit(.1985f,6.3f,(1.30f,2.10f,.97f,1.70f,.40f)),workshop,idle:.71f),
                new("RivalWorkshop","EnginePetrol",new("GAZ-66 workshop, 66-11 chassis data",90,3200,call:"Workshop",power:88,offRoad:TruckDirt),
                    Fit(.1985f,5.94f,(1.26f,2.11f,.96f,1.74f,.39f)),workshop,idle:.77f),
                new("FreeFieldBus","EngineTruck",new("Vicinity 30 ft B30A",60,call:"Bus",power:164,offRoad:TruckDirt),
                    Fit(.1375f,13.7f,(1.19f,2.71f,1.06f,1.28f,.42f),beam:true),new(2.426f,2.436f,.9525f),idle:.65f,full:1.16f,
                    cabHits:4,open:18,truckSweep:true,extraTyres:2)
            };
        }

        static readonly Dictionary<string,VehicleSpec> models=new(Field.Count,StringComparer.Ordinal);
        static VehicleLibrary()
        {
            foreach (var spec in Field) models.Add(spec.Model,spec);
            foreach (var spec in Field) spec.BindMounts();
        }

        public static VehicleSpec For(string model) => models[model];

        internal static (VehicleSpec union,VehicleSpec frontier,VehicleSpec free,VehicleSpec china) Variants(Profile profile)
        {
            VehicleSpec Resolve(Faction faction) => For(profile.ModelFor(faction));
            return (Resolve(Faction.Union),Resolve(Faction.Frontier),Resolve(Faction.FreeTowns),Resolve(Faction.China));
        }

        public static VehicleSpec For(Profile profile,Faction faction)
        {
            if (profile.Human) return For(profile.ModelFor(faction));
            var variants=profile.Vehicles;
            return faction switch { Faction.Frontier=>variants.frontier, Faction.FreeTowns=>variants.free, Faction.China=>variants.china, Faction.Union=>variants.union };
        }
    }
}
