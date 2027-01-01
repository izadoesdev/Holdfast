using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal const float VehicleLift=.026f;
        readonly List<(Profile model,Faction faction,Preview ghost)> arrivals=new();
        internal int ArrivalCount { get; private set; }
        internal Transform ArrivalBody(int index) => arrivals[index].ghost.Body;

        internal void ClearArrivals()
        {
            while (ArrivalCount>0) ArrivalBody(--ArrivalCount).gameObject.SetActive(false);
        }

        // Preview and assembly models have no live rig to hide wreckage or cargo.
        static bool EmptyChassisPart(string name) =>
            !name.Contains("_Debris") && !name.Contains("_Breach") && !name.Contains("_Freight");

        // Active models occupy the front of the pool. Only grow it for a new
        // peak count of a model, never for a new unit or a different slot order.
        Preview Arrival(int index,Profile model,Faction faction)
        {
            int slot=index;
            while (slot<arrivals.Count && (arrivals[slot].model!=model || arrivals[slot].faction!=faction)) ++slot;
            if (slot==arrivals.Count)
            {
                var ghost=Translucent(model.ModelFor(faction),scenery:false);
                foreach (var r in ghost.Parts)
                    if (!EmptyChassisPart(r.name)) r.enabled=false;
                arrivals.Add((model,faction,ghost));
            }
            var item=arrivals[slot];
            (arrivals[slot],arrivals[index])=(arrivals[index],item);
            if (!item.ghost.Body.gameObject.activeSelf) item.ghost.Body.gameObject.SetActive(true);
            return item.ghost;
        }

        internal void ShowArrivals(FieldGame play)
        {
            var places=play.MovePreview;
            bool grouped=play.Selection.Count>1;
            var front=grouped ? play.MoveFront : play.AimHeading;
            if (play.First==null || front==default || grouped && (play.Rig.Wide || places.Count<2))
            {
                ClearArrivals();
                return;
            }
            int count=0;
            for (int i=0;i<(grouped ? places.Count : 1);i++)
            {
                var place=grouped ? places[i] : null;
                var heading=Quaternion.LookRotation(-(place==null || place.Facing==default ? front : place.Facing).World(0));
                var group=place?.Unit ?? play.First;
                if (group.Stats.Human || place?.Refusal!=null) continue;
                var at=place?.Point ?? game.MoveGoal(play.AimPoint);
                var faction=game.EquipmentFaction(group);
                var ghost=Arrival(count++,group.Stats,faction);
                var map=game.Map;
                if (group.Stats.Helicopter)
                {
                    at=game.Helicopters.FlightGoal(group,at,out var pad);
                    float height=pad!=null ? map.ServiceCover(pad,faction).Top :
                        game.Helicopters.HoverLevel(group,at);
                    ghost.Body.SetPositionAndRotation(at.World(height),heading);
                    Tint(ghost,grouped || game.CanOrder(group));
                    continue;
                }
                if (!ghost.Placement.at.Ground().Equals(at) || !ghost.Placement.turn.Equals(heading) ||
                    ghost.Placement.cuts!=map.GroundVersion)
                {
                    var spec=VehicleLibrary.For(group.Stats,faction);
                    var bed=(spec.Plates?.Support ?? default).Fit(map,at,(heading*Vector3.back).Ground(),true);
                    var point=at.World(bed.Height+VehicleLift);
                    ghost.Placement=(point,heading,map.GroundVersion);
                    ghost.Body.SetPositionAndRotation(point,BedTilt(bed.Slope)*heading);
                }
                Tint(ghost,grouped || game.CanOrder(group) && game.Map.PassableGoal(at,group.Stats.Travel));
            }
            while (ArrivalCount>count) ArrivalBody(--ArrivalCount).gameObject.SetActive(false);
            ArrivalCount=count;
        }

        static Quaternion BedTilt(Vector2 slope) =>
            Quaternion.FromToRotation(Vector3.up,new Vector3(-slope.x,1,-slope.y).normalized);

        Quaternion VehicleTilt(Vector2 at)
        {
            var map=game.Map;
            return BedTilt(.5f*new Vector2(map.Natural(at+Vector2.right)-map.Natural(at+Vector2.left),
                map.Natural(at+Vector2.up)-map.Natural(at+Vector2.down)));
        }

        readonly Dictionary<string,VehicleLayout> chassis=new();
        static readonly Dictionary<string,VehicleLayout> measured=new();

        VehicleLayout Chassis(string asset)
        {
            if (!chassis.TryGetValue(asset,out var layout))
            {
                // The next battle finds a model that stayed loaded without the copy it was measured from.
                if (!measured.TryGetValue(asset,out layout))
                    measured.Add(asset,layout=new VehicleLayout(Prefab(asset).transform,asset));
                chassis.Add(asset,layout);
                ReleaseShapes(asset);
            }
            return layout;
        }

        // All that is measured off a vehicle has been measured.
        void ReleaseShapes(string asset)
        {
            var body=Prefab(asset);
            foreach (var belt in body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) MeshCopy.Release(belt.sharedMesh);
            foreach (var part in body.GetComponentsInChildren<MeshFilter>(true)) MeshCopy.Release(part);
        }

        // Measure the untouched prefab once. Different factions can have
        // different hulls and running gear even when the role is the same.
        internal sealed class VehicleLayout
        {
            public readonly Bounds Hull;
            public readonly (Bounds Box,int Joint)[] Plates;
            public readonly Vector3 Tip;
            public readonly int[] Wheels,Hubs;
            public readonly int ShoesL,ShoesR;
            public readonly float BoomSide, WheelTrack, BladeGrip, BareL, BareR;

            public VehicleLayout(Transform body,string asset)
            {
                var wheels=new List<int>();
                var hubs=new List<int>();
                string boom=asset+"_Boom", padL=asset+"_PadL", padR=asset+"_PadR";
                for (int i=0;i<body.childCount;i++)
                {
                    var joint=body.GetChild(i);
                    string name=joint.name;
                    if (name.Contains("_Wheel")) wheels.Add(i);
                    else if (name.Contains("_Roll")) hubs.Add(i);
                    else if (name.StartsWith(padL,System.StringComparison.Ordinal)) ShoesL++;
                    else if (name.StartsWith(padR,System.StringComparison.Ordinal)) ShoesR++;
                    else if (name==boom) BoomSide=joint.localPosition.x-body.Find(asset+"_Cab").localPosition.x;
                }
                Wheels=wheels.ToArray();
                Hubs=hubs.ToArray();
                if (Wheels.Length>0 || Hubs.Length>0)
                    WheelTrack=Mathf.Abs(body.GetChild(Wheels.Length>0 ? Wheels[0] : Hubs[0]).localPosition.x);
                // The blade mesh includes the narrow spindle that meets the hub at the flap pin.
                var blade=body.Find(asset+"_Blade0");
                if (blade && body.Find(asset+"_Rotor") is Transform hub)
                {
                    var radial=(blade.localPosition-hub.localPosition).normalized;
                    var across=Vector3.Cross(radial,Vector3.up);
                    foreach (var p in blade.GetComponent<MeshFilter>().sharedMesh.vertices)
                        if (Vector3.Dot(p,radial)<=.001f)
                            BladeGrip=Mathf.Max(BladeGrip,2*Mathf.Abs(Vector3.Dot(p,across)));
                }
                var extent=new Bounds(Vector3.zero,Vector3.zero);
                var hull=default(Bounds);
                bool found=false;
                string emitter=asset+"_Emitter";
                foreach (var filter in body.GetComponentsInChildren<MeshFilter>(true))
                {
                    var part=filter.name;
                    var mesh=filter.sharedMesh;
                    if (!mesh || part.Contains("_Debris") || part.Contains("_Breach")) continue;
                    // Only the fixed chassis has the asset's exact name. A
                    // turret, boom or open door must never enlarge its hit face.
                    bool chassis=part==asset;
                    var b=mesh.bounds;
                    // Both detail levels use the same sliding mesh, hinged on the
                    // bore. Its front face is local -Z. A sight on top of the
                    // barrel moves the middle of the outline, never the bore.
                    if (part==emitter) Tip=new Vector3(0,0,b.min.z);
                    var joint=filter.transform;
                    for (int c=0;c<8;c++)
                    {
                        var corner=body.InverseTransformPoint(joint.TransformPoint(b.Corner(c)));
                        extent.Encapsulate(corner);
                        if (!chassis) continue;
                        if (!found) hull.center=corner;
                        hull.Encapsulate(corner);
                        found=true;
                    }
                }
                Hull=found ? hull : extent;
                Plates=BindPlates(body,asset,Wheels);
                foreach (var belt in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (belt.name==asset+"_BeltL_Detail") BareL=TrackRun.Gap(belt,asset+"_Roll0_Detail");
                    else if (belt.name==asset+"_BeltR_Detail") BareR=TrackRun.Gap(belt,asset+"_RollR0_Detail");
                }
            }
        }

        // A cannon, a coax and a roof gun can all fire in the same tick.
        // Freeze each departure once. Only the flash follows the moving tip.
        internal sealed class GunRig
        {
            internal readonly VehicleRig Vehicle;
            internal readonly Transform Ring, Cradle, Emitter;
            internal readonly float Outward;
            readonly Vector3 extended, tip;
            readonly bool aft;
            readonly (int Stamp,Vector3 Point)[] launches=new (int,Vector3)[Shot.RetentionTicks+1];
            internal Vector3 Muzzle => Emitter.TransformPoint(tip);
            internal Vector3 Bore => aft ? Emitter.forward : -Emitter.forward;
            internal float Stroke { get; private set; }
            internal int FiredAt { get; private set; }=-1;

            internal GunRig(VehicleRig vehicle,Transform ring,Transform cradle,Transform emitter,Vector3 tip=default,bool aft=false,
                VehicleGun secondary=null)
            {
                Vehicle=vehicle;
                Outward=Laws.OutwardTime((secondary ?? vehicle.Spec.Gun)?.RecoverySeconds ?? vehicle.Spec.BatterySlide.Recovery);
                Ring=ring;
                Cradle=cradle;
                Emitter=emitter;
                extended=emitter.localPosition;
                this.tip=tip;
                this.aft=aft;
            }

            internal bool HasLaunch(int tick) => tick>=0 && launches[tick%launches.Length].Stamp==tick+1;
            internal Vector3 LaunchAt(int tick) => launches[tick%launches.Length].Point;

            internal void Recoil(int tick,float stroke)
            {
                if (Stroke!=stroke)
                {
                    Stroke=stroke;
                    Emitter.localPosition=extended+Vector3.forward*(aft ? -stroke : stroke);
                }
                RememberLaunch(tick);
                // The twin marker rides on this slide but has its own launch history.
                if (this==Vehicle.Main) Vehicle.Twin?.RememberLaunch(tick);
            }

            internal void RememberLaunch(int tick)
            {
                if (tick<0 || HasLaunch(tick)) return;
                launches[tick%launches.Length]=(tick+1,Muzzle);
                FiredAt=Mathf.Max(FiredAt,tick);
            }
        }

        // Observe the fired barrel only while the hull is visible. The weapon can
        // keep tracking in azimuth while the breech lines up with its loader.
        internal sealed class LoadingCycle
        {
            readonly VehicleSpec spec;
            readonly int auxiliary;
            float held;
            int shot=-1;
            float ejection,observed;
            bool released;
            Vector3 source,velocity;
            Quaternion port;

            internal LoadingCycle(VehicleSpec spec)
            {
                this.spec=spec;
                auxiliary=System.Array.FindIndex(spec.Secondary,s=>s.Id==VehicleMount.Aux);
            }

            internal void Observe(Person driver,float now)
            {
                int fired=driver.FireUntil-Person.FireGestureTicks,ready=driver.NextRound;
                if (auxiliary>=0)
                {
                    if (driver.Stations==null) { Sample(-1,0,now); return; }
                    ref readonly var gun=ref driver.Stations[auxiliary];
                    fired=gun.FiredAt;
                    ready=gun.Ready;
                }
                Sample(fired,ready,now);
            }

            internal void Sample(int fired,int ready,float now)
            {
                observed=now;
                if (shot!=fired)
                {
                    shot=fired;
                    released=false;
                }
                held=0;
                if (shot<0 || ready<=shot || now<shot || now>=ready) return;
                float duration=ready-shot;
                float t=(now-shot)/duration;
                var load=spec.Loading;
                ejection=shot+duration*load.Discharge;
                held=Mathf.SmoothStep(0,1,(t-.02f)/(load.Discharge-.02f))*
                    (1-Mathf.SmoothStep(0,1,(t-load.Lock)/(.92f-load.Lock)));
            }

            internal float Elevation(float sight,bool firing)
            {
                // A simultaneous 30 mm burst takes precedence on the shared cradle.
                if (held==0 || auxiliary>=0 && firing) return sight;
                float stop=spec.Loading.Angle;
                return Mathf.Lerp(sight,spec.Autoloader || auxiliary>=0 ? stop : Mathf.Max(sight,stop),held);
            }

            internal void Eject(FieldView view,VehicleRig rig,float dt)
            {
                if (shot<0 || observed!=view.game.Ticks+view.tickFraction) return;
                float age=(observed-ejection)*Skirmish.Step;
                if (age<0 || age>1.4f) return;
                var load=spec.Loading;
                if (!released)
                {
                    // A camera cut to an already empty breech must not replay the discharge.
                    if (age>dt+.0001f || held==0) return;
                    released=true;
                    port=rig.Turret.rotation;
                    velocity=port*new Vector3(0,3.5f,6.2f);
                    source=rig.Turret.TransformPoint(load.Port-rig.Turret.localPosition)+velocity.normalized*(load.Length*.5f);
                    if (rig.SampleStep>0) velocity+=rig.TravelStep.World(0)/rig.SampleStep;
                }
                var at=source+velocity*age+Vector3.down*(4.905f*age*age);
                if (at.y<=Footing.Surface(view.game.Map,at.Ground())+load.Diameter*.5f) return;
                var turn=port*Quaternion.Euler(-28+540*Mathf.Max(0,age-.19f),0,0);
                view.spentCases.Add((new Pose(at,turn),load.Length,load.Diameter));
            }
        }

        internal sealed class VehicleRig
        {
            public readonly Transform Turret, Cab, Boom, Stick, Bucket, Cargo, Canopy, Gate, LeftDoor, RightDoor;
            internal readonly Transform LeftLid, RightLid;
            internal readonly GunRig Main, Twin;
            internal readonly GunRig[] Cells;
            internal readonly float CellDepth;
            internal readonly Transform Backblast;
            readonly Vector3 sightHome;
            float mastRise;
            internal readonly GunRig[] Secondary=System.Array.Empty<GunRig>();
            public Transform Cradle => Main?.Cradle;
            public Transform Emitter => Main?.Emitter;
            public readonly Transform SmokeL, SmokeR, Sight;
            readonly Transform step, bow, mast;
            internal readonly Transform WhipL,WhipR;
            internal readonly Transform CabDoorL, CabDoorR, SideDoorL, SideDoorR;
            internal readonly Transform Slider;
            readonly Vector3 sliderHome;
            readonly Transform frontHatch, rearHatch;
            internal readonly Transform BenchL, BenchR;
            internal readonly float BenchHeight;
            readonly Vector3[] passengerSeats=System.Array.Empty<Vector3>();
            internal readonly CrewPost[] Posts=System.Array.Empty<CrewPost>();
            internal readonly Berth[] Berths;
            // Cab occupants and exposed gun crews can be lost independently.
            internal bool Manned { get; private set; }=true;
            internal readonly Transform DistantGear;
            readonly Aerial mastSway;
            readonly Aerial[] whips;
            float mastFold, lidTravel, benchFold, serviceTravel;
            // All cases, and the one row that leaves room for the legs of seated men.
            readonly Mesh stack, row;
            readonly Vector3 bowTravel, boomPivot, stickPivot, bucketPivot;
            internal readonly Vector3 CabPivot;
            // What the driver of an excavator turns with: his cab, or on a backhoe loader the seat alone.
            internal readonly Transform Swivel;
            public readonly Vector3 TailLight, LoadingLight, RoofLight;
            public float Elevation;
            // The barrel over the horizon, and how fast it rises, in degrees. The hull pitches under it.
            public float Lay, Lifting;
            internal Quaternion ChassisRotation;
            internal readonly RotorRig Rotor;
            public readonly Transform TrackFrame, Debris, Breach;
            internal readonly Pose Pipe; // where the exhaust comes out, as seen from Breach
            public Transform Thrown, Ring, Hatch, Vent;
            public Pose Rest;
            public Transform LooseGun;
            public Pose GunHome, GunRest;
            public Vector3 ReleaseVelocity;
            public bool Burns => Ring != null;
            public readonly Transform[] Wheels, Hubs;
            public readonly TrackRun BeltL, BeltR, LeftRun, RightRun;
            internal TrackRun LooseRun { get; private set; }
            internal int Flat { get; private set; }=-1;
            Vector3 roundScale;
            internal float RimDrop => Mathf.Min(Radius*.29f,WheelBed.TyreStroke);
            internal float RollingRadius(int i) => i==Flat ? Radius-RimDrop : Radius;
            public struct Tyre
            {
                public float Lock, Spin, Travel;
                public Vector3 Contact, Run;
            }
            internal readonly (int Left,int Right)[] Beams=System.Array.Empty<(int,int)>();
            public readonly Vector3[] Axles;
            public readonly float[] Travel;
            public readonly Tyre[] Tyres;
            public readonly WheelBed Support;
            public readonly float RearCentre, PrintWidth;
            public readonly float PitchGain, RollGain, RideRate, Damping, Stroke;
            readonly Ram liftRam, reachRam, curlRam;
            readonly bool lifted;
            readonly Transform teeth, cabLight;
            readonly float boomLength, stickLength, restBend, foldedReach, toothRadius, teethDown;
            public readonly float Radius, Track, Pitch, Front, Rear;
            public readonly Bounds Hull;
            public readonly Transform Body;
            public readonly (Bounds Box,Transform Part)[] Plates;
            public Transform ContactPart;
            public int ContactTick=-1;
            public Vector3 ContactMark, ContactFace;
            public Vector3 ContactPoint => ContactPart.TransformPoint(ContactMark);
            public float ContactSize;
            public float Steering, Sway, Pitching, Speed;
            public int BedRevision=-1;
            public bool Backing;
            public float ForwardSpeed => Backing ? -Speed : Speed;
            public float Brake, YawRate, Load, Heave, LastPhase, Spill, DigCycle;
            public Vector3 RideVelocity, Bed;
            internal Vector2 Skid;
            // How steeply the road under its wheels rises, along the map's two axes.
            internal Vector2 Grade;
            internal float SkidTime, SkidAge;
            // Rounds that struck the hull since its last frame: kN s along the flight, and where.
            internal readonly List<(Vector3 Push,Vector3 At)> Struck=new();
            // The wheel or roller whose spring the loss broke.
            internal int Broken=-1;
            // Drivers keep this far from the outline of a wreck, in metres.
            internal const float WreckRoom=.3f;
            // Whether the springs and the slide have come to rest.
            internal bool AtRest;
            internal Vector3 Slack,SlackRate;
            public float SampleStep;
            public float Shown=1; // The opacity of the hull, for the fire and the smoke on it.
            // Metres each side has rolled since it last raised dust.
            public Vector2 Dusted;
            public Vector2 TravelStep, FacingStep, PrintAt, PrintAcross;
            public bool Rolling => TravelStep.sqrMagnitude>0 || FacingStep.sqrMagnitude>0;
            public Vector2 PatchStep(float x,float z) => TravelStep+Vector2.Perpendicular(FacingStep)*x-FacingStep*z;
            public readonly FieldEffects.ExhaustPath Exhaust=new();
            // Negative and positive local X respectively. The model faces -Z.
            public Vector2 Roll, EndRoll, Run;
            public bool TracksDirty;
            internal bool? DetailedTracks;
            internal double TrackDeadline;
            internal int RestoreTracksAt;
            const float deployRate=1.3f, coverRate=1.72f;
            public float Stopped, Work, Yaw, Swing, Cover, CargoBlend;
            enum ArmPose { Stowed, Pad, Trench, Salvage }
            internal Vector3? SalvagePoint;
            ArmPose armPose;
            float stroke;
            bool freightAboard;
            readonly MeshFilter freight;
            public bool Latched, FreightChanged;
            public FreightLift Lift;
            public FieldEffects.TumblingPiece[] Fragments;
            internal FieldEffects.TornGun? GunWay;
            internal FieldEffects.Toss? TurretWay;
            internal Vector3[] Corners;
            public int WreckTick=-1, ImpactTick=-1, InterceptTick=-1, ShotTick=-1, AuxiliaryTick=-1;
            // Its turret goes up with the ammunition. Known from the hit, before the model of the remains is in.
            public bool DiscoveredWreck, Loose;
            // It came down harder than its landing gear stands.
            public bool Bellied, Rolled;
            // And the seconds from its first touch until all of it was down.
            public float Lands;
            // How much of its soot is still to come, and below nothing how much has burnt off again: -1 on remains that burnt out long ago.
            public float Unburnt;
            // Its fire started small and spreads, where others burst.
            public bool Slow;
            // Metres the wreck comes down by the time its tyres are gone, and the seconds that takes.
            public float Slump, BareDrop;
            public int Stripped;
            public Transform RunningGear, WreckCargo;
            public bool Settled;
            // The damage its paint shows, live or stopped.
            public float Worn;
            public Transform Wreck;
            internal WreckLid[] Lids=System.Array.Empty<WreckLid>();

            public readonly VehicleSpec Spec;
            internal readonly int CrewSize;
            internal readonly VehicleModel Model;
            public readonly BatteryRig Battery;
            internal readonly LoadingCycle Loader;

            public VehicleRig(Transform body,Profile unit,Faction equipment,VehicleLayout layout=null)
            {
                Body=body;
                string asset=unit.ModelFor(equipment);
                layout??=new VehicleLayout(body,asset);
                Hull=layout.Hull;
                Spec=VehicleLibrary.For(unit,equipment);
                CrewSize=unit.PersonnelFor(equipment);
                Model=VehicleModel.For(asset);
                Berths=System.Array.ConvertAll(System.Array.FindAll(Spec.OpenSeats,place => place.Passenger),place => new Berth(place));
                if (Spec.Loading.Length>0) Loader=new LoadingCycle(Spec);
                if (Profile.Battery(unit.Family)) Battery=new BatteryRig(this,unit.Family);
                Plates=System.Array.ConvertAll(layout.Plates,plate => (plate.Box,plate.Joint<0 ? body : body.GetChild(plate.Joint)));
                // Resolve sibling indices on the clone before reparenting.
                Transform[] Bind(int[] indices) => System.Array.ConvertAll(indices,body.GetChild);
                Wheels=unit.Helicopter ? System.Array.Empty<Transform>() : Bind(layout.Wheels);
                Hubs=Bind(layout.Hubs);
                // Mirrored lens centres are authored on one side of the model.
                if (unit.Family==Role.Ambulance)
                    RoofLight=body.Find(asset+"_RoofLight").localPosition;
                if (unit.Family!=Role.Mole && !Profile.Retired(unit.Family))
                {
                    TailLight=body.Find(asset+"_TailLight").localPosition;
                    var loading=body.Find(asset+"_LoadingLight");
                    LoadingLight=loading ? loading.localPosition : TailLight;
                }
                PrintWidth=Spec.Ride.Tread;
                Axles=new Vector3[Wheels.Length>0 ? Wheels.Length : Hubs.Length];
                Travel=new float[Axles.Length];
                if (Wheels.Length>0)
                {
                    Tyres=new Tyre[Wheels.Length];
                    for (int i=0;i<Wheels.Length;i++) Axles[i]=Wheels[i].localPosition;
                    Radius=Axles[0].y;
                    Track=layout.WheelTrack;
                }
                else if (Hubs.Length>0)
                {
                    // Reuse the empty spec marker after reading its dimensions.
                    // Keep the distant mesh separate from the detailed renderers.
                    TrackFrame=body.Find(asset+"_TrackSpec");
                    var dimensions=TrackFrame.localPosition;
                    TrackFrame.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                    DistantGear=body.Find(asset+"_Running_LOD1");
                    Pitch=Mathf.Abs(dimensions.x);
                    Radius=dimensions.y;
                    for (int i=0;i<Hubs.Length;i++) Axles[i]=Hubs[i].localPosition;
                    Track=Mathf.Abs(Axles[0].x);
                    // Hits use the file's L/R markers. Travel uses the sign of local X after import.
                    BeltL=new TrackRun(TrackFrame,asset,"L",Hubs.Length/2,layout.ShoesL+1,Pitch,dimensions.z,layout.BareL);
                    BeltR=new TrackRun(TrackFrame,asset,"R",Hubs.Length/2,layout.ShoesR+1,Pitch,dimensions.z,layout.BareR);
                    (LeftRun,RightRun)=BeltL.Belt.localPosition.x<0 ? (BeltL,BeltR) : (BeltR,BeltL);
                }
                if (Axles.Length>0)
                {
                    int fixedWheels=0;
                    foreach (var axle in Axles)
                    {
                        Front=Mathf.Min(Front,axle.z);
                        Rear=Mathf.Max(Rear,axle.z);
                        if (axle.z>=0) { RearCentre+=axle.z; fixedWheels++; }
                    }
                    if (fixedWheels>0) RearCentre/=fixedWheels;
                    if (Spec.Ride.Beam)
                    {
                        // FBX sibling order varies. Match the two ends of each fixed axle by station.
                        var beams=new List<(int,int)>();
                        for (int i=0;i<Axles.Length;i++)
                            if (Axles[i].z>=0 && Axles[i].x<0)
                                for (int j=0;j<Axles.Length;j++)
                                    if (Axles[j].x>0 && Mathf.Abs(Axles[i].z-Axles[j].z)<.001f)
                                        beams.Add((i,j));
                        Beams=beams.ToArray();
                    }
                    Stroke=LeftRun?.Stroke ?? WheelBed.TyreStroke;
                    Support=Beams.Length>1 ? new WheelBed(Axles,PrintWidth,equalizer:RearCentre) :
                        Spec.Plates?.Support ?? new WheelBed(Axles,PrintWidth,Stroke);
                    // Torque m*a*h over rotational inertia m*k². The same gain
                    // turns a change in velocity at impact into angular velocity.
                    var mode=Spec.Ride.Body;
                    float omega=2*Mathf.PI*mode.Hertz;
                    Damping=omega*mode.Damping;
                    RideRate=omega*Mathf.Sqrt(1-mode.Damping*mode.Damping);
                    PitchGain=Mathf.Rad2Deg*mode.Height/(mode.PitchRadius*mode.PitchRadius);
                    RollGain=Mathf.Rad2Deg*mode.Height/(mode.RollRadius*mode.RollRadius);
                }

                Transform Part(string suffix,Transform parent=null)
                {
                    var joint=body.Find(asset+"_"+suffix);
                    if (!joint) return null;
                    if (parent) joint.SetParent(parent,true);
                    var detail=body.Find(asset+"_"+suffix+"_Detail");
                    if (detail) detail.SetParent(joint,true);
                    var glass=body.Find(asset+"_"+suffix+"_Glass");
                    if (glass) glass.SetParent(joint,true);
                    return joint;
                }

                if (unit.Helicopter) Rotor=new RotorRig(body,asset,Spec,layout.BladeGrip);
                Turret=Part("Turret");
                if (Turret && Turret.Find(asset+"_Turret_Detail") is Transform radio)
                {
                    WhipL=radio.Find("WhipL");
                    WhipR=radio.Find("WhipR");
                }
                if (Battery==null)
                {
                    Cargo=Part("Freight");
                    Canopy=Part("Canopy");
                    bow=Part("Bow_Detail");
                    if (bow) bowTravel=bow.localPosition-Canopy.localPosition;
                }
                var cradle=Turret ? Part("Cradle",Turret) : null;
                if (Turret)
                {
                    Main=new GunRig(this,Turret,cradle,Part("Emitter",cradle),
                        Battery==null && !Model.AtEmitter ? layout.Tip : default,Battery?.Aft==true);
                    var twin=Part("TwinEmitter",Emitter);
                    if (twin) Twin=new GunRig(this,Turret,cradle,twin);
                }
                if (Spec.Secondary.Length>0)
                {
                    Secondary=new GunRig[Spec.Secondary.Length];
                    for (int i=0;i<Secondary.Length;i++)
                    {
                        ref readonly var gun=ref Spec.Secondary[i];
                        if (gun.Id!=gun.Exit) continue; // A gun-launched missile uses the existing barrel.
                        var (yaw,hinge,tip)=VehiclePlates.StationJoints(gun);
                        var ring=yaw==null ? gun.OnHull ? body : Turret : Part(yaw,gun.OnHull ? body : Turret);
                        var pitch=hinge==null ? gun.OnHull ? body : cradle : Part(hinge,ring);
                        var muzzle=Part(tip,pitch);
                        if (!ring || !pitch || !muzzle)
                            throw new System.InvalidOperationException(asset+" missing joints for "+gun.Id);
                        Secondary[i]=new GunRig(this,ring,pitch,muzzle,secondary:gun.Gun);
                    }
                }
                if (Turret)
                {
                    if (lifted=body.Find(asset+"_LiftRam_Detail"))
                        liftRam=Hydraulic("Lift",Turret,cradle);
                    Backblast=Part("Backblast",Emitter);
                    var banks=Model.SmokeOnHull ? body : Turret;
                    SmokeL=Part("SmokeL",banks);
                    SmokeR=Part("SmokeR",banks);
                    Sight=Part("Sight",Model.SightOnCradle ? cradle : Turret);
                    if (Model.Cells>0)
                    {
                        CellDepth=Emitter.GetComponent<MeshFilter>().sharedMesh.bounds.max.z;
                        Cells=new GunRig[Model.Cells];
                        for (int i=0;i<Cells.Length;i++)
                            Cells[i]=new GunRig(this,Turret,cradle,Part("Tube"+i.ToString("00"),Emitter));
                        sightHome=Sight.localPosition;
                        Elevation=Model.TravelPitch;
                        cradle.localRotation=Quaternion.Euler(Elevation,0,0);
                    }
                    var open=Spec.OpenStation<0 ? null : Secondary[Spec.OpenStation];
                    // A gun that goes all the way round takes the lid of its hatch along.
                    var ring=open!=null && Spec.Secondary[Spec.OpenStation].HalfArc==180 ? open.Ring : Turret;
                    string exposed=open==null ? null : Spec.OpenSeats[0].Joint;
                    Transform lid=null;
                    foreach (string man in new[]{"Commander","Loader","Gunner"})
                    {
                        bool his="Seat"+man==exposed;
                        var cover=Part(man+"Hatch",his ? ring : Turret);
                        if (his) lid=cover;
                    }
                    var served=open ?? Main;
                    Posts=new CrewPost[Model.Grips.Length];
                    // The plates say how far his shoulders are from the gun.
                    if (Posts.Length>0) Spec.LoadPlates();
                    for (int i=0;i<Posts.Length;i++)
                    {
                        ref readonly var place=ref Spec.OpenSeats[i];
                        Posts[i]=new CrewPost(place,served,Part(place.Joint,served.Ring.parent==body ? served.Ring : Turret),Model.Grips[i],lid);
                    }
                }
                Cab=Part("Cab");
                Boom=Part("Boom",Cab);
                Stick=Part("Stick",Boom);
                Bucket=Part("Bucket",Stick);
                if (Bucket)
                {
                    Debug.Assert(Cab.parent==Body);
                    Swivel=Spec.DigsAft ? body.Find(asset+"_Swivel_Detail") : Cab;
                    Part("SeatDriver",Swivel);
                    cabLight=Part("CabLight",Spec.DigsAft ? null : Cab);
                    teeth=Part("Teeth",Bucket);
                    CabPivot=Cab.localPosition;
                    boomPivot=Ahead(Boom.localPosition);
                    stickPivot=Ahead(Stick.localPosition);
                    bucketPivot=Ahead(Bucket.localPosition);
                    liftRam=Hydraulic("Lift",Cab,Boom);
                    reachRam=Hydraulic("Reach",Boom,Stick);
                    curlRam=Hydraulic("Curl",Stick,Bucket);
                    Arm(0,0,0,0,1);
                    boomLength=stickPivot.magnitude;
                    stickLength=bucketPivot.magnitude;
                    restBend=Vector3.Angle(stickPivot,bucketPivot);
                    foldedReach=(stickPivot+bucketPivot).magnitude;
                    toothRadius=teeth.localPosition.magnitude;
                    // On the road the cutting edge can be folded back up
                    // against the stick. Measure down from each actual socket.
                    teethDown=Vector3.SignedAngle(Ahead(teeth.localPosition),Vector3.down,Vector3.right);
                }
                Ram Hydraulic(string name,Transform baseLink,Transform movingLink) =>
                    new(Part(name+"Ram_Detail",baseLink),Part(name+"Rod_Detail",movingLink));
                Gate=Part("Gate");
                mast=Part("Mast");
                if (mast) mastSway=new Aerial(null,0,4.5f);
                var shafts=new List<Aerial>();
                if (WhipL) shafts.Add(new Aerial(WhipL,.0105f,3.8f));
                if (WhipR) shafts.Add(new Aerial(WhipR,.012f,4.6f));
                whips=shafts.ToArray();
                if (!unit.Helicopter)
                {
                    LeftDoor=Part("DoorL");
                    RightDoor=Part("DoorR");
                }
                CabDoorL=Part("CabDoorL");
                CabDoorR=Part("CabDoorR");
                SideDoorL=Part("SideDoorL");
                SideDoorR=Part("SideDoorR");
                Slider=Part("Slider");
                if (Slider) sliderHome=Slider.localPosition;
                frontHatch=Part("Hatch0");
                rearHatch=Part("Hatch1");
                BenchL=Part("BenchL");
                BenchR=Part("BenchR");
                if (BenchL || unit.Helicopter && unit.Seats>0)
                {
                    passengerSeats=new Vector3[unit.SeatsFor(equipment)];
                    for (int i=0;i<passengerSeats.Length;i++)
                        passengerSeats[i]=Part("SeatPassenger"+i).localPosition;
                    if (unit.Helicopter)
                    {
                        var sill=Part("DoorL").localPosition;
                        // The Huey's front row has its back against the cockpit bulkhead.
                        Berths=System.Array.ConvertAll(passengerSeats,p=>
                            new Berth(p,sill,Spec.Build=="Huey" && p.z==passengerSeats[0].z));
                    }
                    // The tailgate hinge is at deck level even when the gate swings out.
                    if (Gate && passengerSeats.Length>0) BenchHeight=passengerSeats[0].y-Gate.localPosition.y;
                }
                if (Cargo && BenchL)
                {
                    freight=Cargo.GetComponent<MeshFilter>();
                    stack=freight.sharedMesh;
                    var spare=Part("FreightRow");
                    row=spare.GetComponent<MeshFilter>().sharedMesh;
                    spare.gameObject.SetActive(false);
                }
                LeftLid=Part("RoofDoorL");
                RightLid=Part("RoofDoorR");
                Battery?.Bind();
                step=Part("Step_Detail");
                Debris=Part("Debris");
                Breach=Part("Breach",Cab);
                Pipe=FieldEffects.Pipe(Spec.Build,Hull,body,Breach);
                Debris.gameObject.SetActive(false);
                Breach.gameObject.SetActive(false);
            }

            internal bool TryPassengerSeat(int index,out Vector3 hips,out Quaternion orientation)
            {
                if ((uint)index>=(uint)passengerSeats.Length)
                {
                    hips=default;
                    orientation=Quaternion.identity;
                    return false;
                }
                // The marker is on the deployed seat. The pelvis sits above it, facing the aisle. Round a gun they sit on the
                // side wall instead and look out.
                bool rail=Berths.Length>0 && Rotor==null;
                var seat=rail ? Berths[index].Hips : passengerSeats[index]+Vector3.up*.10f;
                hips=Body.TransformPoint(seat);
                orientation=Body.rotation*(Rotor!=null ? Turn.Yaw(Berths[index].Facing) : Quaternion.Euler(0,seat.x>0==rail ? 90 : -90,0));
                return true;
            }

            // Without a driver to ask, the gun and its covers stay as they were. The sample knows about the wheels.
            internal void Observe(in Motion pose,Person driver,float now,bool own)
            {
                if (driver!=null || pose.Dead) Battery?.Observe(driver,now,own);
                if (driver!=null) Loader?.Observe(driver,now);
                if (driver!=null || pose.Dead || pose.Health==Condition.Unable)
                {
                    Manned=driver!=null && driver.Mobile && !driver.CrewLost && pose.Drive!=HullPart.Cab;
                    // On open gun trucks the driver can leave his cab to work the gun.
                    if (Manned && Posts.Length!=0) Manned=driver.Crew.Occupant(0)>=0;
                    foreach (var post in Posts) post.Observe(pose,driver,now);
                    for (int i=0;i<Berths.Length;i++) Berths[i].Observe(driver?.Bench?[i]);
                }
                if (LeftRun!=null)
                {
                    var loose=pose.Drive switch { HullPart.LeftTrack=>BeltL, HullPart.RightTrack=>BeltR, _=>null };
                    if (loose!=null && driver!=null && loose.TakeUp(pose.Aid,now))
                    {
                        BedRevision=-1;
                        TracksDirty=true;
                    }
                    if (loose==LooseRun) return;
                    LooseRun?.Refit();
                    LooseRun=loose;
                    loose?.Throw();
                    // The hit that cut the track took the spring of the roller beside it.
                    if (!pose.Dead) Broken=loose==null ? -1 :
                        Nearest(new Vector2(loose==LeftRun ? -Track : Track,StruckAt(pose,pose.ImpactDirection).y));
                    BedRevision=-1;
                    TracksDirty=true;
                    return;
                }
                if (Wheels.Length==0 || pose.Disabled==(Flat>=0)) return;
                // ImpactDirection points into the hull. A late sighting has no decal.
                int wheel=VehicleCrew.WheelIndex(pose.Drive);
                SetFlat(pose.Disabled,pose.Disabled && wheel<0 ? StruckAt(pose,pose.ImpactDirection) : default,wheel);
            }

            internal void SetFlat(bool disabled,Vector2 impact,int wheel=-1)
            {
                // Latch the first failed corner through later hits and towing.
                if (Flat>=0) Wheels[Flat].localScale=roundScale;
                Flat=-1;
                BedRevision=-1;
                if (!disabled) return;
                Flat=wheel>=0 ? wheel : Nearest(impact);
                if (Flat<0) return;
                roundScale=Wheels[Flat].localScale;
                var scale=roundScale;
                scale.y*=RollingRadius(Flat)/Radius;
                Wheels[Flat].localScale=scale;
            }

            internal Transform PlateFrame(Transform joint) =>
                joint!=Cargo ? joint : Cargo.gameObject.activeSelf ? Body : null;

            float MassRatio => Spec.Mass(Load)/Spec.Ride.Tonnes;

            internal Vector3 Lean(float acceleration,float lateral)
            {
                // Steady deflection at the loaded natural frequency.
                float compliance=MassRatio/(RideRate*RideRate+Damping*Damping);
                float fraction=Load/Laws.FullLoadTonnes;
                return new Vector3(acceleration*PitchGain*compliance+.39f*fraction,
                    lateral*RollGain*compliance,-.047f*fraction);
            }

            // What pushes the men on it, in m/s² to its left and to its rear, read back from how far it leans on its springs.
            internal Vector2 Push
            {
                get
                {
                    // A helicopter hangs from its rotor and has no springs. However it banks, it presses them into their seats.
                    if (Rotor!=null) return default;
                    var still=Lean(0,0);
                    var one=Lean(1,1)-still;
                    return new((Bed.y-Sway)/one.y,(Pitching-Bed.x-still.x)/one.x);
                }
            }

            internal void Settle(ref Vector3 error,ref Vector3 velocity,float dt)
            {
                float rate=Load>0 ? 1/Mathf.Sqrt(MassRatio) : 1;
                Spring(ref error,ref velocity,dt,RideRate*rate,Damping*rate);
            }

            // kN s at full load, by eye, for a warhead or a blast. A round of a gun brings its own (Laws.Momentum).
            internal const float HitImpulse=40;
            // Shares of it. A small charge is a drone, a mortar bomb or an interceptor. Only the heavy ones carry a pressure wave.
            internal const float MissileLoad=.5f, SmallLoad=.3f, HeavyLoad=1.5f;
            internal static float Share(BlastCharge charge) => charge.Shock>0 ? HeavyLoad : SmallLoad;

            internal Vector3 RecoilResponse(GunRig gun,Vector3 direction,float impulse,float time,float grip,out Vector3 velocity)
            {
                var body=Spec.Ride.Body;
                var cradle=Body.InverseTransformPoint(gun.Cradle.position);
                var change=direction*(-impulse/(Spec.Ride.Tonnes*MassRatio));
                foreach (var whip in whips) whip.Fire(change);
                velocity=Laws.RecoilVelocity(change,cradle,body.Height,body.PitchRadius,body.RollRadius,
                    grip,gun.Outward,out var slip);
                Slide(slip,grip,gun.Outward,float.PositiveInfinity,time);
                var shift=Vector3.zero;
                Settle(ref shift,ref velocity,time);
                return shift;
            }

            // Tyres and tracks hold with the brakes set. What they can't hold slides until friction has stopped it.
            internal void Slide(Vector3 slip,float grip,float outward,float room,float since=0)
            {
                float speed=slip.magnitude;
                // A wreck slides once.
                if (speed==0 || grip<=0 || WreckTick>=0 && SkidTime>0) return;
                // Average slip speed is half the peak through acceleration and braking.
                float way=Mathf.Min(room,.5f*speed*(outward+speed/(grip*Shell.Gravity)));
                SkidTime=2*way/speed;
                Skid=slip.Ground()*(way/speed);
                SkidAge=since;
            }

            // Whatever hits the hull comes in here: kN s and the point it acts on, both in the world.
            internal void Strike(Vector3 push,Vector3 at)
            {
                if (push==Vector3.zero || Rotor!=null) return;
                Struck.Add((push,at));
                Settled=false;
            }

            internal void Strike(in Shot shot,Vector3 along)
            {
                if (shot.Weapon==Weapon.Launcher) Burst(along,MissileLoad,shot.Impact);
                else Strike(along*Laws.Momentum(shot.Caliber,shot.BlastRound,
                    Laws.Kilometres(shot.Weapon,Vector3.Distance(shot.Muzzle,shot.Impact))),shot.Impact);
            }

            // A charge that goes off on the hull or beside it. Its pressure fades to nothing at the rim of its core.
            internal void Strike(BlastCharge charge,Vector3 at)
            {
                var from=Body.InverseTransformPoint(at);
                var skin=Hull.ClosestPoint(from);
                float load=Share(charge)*(1-Vector3.Distance(from,skin)/charge.Core);
                if (load>0) Burst(Body.TransformDirection((Hull.center-from).normalized),load,Body.TransformPoint(skin));
            }

            internal void Burst(Vector3 away,float load,Vector3 at)
            {
                StrikeAerials(Body.InverseTransformDirection(-away),load);
                Strike(away*(HitImpulse*load),at);
            }

            // A push in kN s at a point of the hull, both in the world. Stopped in the plate, all of it goes into the hull.
            internal Vector3 Shove(Vector3 push,Vector3 at,float grip,float room)
            {
                var body=Spec.Ride.Body;
                var change=Body.InverseTransformDirection(push)/(Spec.Ride.Tonnes*MassRatio);
                foreach (var whip in whips) whip.Fire(change);
                var turn=Laws.RecoilVelocity(change,Body.InverseTransformPoint(at),body.Height,body.PitchRadius,body.RollRadius,
                    grip,Laws.BraceTime(body.Hertz),out var slip);
                Slide(slip,grip,0,room);
                return turn;
            }

            // Metres that wheel or roller sinks without its spring, down to the stop.
            float Sunk => Mathf.Min(Stroke,Laws.SpringTravel(Spec.Ride.Body.Hertz));

            internal (float Height,Vector2 Slope) Bedding(Battlefield map,Vector2 at,Vector2 facing) =>
                Support.Fit(map,at,facing,true,Sinking(stackalloc float[Axles.Length]));

            // How far each wheel or roller stands lower than on a sound tyre, spring or track.
            System.Span<float> Sinking(System.Span<float> sunk)
            {
                sunk.Clear();
                if (LooseRun!=null)
                    for (int i=0;i<sunk.Length;i++)
                        if (Axles[i].x<0==(LooseRun==LeftRun)) sunk[i]=LooseRun.Bare;
                if (Flat>=0) sunk[Flat]=RimDrop;
                else if (Broken>=0) sunk[Broken]+=Sunk;
                return sunk;
            }

            internal int Nearest(Vector2 point) => Support.Nearest(point);

            // Where it was hit, from the mark on the hull or else from the side the blow came from.
            internal Vector2 StruckAt(in Motion pose,Vector2 incoming) =>
                ContactPart && ContactTick==pose.DamageTick ? Body.InverseTransformPoint(ContactPoint).Ground() :
                    new Vector2(-Vector2.Dot(incoming,Vector2.Perpendicular(pose.Facing)),
                        Vector2.Dot(incoming,pose.Facing))*Hull.extents.magnitude;

            internal void SeatBeam(int left,int right,Quaternion chassis,Vector3 origin)
            {
                // Keep the axle rigid while its ends ride different heights.
                // Both wheels lean with it and retain their separate road speeds.
                float span=Axles[right].x-Axles[left].x;
                float rise=(Tyres[right].Travel-Tyres[left].Travel)/span;
                float across=Mathf.Sqrt(1-rise*rise);
                float half=Mathf.Sqrt(.5f*(1+across));
                var tilt=new Quaternion(0,0,rise/(2*half),half);
                var axle=chassis*(tilt*Vector3.right);
                Place(left);
                Place(right);

                void Place(int i)
                {
                    ref var tyre=ref Tyres[i];
                    var hub=Axles[i];
                    hub.x*=across;
                    float radius=RollingRadius(i);
                    hub.y+=tyre.Travel+radius*(across-1);
                    tyre.Contact=origin+chassis*hub+Vector3.Cross(axle,tyre.Run).normalized*radius;
                    Wheels[i].SetLocalPositionAndRotation(hub,i==Flat ? tilt : tilt*Quaternion.Euler(tyre.Spin,0,0));
                }
            }

            // The springs end at their stops. Past those a blow can't press the
            // hull down onto its own wheels or push a track through the fender.
            internal float Stop(Vector3 offset)
            {
                // A track also reaches ahead of the last roller and out to the edge of its shoes.
                var (end,side)=LeftRun!=null ? (Radius,PrintWidth) : (0,0);
                float travel=Mathf.Abs(offset.z)+Mathf.Deg2Rad*(Mathf.Abs(offset.x)*(Mathf.Max(Rear,-Front)+end)+
                    Mathf.Abs(offset.y)*(Track+side));
                return travel>Stroke ? Stroke/travel : 1;
            }

            internal void AlignLauncher()
            {
                if (lifted) liftRam.Align();
            }

            internal void RaiseSight(bool deployed,bool placed,float dt)
            {
                float target=deployed ? 1.164f : 0;
                if (mastRise==target) return;
                mastRise=placed ? Mathf.MoveTowards(mastRise,target,dt*1.2f) : target;
                Sight.localPosition=sightHome+Vector3.up*mastRise;
            }

            internal GunRig Station(VehicleMount id,int tube=-1)
            {
                if (Cells!=null && id==VehicleMount.Main)
                    return (uint)tube<(uint)Cells.Length ? Cells[tube] : null;
                if (id==VehicleMount.Main) return Main;
                if (id==VehicleMount.Twin) return Twin;
                for (int i=0;i<Secondary.Length;i++)
                    if (Spec.Secondary[i].Id==id) return Secondary[i];
                return null;
            }

            public Vector3 CabLight => cabLight.position;
            public Vector3 BucketEdge => teeth.position;

            // A cylinder spans two adjacent links. Each half stays pinned to
            // its own link while both point down the same sliding axis.
            readonly struct Ram
            {
                readonly Transform barrel, rod, link;
                readonly Vector3 hinge, axis, pin;

                public Ram(Transform barrel,Transform rod)
                {
                    this.barrel=barrel;
                    this.rod=rod;
                    link=rod.parent;
                    pin=rod.localPosition;
                    hinge=link.localPosition-barrel.localPosition;
                    axis=hinge+pin;
                }

                public void Align()
                {
                    var swing=link.localRotation;
                    var turn=Quaternion.FromToRotation(axis,hinge+swing*pin);
                    barrel.localRotation=turn;
                    rod.localRotation=Quaternion.Inverse(swing)*turn;
                }
            }

            // The arm is worked out pointing ahead. One on the tail is the same arm turned half round, so it bends the other way.
            Vector3 Ahead(Vector3 v) => Spec.DigsAft ? new(-v.x,v.y,-v.z) : v;

            float Arm(float yaw,float raise,float bend,float curl,float travel,float dt=0,bool folded=false)
            {
                if (Spec.DigsAft)
                {
                    (raise,bend,curl)=(-raise,-bend,-curl);
                    yaw=Mathf.Clamp(yaw,-90,90);
                }
                var fold=folded ? Model.Fold : default;
                if (folded) yaw=fold.y;
                var target=Quaternion.AngleAxis(yaw,Vector3.up);
                // A new cut can be on the opposite side without a duty change.
                // Keep the linkage together during a half-turn over one stroke.
                var cab=Cab.localRotation;
                float sweep=Quaternion.Angle(cab,target);
                float limit=Spec.Slew*dt;
                if (dt>0 && sweep*travel>limit) travel=limit/sweep;
                Cab.localRotation=Quaternion.Slerp(cab,target,travel);
                Cab.localPosition=Vector3.Lerp(Cab.localPosition,CabPivot+Vector3.right*fold.x,travel);
                Boom.localRotation=Quaternion.Slerp(Boom.localRotation,Quaternion.AngleAxis(raise,Vector3.right),travel);
                Stick.localRotation=Quaternion.Slerp(Stick.localRotation,Quaternion.AngleAxis(bend,Vector3.right),travel);
                Bucket.localRotation=Quaternion.Slerp(Bucket.localRotation,Quaternion.AngleAxis(curl,Vector3.right),travel);
                liftRam.Align();
                reachRam.Align();
                curlRam.Align();
                return travel;
            }

            float MoveBucket(Vector3 target,float pitch,float travel,float dt)
            {
                // Aim the off-centre digging plane at the tooth contact in the
                // tilted chassis frame. The three hinges all turn about local X.
                var local=Ahead(Body.InverseTransformPoint(target)-CabPivot);
                float side=boomPivot.x;
                float forward=Mathf.Sqrt(Mathf.Max(0,local.x*local.x+local.z*local.z-side*side));
                var aim=new Vector3(side,local.y,-forward);
                float yaw=Vector2.SignedAngle(local.Ground(),aim.Ground());
                var cut=aim-boomPivot;
                // Pitch is measured from teeth down. At the edges of the
                // workspace let the bucket roll around the cut until the wrist
                // fits between the folded and straight positions of the arm.
                var reach=cut-Quaternion.AngleAxis(pitch,Vector3.right)*Vector3.down*toothRadius;
                float length=reach.magnitude;
                float limit=Mathf.Clamp(length,foldedReach,boomLength+stickLength);
                if (length!=limit && cut.sqrMagnitude>.0001f)
                {
                    float dot=(cut.sqrMagnitude+toothRadius*toothRadius-limit*limit)/(2*cut.magnitude*toothRadius);
                    pitch=Vector3.SignedAngle(Vector3.down,cut,Vector3.right)-Mathf.Acos(Mathf.Clamp(dot,-1,1))*Mathf.Rad2Deg;
                    reach=cut-Quaternion.AngleAxis(pitch,Vector3.right)*Vector3.down*toothRadius;
                }
                // Solve the elbow-up branch, then remove the two parent turns
                // from the bucket rotation. No pin or link changes length.
                float cosine=(reach.sqrMagnitude-boomLength*boomLength-stickLength*stickLength)/(2*boomLength*stickLength);
                float bend=Mathf.Max(0,restBend-Mathf.Acos(Mathf.Clamp(cosine,-1,1))*Mathf.Rad2Deg);
                var wrist=stickPivot+Quaternion.AngleAxis(bend,Vector3.right)*bucketPivot;
                float raise=Vector3.SignedAngle(wrist,reach,Vector3.right);
                return Arm(yaw,raise,bend,teethDown+pitch-raise-bend,travel,dt);
            }

            // From the middle of the machine to where the teeth rake a pad that lies in that direction.
            internal static Vector2 PadRake(Vector2 axis,float side,float curl,float swing)
            {
                var rake=Quaternion.Euler(0,32*swing-9,0)*new Vector3(side,0,-6.65f+1.25f*curl);
                return Vector2.Perpendicular(axis)*rake.x-axis*rake.z;
            }

            void Dig(in Motion pose,float dt,Battlefield map,float travel)
            {
                // Start with an empty scoop. Curl into the cut, lift clear
                // of the lip, slew to the spoil bank and tip before returning.
                DigCycle=Mathf.Repeat(DigCycle+dt/4.5f,1);
                float Ramp(float a,float b) => Mathf.SmoothStep(0,1,(DigCycle-a)/(b-a));
                float lift=Ramp(.24f,.53f)-Ramp(.8f,1);
                float swing=Ramp(.42f,.65f)-Ramp(.72f,.96f);
                float curl=Ramp(.09f,.32f)-Ramp(.61f,.76f);
                if (SalvagePoint is Vector3 plate)
                {
                    // Pry the plate toward the cab, then set the teeth back on the seam.
                    var back=(pose.Position-plate.Ground()).normalized.World(0);
                    var contact=plate+back*(.65f*lift)+Vector3.up*(1.12f*lift);
                    Work=Mathf.Lerp(Work,1,MoveBucket(contact,16-26*curl,travel,dt));
                    return;
                }
                Vector2 cut;
                if (pose.BucketOffset is Vector2 offset)
                {
                    cut=pose.Position+offset;
                    if (Spec.DigsAft)
                    {
                        // From the tail the cut runs past the machine. It tips two metres behind the arm, on the strip between
                        // the cut and its own wheel tracks, clear of the lip.
                        float behind=Vector2.Dot(offset,pose.Facing);
                        var beside=offset-pose.Facing*behind;
                        cut+=(-pose.Facing*(Spec.Backhoe+2+behind)-beside.normalized*2.6f)*swing;
                    }
                    else cut+=Vector2.Perpendicular(offset.normalized)*(1.86f*swing);
                }
                else
                {
                    // On a building pad rake a strip toward the machine.
                    cut=pose.Position+PadRake(pose.RakeAxis,boomPivot.x,curl,swing);
                }
                // Follow the cut floor at pickup and clear the original bank
                // when dumping. A long slew can outlast the deployment stroke.
                float height=Mathf.Lerp(map.GroundHeight(cut),map.Natural(cut)+1.68f,lift);
                float moved=MoveBucket(cut.World(height),18-34*curl+21*swing,travel,dt);
                Work=Mathf.Lerp(Work,1,moved);
                Spill=Mathf.SmoothStep(0,1,Work)*(Ramp(.64f,.71f)-Ramp(.75f,.84f));
            }

            // Consume this frame's share of the remaining stroke from the
            // actual joints. A new cut can interrupt a fold at any angle.
            void Excavator(in Motion pose,float dt,Battlefield map,bool placed,bool service,float step)
            {
                if (placed && dt<=0) return;
                var target=!service ? ArmPose.Stowed : SalvagePoint.HasValue ? ArmPose.Salvage :
                    pose.BucketOffset.HasValue ? ArmPose.Trench : ArmPose.Pad;
                if (target!=armPose)
                {
                    armPose=target;
                    stroke=DigCycle=Spill=0;
                    if (service) Work=0;
                }
                // Reversing a new slew can leave the arm fully extended while
                // the work light is barely on. Give the fold its own full stroke.
                if (placed && !service && stroke==1) return;
                float start=stroke;
                stroke=placed ? Mathf.MoveTowards(stroke,1,step) : 1;
                float share=stroke==1 ? 1 : Mathf.InverseLerp(Mathf.SmoothStep(0,1,start),1,Mathf.SmoothStep(0,1,stroke));
                if (service) Dig(pose,placed ? dt : 0,map,share);
                else
                {
                    Work=placed ? Mathf.MoveTowards(Work,0,step) : 0;
                    Arm(0,0,0,0,share,folded:true);
                }
                if (Spec.DigsAft) Swivel.localRotation=Quaternion.Euler(0,180*Mathf.SmoothStep(0,1,Work),0);
            }

            void Transfer(in Motion pose,float dt,bool placed)
            {
                float previousCover=Cover;
                float target=pose.Loaded && !pose.Transferring && !pose.PassengersAboard && pose.DoorOpen==0 ? 1 : 0;
                Cover=Lift is { Active:true } ? Lift.Stop.Pose.Cover :
                    placed ? Mathf.MoveTowards(Cover,target,dt*coverRate) : target;
                Cover=Mathf.Min(Cover,1-pose.DoorOpen);
                // Gather the canvas behind the cab. The end roller keeps
                // its round section, even with the sheet fully retracted.
                if (!placed || Cover!=previousCover)
                {
                    float slack=4*Cover*(1-Cover);
                    var scale=new Vector3(1,1+.032f*slack,Mathf.SmoothStep(.065f,1,Cover));
                    var tilt=Quaternion.Euler(-1.1f*slack,0,0);
                    Canopy.localScale=scale;
                    Canopy.localRotation=tilt;
                    bow.localPosition=Canopy.localPosition+tilt*Vector3.Scale(bowTravel,scale);
                    bow.localRotation=Quaternion.Euler((1-Cover)*720,0,0);
                }

                // The lift owns its own skids and landing sounds. On a plain
                // bed keep the last stack until the roller clears its centre.
                float before=CargoBlend;
                float load=pose.Loaded ? 1 : 0;
                if (!placed || Lift!=null) CargoBlend=load;
                else if (pose.Loaded || CargoBlend>0 && bow.localPosition.z<=Cargo.localPosition.z)
                    CargoBlend=Mathf.MoveTowards(CargoBlend,load,dt*2*coverRate);
                // A reversal back to the same load is not a second landing.
                if (!placed || Lift!=null) freightAboard=pose.Loaded;
                FreightChanged=dt>0 && freightAboard!=pose.Loaded && FreightPose.Landed(before,CargoBlend);
                if (FreightChanged) freightAboard=pose.Loaded;
                bool present=CargoBlend>0;
                if (!placed || present!=(before>0))
                {
                    var cargo=Cargo.gameObject;
                    if (cargo.activeSelf!=present) cargo.SetActive(present);
                }
            }

            sealed class Aerial
            {
                public readonly Transform Shaft;
                public Vector3 Tilt,Rate;
                readonly float frequency,decay,length;

                public Aerial(Transform shaft,float section,float damping)
                {
                    Shaft=shaft;
                    // The folding bus mast has a damped hinge, not a flexible shaft.
                    if (shaft) length=shaft.GetComponent<MeshFilter>().sharedMesh.bounds.size.magnitude;
                    float rate=length>0 ? Laws.WhipRate(length,section) : Mathf.Sqrt(242);
                    decay=damping;
                    frequency=Mathf.Sqrt(rate*rate-decay*decay);
                }

                public void Fire(Vector3 recoil)
                {
                    // The tip lags a step in base velocity. First mode participation at the tip.
                    Rate+=new Vector3(-recoil.z,recoil.x,0)*(1.566f*Mathf.Rad2Deg/length);
                }

                public void Follow(Vector3 target,float dt,bool placed)
                {
                    if (!placed) { Tilt=Rate=default; return; }
                    if (dt<=0 || target.Equals(Tilt) && Rate.Equals(Vector3.zero)) return;
                    var error=Tilt-target;
                    Spring(ref error,ref Rate,dt,frequency,decay);
                    Tilt=target+error;
                    if (target==Vector3.zero && Tilt.sqrMagnitude+Rate.sqrMagnitude/(frequency*frequency)<.05f*.05f)
                        Tilt=Rate=default;
                }
            }

            internal void StrikeAerials(Vector3 from,float load)
            {
                if (load<=0) return;
                // The base moves with the hit. The tips initially lag towards its source.
                var kick=new Vector3(from.z,-from.x,0)*(340*load);
                foreach (var whip in whips) whip.Rate=Vector3.ClampMagnitude(whip.Rate+kick,360);
            }

            public void Deploy(Role role,in Motion pose,float dt,bool placed,Battlefield map)
            {
                // The aerial follows load transfer. A bank under a parked chassis is already in the body rotation.
                var sway=Vector2.ClampMagnitude(new Vector2(Pitching-Bed.x,Sway-Bed.y)*3.4f,9);
                if (mast)
                {
                    var tilt=mastSway.Tilt;
                    float folded=mastFold;
                    mastSway.Follow(sway,dt,placed);
                    if (role==Role.Hauler)
                    {
                        float fold=pose.BusDeployed ? 0 : 1;
                        mastFold=placed ? Mathf.MoveTowards(mastFold,fold,dt) : fold;
                    }
                    if (!placed || folded!=mastFold || !tilt.Equals(mastSway.Tilt))
                        mast.localRotation=Quaternion.Euler(mastSway.Tilt.x-76*Mathf.SmoothStep(0,1,mastFold),0,mastSway.Tilt.y);
                }
                bool bends=!placed;
                foreach (var whip in whips)
                {
                    bends|=whip.Tilt!=Vector3.zero;
                    whip.Follow(sway,dt,placed);
                    bends|=whip.Tilt!=Vector3.zero;
                }
                if (bends && whips.Length>0)
                {
                    // Load transfer is in hull axes, even when the radio mount is traversing independently on the turret.
                    var mount=Quaternion.Inverse(Body.rotation)*whips[0].Shaft.parent.rotation;
                    var inverse=Quaternion.Inverse(mount);
                    foreach (var whip in whips) whip.Shaft.localRotation=inverse*Quaternion.Euler(whip.Tilt.x,0,whip.Tilt.y)*mount;
                }
                if (Battery!=null || !Cab && !Gate && !LeftDoor) return;
                float previous=Work;
                float previousService=serviceTravel;
                float doorOpen=pose.DoorOpen;
                bool stopped=pose.Speed<.08f && pose.Pose!=Duty.Moving;
                Stopped=stopped ? placed ? Mathf.Min(Stopped+dt,1) : 1 : 0;
                bool service=pose.Pose==Duty.Working || pose.Transferring && stopped ||
                    Stopped>.7f && role==Role.Ambulance;
                float advance=dt*deployRate*(stopped || service ? 1 : 2);
                float deployed=service ? 1 : 0;
                if (Cab) Excavator(pose,dt,map,placed,service,advance);
                else if (Lift is { Active:true }) serviceTravel=Work=Lift.Stop.Pose.Gate;
                else
                {
                    // Boarding is sampled at view time. A concurrent resupply can
                    // hold the rear open, but a rider never opens the driver's door.
                    serviceTravel=placed ? Mathf.MoveTowards(serviceTravel,deployed,advance) : deployed;
                    Work=Mathf.Max(serviceTravel,doorOpen);
                }
                Latched=placed && dt>0 && (Gate || LeftDoor) &&
                    (previous<.87f && Work>=.87f || previous>.075f && Work<=.075f);
                const float stepDown=.27f;
                bool hingesChanged=!placed || Work!=previous;
                if (hingesChanged && Slider)
                {
                    // The van door must clear the side panel before it rolls back.
                    float travel=Work;
                    Slider.localPosition=sliderHome+new Vector3(Mathf.Sign(sliderHome.x)*.148f*Hinge(travel*5),0,
                        1.382f*Hinge((travel-.2f)*1.25f));
                    Gate.localRotation=Quaternion.Euler(-96*Hinge(Work),0,0);
                }
                else if (hingesChanged && Gate)
                {
                    // The ramp's outer lip should stop at the road.
                    float open=Lift!=null ? 90 : role==Role.Hauler ? 104 : Model.Ramp;
                    float travel=LeftDoor ? Work/stepDown : Work;
                    Gate.localRotation=Quaternion.Euler(open*Hinge(travel),0,0);
                }
                if (Cargo) Transfer(pose,dt,placed);
                if (BenchL)
                {
                    bool ridden=pose.PassengersAboard || System.Array.Exists(Berths,berth => berth.Man!=null);
                    bool folded=Lift!=null || !ridden && doorOpen==0 && (Cargo ? pose.Loaded : Work==0);
                    float next=placed ? Mathf.MoveTowards(benchFold,folded ? 1 : 0,dt*2.5f) : folded ? 1 : 0;
                    next=Mathf.Min(next,1-doorOpen);
                    if (!placed || benchFold!=next)
                    {
                        benchFold=next;
                        float angle=90*Mathf.SmoothStep(0,1,next);
                        BenchL.localRotation=Quaternion.Euler(0,0,angle);
                        BenchR.localRotation=Quaternion.Euler(0,0,-angle);
                    }
                    // The cases change under the closed sheet: to one row before the benches come down,
                    // back to the full load once they are up and it is drawn. Only Transfer changes what is aboard.
                    if (Cargo && Lift==null && (next<1 || !placed || Cover==1))
                    {
                        var load=next<1 ? row : stack;
                        if (freight.sharedMesh!=load) freight.sharedMesh=load;
                    }
                }
                if ((!placed || previousService!=serviceTravel) && CabDoorL)
                {
                    // The latch lies aft (+Z). Import mirrors X, so read the hinge side from the rig.
                    float swing=Mathf.Sign(CabDoorL.localPosition.x)*68*Hinge(serviceTravel);
                    CabDoorL.localRotation=Quaternion.Euler(0,swing,0);
                    CabDoorR.localRotation=Quaternion.Euler(0,-swing,0);
                    if (SideDoorL) SideDoorL.localRotation=CabDoorL.localRotation;
                    if (SideDoorR) SideDoorR.localRotation=CabDoorR.localRotation;
                }
                if (hingesChanged && Model.BusDoors)
                {
                    // Both portals are at the kerb. The front pair folds in,
                    // the middle pair out, with their hinge order reversed.
                    float swing=90*Hinge(Work);
                    LeftDoor.localRotation=Quaternion.Euler(0,swing,0);
                    RightDoor.localRotation=Quaternion.Euler(0,-swing,0);
                    SideDoorL.localRotation=Quaternion.Euler(0,swing,0);
                    SideDoorR.localRotation=Quaternion.Euler(0,-swing,0);
                }
                else if (hingesChanged && LeftDoor)
                {
                    float hand=Mathf.Sign(LeftDoor.localPosition.x);
                    // Lower the steps before releasing the door.
                    float swing=Gate ? Mathf.InverseLerp(stepDown,1,Work) : Work;
                    LeftDoor.localRotation=Quaternion.Euler(0,hand*112*Hinge(swing*1.24f),0);
                    if (RightDoor)
                        RightDoor.localRotation=Quaternion.Euler(0,-hand*103*Hinge((swing-.18f)*1.22f),0);
                    if (step) step.localRotation=Quaternion.Euler(-90*Hinge((Work-.32f)*1.48f),0,0);
                }
                if (LeftLid && RightLid || frontHatch && rearHatch)
                {
                    // Clear the gun's rearward sweep before raising the roof hatches.
                    float clear=Mathf.InverseLerp(30,52,Mathf.Abs(Mathf.DeltaAngle(Yaw,180)));
                    float travel=Hinge(frontHatch ? serviceTravel : Work)*clear;
                    if (!placed || travel!=lidTravel)
                    {
                        lidTravel=travel;
                        if (frontHatch)
                            frontHatch.localRotation=rearHatch.localRotation=Quaternion.Euler(93*travel,0,0);
                        else
                        {
                            float lift=-Mathf.Sign(LeftLid.localPosition.x)*96*travel;
                            LeftLid.localRotation=Quaternion.Euler(0,0,lift);
                            RightLid.localRotation=Quaternion.Euler(0,0,-lift);
                        }
                    }
                }
            }

            // Take up the latch, swing, hit the stop, then settle. A reversal
            // retraces this travel without a one-shot animation to interrupt.
            internal static float Hinge(float travel) =>
                Mathf.SmoothStep(0,1,(travel-.036f)/.84f)+.023f*Stroke(travel,.77f,.869f,.87f,1);
        }

        // Cosmetic only. A loaded side hit is evidence for the severe variant,
        // never a second damage event. Capture preserves the original chassis.
        internal static (string model,float seed,bool thrown) WreckOf(string build,Weapon weapon,bool loadedSide,int key)
        {
            float seed=MotionPhase(key);
            if (weapon is not (Weapon.Cannon or Weapon.Launcher)) return (build+"Stopped",seed,false);
            bool loose=VehicleModel.For(build).LooseTurret;
            if (loose && (!loadedSide || seed<.5f)) return (build+"Burnt",seed,false);
            return (build+"Wreck",seed,loose);
        }

        void ShowWreck(Figure f,in Motion pose,bool newLoss,float age)
        {
            var v=f.Vehicle;
            int key=f.Wear.Key;
            // A friendly rig may have been registered with a squad slot before it knew the hull key.
            var (model,seed,thrown)=WreckOf(v.Spec.Build,pose.ImpactWeapon,pose.LoadedSideLoss,key);
            f.Phase=seed;
            v.Loose=thrown;
            v.Slow=FieldEffects.Slow(FieldEffects.Holds(v.Spec,f.ModelRole,pose.LoadedSideLoss,thrown),seed);
            v.Bellied=v.Rotor!=null && pose.SinkRate>Laws.GearLimit;
            if (v.Bellied) v.Rolled=Struck(v.Spec,VehicleTilt(pose.Position),Quaternion.LookRotation(-pose.Facing.World(0)),pose).lever<0;
            v.Lands=Lands(v.Spec,pose);
            Bail(f);
            if (v.Broken<0)
            {
                v.Broken=v.Nearest(v.StruckAt(pose,Blow(f,pose,out _).Ground()));
                v.BedRevision=-1;
            }
            if (newLoss && model=="FreeWardenWreck")
            {
                // Capture the last observed speed before braking, even if the mesh is still loading.
                var carried=v.DiscoveredWreck || !f.Placed ? Vector3.zero : -v.Body.forward*v.ForwardSpeed;
                var direction=Blow(f,pose,out float load);
                // By eye, the assembled gun and stand take 1.4% of the visible hit impulse.
                const float mountTonnes=.08f, share=.014f;
                float kick=VehicleRig.HitImpulse*load*share/mountTonnes;
                v.ReleaseVelocity=carried+(Vector3.up+direction).normalized*kick;
            }
            if (!vehicleLosses.TryGetValue(model,out var loss)) return;
            // What burns behind covers in the roof tears the tank open when it throws them off, and not before.
            if (loss.Vent!=Vector3.zero && age<FieldEffects.PanelVent(seed)) return;
            var finish=library[v.Spec.Build].transform.Find(v.Spec.Build).GetComponent<MeshRenderer>().sharedMaterial;
            AttachWreck(v,loss,Own(finish,v.Model,true),key);
            PlanLids(v,key,seed,thrown);
            if (activeTracks.Remove(f)) ReleaseTracks(f);
            foreach (var part in f.Renderers)
                if (part is not null) part.forceRenderingOff=true;
            f.Live=(f.Renderers,f.Panels,f.Original,f.Opacity);
            f.Renderers=v.Wreck.GetComponentsInChildren<Renderer>();
            f.Original=null;
            f.Panels=new WearPart[f.Renderers.Length];
            System.Array.Fill(f.Panels,WearPart.Hull);
            foreach (var part in f.Renderers) part.forceRenderingOff=!f.Shown;
            f.Opacity=1;
            Opacity(f,f.Live.alpha,true);
        }

        internal static void AttachWreck(VehicleRig v,VehicleLoss loss,Material finish,int key)
        {
            string model=loss.Hull.name;
            var wreck=v.Wreck=new GameObject(model).transform;
            wreck.SetParent(v.Body,false);
            Transform Part(string suffix,Vector3 point,Mesh mesh=null)
            {
                var part=new GameObject(model+suffix).transform;
                part.SetParent(wreck,false);
                part.localPosition=point;
                if (mesh)
                {
                    part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                    part.gameObject.AddComponent<MeshRenderer>().sharedMaterial=finish;
                }
                return part;
            }
            Part("",Vector3.zero,v.Bellied ? loss.Fallen : loss.Hull);
            v.Stripped=0;
            v.RunningGear=loss.RunningGear ? Part("_Gear",Vector3.zero,loss.RunningGear) : null;
            v.WreckCargo=loss.Cargo ? Part("_Cargo",Vector3.zero,loss.Cargo) : null;
            v.BareDrop=loss.AxleDrop;
            if (v.Bellied)
            {
                var ends=v.Rolled ? loss.Rolled : loss.Flat;
                foreach (var hinge in loss.Hinges) Part("_Stub",hinge.position,ends.Stub).localRotation=hinge.rotation;
                v.Rotor.Snap(ends,(suffix,mesh)=>Part(suffix,Vector3.zero,mesh));
            }
            if (loss.Ring!=Vector3.zero)
            {
                v.Ring=Part("_Ring",loss.Ring);
                v.Hatch=Part("_Hatch",loss.Hatch);
                if (loss.Vent!=Vector3.zero) v.Vent=Part("_Vent",loss.Vent);
            }
            if (loss.Turret)
            {
                v.Ring.localRotation=v.Turret.localRotation;
                v.Rest=TurretRest(loss,key);
                v.Corners=loss.Corners;
                v.Thrown=Part("_Turret",v.Rest.position,loss.Turret);
                v.Thrown.localRotation=v.Rest.rotation;
            }
            // Copy the actual joints once. A battery can be mid-traverse, and
            // roof guns have their own bearings relative to the main ring.
            var live=v.Body.GetComponentsInChildren<Transform>(true);
            Transform stand=null;
            foreach (var (mesh,origin,fire) in loss.Mounted)
            {
                if (mesh.name=="Stand")
                {
                    stand=Part("_Stand",origin.position,mesh);
                    continue;
                }
                var joint=System.Array.Find(live,t=>t.name==v.Spec.Build+"_"+mesh.name);
                if (!joint) throw new System.IO.InvalidDataException(model+" missing joint "+mesh.name);
                var part=Part("_"+mesh.name,Vector3.zero,mesh);
                part.SetPositionAndRotation(joint.position,joint.rotation);
                if (!fire || !v.Burns) continue;
                Vector3 At(Vector3 point) => part.TransformPoint(Quaternion.Inverse(origin.rotation)*(point-origin.position));
                v.Ring.position=At(loss.Ring);
                if (v.Vent) v.Vent.SetPositionAndRotation(At(loss.Vent),part.rotation);
                if (joint==v.Cab) v.Hatch.position=At(loss.Hatch);
            }
            if (stand)
            {
                var (centre,rest)=loss.GunPose(wreck);
                v.LooseGun=Part("_LooseGun",centre);
                v.GunHome=new Pose(centre,Quaternion.identity);
                v.GunRest=rest;
                foreach (var part in loss.Mounted)
                    wreck.Find(model+"_"+part.mesh.name).SetParent(v.LooseGun,true);
            }
            if (v.Burns) v.Worn=0;
            v.Slump=loss.Drop;
            v.Lids=loss.Lids.ConvertAll(lid =>
            {
                var part=Part("_"+lid.Joint,Vector3.zero,lid.Mesh);
                if (lid.On!=null) part.SetParent(wreck.Find(model+"_"+lid.On),false);
                return new WreckLid(lid,part);
            }).ToArray();
        }

        // A lid of a wreck, and when and how far it opens.
        internal struct WreckLid
        {
            // Pushed up by hand it need not reach the stop, and what nobody touches stays shut.
            internal const float Half=.8f;
            readonly VehicleLoss.Lid lid;
            readonly Transform part;
            float opens, takes, reach, way;
            internal readonly void Strip(bool removed) => part.gameObject.SetActive(!removed);
            internal readonly Vector3 Mouth => part.parent.TransformPoint(lid.Mouth);
            internal readonly Vector3 Sill => part.parent.TransformPoint(lid.Door ? lid.Sill : lid.Mouth);
            internal readonly bool Door => lid.Door;
            internal readonly bool Open => way>.3f;
            // Somebody pushed it up and can come out. Through what the fire threw open nobody does.
            internal bool Way { readonly get; private set; }

            // He needs it open by then, to the stop.
            internal void Serve(float leaves) => (opens,reach)=(Mathf.Min(opens,leaves-takes),1);

            internal WreckLid(VehicleLoss.Lid lid,Transform part) : this() => (this.lid,this.part,way)=(lid,part,1);

            // Seconds after the loss. Fire under pressure throws open what lies over it, and whatever has come off was thrown.
            // The crew opens the rest from inside, one after the other, but nobody gets to all of them.
            internal void Plan(VehicleRig v,bool thrown,float fires,float first,float late,float stays)
            {
                bool over=v.Burns && (Near(v.Ring) || Near(v.Hatch));
                bool blown=v.Burns && (over || lid.Torn || lid.Bay || thrown);
                opens=blown ? fires+(over ? 0 : .12f*late) : first+(v.Burns ? .9f : 4)*late*late;
                takes=lid.Takes(blown);
                Way=!blown && lid.Manway;
                reach=blown || lid.Torn ? 1 : stays<(v.Burns ? .25f : .4f) ? 0 : Mathf.Lerp(Half,1,late);
            }

            readonly bool Near(Transform fire) => fire && (fire.position-Mouth).sqrMagnitude<.8f*.8f;

            internal void Move(float age)
            {
                float swing=Mathf.Clamp01((age-opens)/takes), next=reach*(lid.Torn ? swing : VehicleRig.Hinge(swing));
                if (next==way) return;
                way=next;
                var pose=lid.At(way);
                part.SetLocalPositionAndRotation(pose.position,pose.rotation);
            }
        }

        // No two of a kind come apart alike: which lids open, in what order and how far follows from the hull's own number.
        static void PlanLids(VehicleRig v,int key,float seed,bool thrown)
        {
            float fires=thrown ? FieldEffects.HatchJet(FieldEffects.TossAt(seed),0) : v.Vent ? FieldEffects.PanelVent(seed) : .04f;
            float first=v.Burns ? .45f : .3f; // the first man is out 1.2 to 2.5 s after the hit, before the fire reaches his hatch
            for (int i=0;i<v.Lids.Length;i++)
                v.Lids[i].Plan(v,thrown,fires,first,SampleKey(key+977*i,0x85ebca6bu,0xc2b2ae35u),SampleKey(key+977*i,0x27d4eb2fu,0x165667b1u));
        }

        static Pose TurretRest(VehicleLoss loss,int key) =>
            SampleKey(key,0x9e3779b9u,0xb7e15163u)<.5f ? loss.Second : loss.First;

        internal Vector2 TurretLanding(string model,int key,Vector2 at,Vector2 facing)
        {
            if (!vehicleLosses.TryGetValue(model,out var loss)) return at;
            var rest=TurretRest(loss,key);
            return at+Vector2.Perpendicular(facing)*rest.position.x-facing*rest.position.z;
        }

        void RestoreVehicle(Figure f)
        {
            var v=f.Vehicle;
            DropLeavers(f);
            v.Wreck.gameObject.SetActive(false);
            Object.Destroy(v.Wreck.gameObject);
            v.Wreck=v.Thrown=v.Ring=v.Hatch=v.Vent=v.LooseGun=null;
            v.Lids=System.Array.Empty<WreckLid>();
            v.Rest=v.GunHome=v.GunRest=default;
            v.ReleaseVelocity=default;
            v.GunWay=null;
            v.TurretWay=null;
            float alpha=f.Opacity;
            (f.Renderers,f.Panels,f.Original,f.Opacity)=f.Live;
            f.Live=default;
            foreach (var part in f.Renderers)
                if (part is not null) part.forceRenderingOff=!f.Shown;
            Opacity(f,alpha,true);
        }

        void Drive(Figure f,Role role,in Motion pose,float phase,float dt)
        {
            var rig=f.Vehicle;
            if (rig.WreckTick>=0 && (!pose.Dead || pose.DamageTick>=0 && pose.DamageTick!=rig.WreckTick))
            {
                // The road service reuses the truck model for a replacement
                // back at the yard. Don't interpolate or print across the map.
                rig.WreckTick=-1;
                rig.Worn=0;
                rig.Fragments=null;
                rig.DiscoveredWreck=false;
                rig.Unburnt=0;
                rig.Settled=f.Placed=false;
                rig.Broken=-1;
                rig.Work=rig.Stopped=rig.Sway=rig.Pitching=rig.Steering=0;
                f.LastPrint=0;
                if (rig.Wreck) RestoreVehicle(f);
            }
            SetHeat(f,pose);
            bool newLoss=pose.Dead && rig.WreckTick<0;
            if (newLoss) rig.WreckTick=pose.DamageTick>=0 ? pose.DamageTick : game.Ticks;
            int eventTick=pose.Dead ? rig.WreckTick : pose.DamageTick;
            float age=Mathf.Max(0,(game.Ticks-Mathf.Max(0,eventTick)+tickFraction)*Skirmish.Step);
            // Seeing the remains for the first time isn't witnessing the blast.
            if (pose.Dead && rig.DiscoveredWreck) age=Mathf.Max(2,age);
            if (pose.Dead && !rig.Wreck) ShowWreck(f,pose,newLoss,age);
            if (rig.Wreck && pose.SalvageStage!=rig.Stripped && game.Observed(game.Viewer,pose.Position))
            {
                PartsOff(f,rig,pose.SalvageStage);
                StripWreck(rig,pose.SalvageStage);
            }
            if (rig.Wreck && rig.Burns)
            {
                // In steps, so that a hull at rest repaints only while it spreads.
                float unburnt=Mathf.Round(24*(1-FieldEffects.Charred(age,rig.Slow)-FieldEffects.Ashen(age)))/24;
                if (rig.Unburnt!=unburnt) f.Wear.Dirty=true;
                rig.Unburnt=unburnt;
                float sag=rig.Slump*(1-Mathf.Max(0,unburnt));
                rig.Wreck.localPosition=Vector3.down*(rig.Stripped>=3 ? Mathf.Max(sag,rig.BareDrop) : sag);
            }
            // Whoever finds it later finds it as it was left.
            for (int i=0;i<rig.Lids.Length;i++) rig.Lids[i].Move(rig.DiscoveredWreck ? float.PositiveInfinity : age);
            if (rig.Wreck) ClimbOut(f,age);
            bool groundChanged=rig.BedRevision!=game.Map.GroundVersion;
            if (rig.Settled && !groundChanged)
            {
                // Retain the exact final pose through visibility changes.
                if (f.Wear.Dirty) Opacity(f,f.Opacity,true);
                footing.Add(game.Map,rig,f.Opacity);
                if (age<FieldEffects.SmokeSeconds)
                {
                    f.Body.GetPositionAndRotation(out f.DisplayPoint,out var turn);
                    effects.Motor(role,f.DisplayPoint,turn,pose,f.Phase,age,0,rig);
                }
                else
                {
                    f.DisplayPoint=f.Body.position;
                    if (rig.Thrown && (rig.Thrown.localPosition!=rig.Rest.position || rig.Thrown.localRotation!=rig.Rest.rotation))
                        rig.Thrown.SetLocalPositionAndRotation(rig.Rest.position,rig.Rest.rotation);
                }
                return;
            }
            // A contact can go missing briefly without losing its figure.
            // Never take a derivative or lay prints across that gap.
            bool gap=rig.Track>0 && !pose.Dead && phase-rig.LastPhase>dt+.01f;
            // It was still drawn, though. Turn the hull, gun and doors on from there.
            bool returning=gap && f.Placed && f.ActiveIndex>=0;
            if (gap) f.Placed=false;
            rig.LastPhase=phase;
            var at=pose.Position+f.RejoinOffset;
            // The rules laid it to rest where it is going. It still has to get there.
            bool sliding=pose.Dead && pose.Slid!=default && Sliding(pose,game.Map,age,ref at);
            bool moved=!f.Placed || !f.Point.Equals(pose.Position) || !f.DisplayPoint.Ground().Equals(at);
            var last=f.Bearing;
            // Out of control it turns as fast as the fall turns it, not at the rate a pilot would.
            if (pose.Falling && !pose.Dead && f.Placed) f.Bearing=Quaternion.LookRotation(-pose.Facing.World(0));
            var heading=pose.Dead && f.Placed && (!moved || rig.Rotor!=null) ? last : Heading(f,pose.Facing,dt,false,returning);
            if (moved || newLoss || groundChanged)
            {
                var map=game.Map;
                f.GroundHeight=f.SampleCuts==map.GroundVersion && f.SamplePoint.Equals(at) ? f.SampleNatural : map.Natural(at);
                f.GroundTilt=VehicleTilt(at);
            }
            float height=f.GroundHeight+VehicleLift;
            bool aircraft=rig.Rotor!=null;
            bool rolling=!aircraft && GroundRide(f,pose,heading,last,at,moved,dt,age,ref height);
            if (rig.SkidTime>0)
            {
                // The match keeps its anchor. Settle back over one suspension cycle. A wreck stays where it stopped.
                float end=rig.SkidTime+2*Mathf.PI/rig.RideRate;
                if (!pose.Dead && rig.SkidAge>=end) rig.SkidTime=0;
                else
                {
                    at+=(heading*rig.Skid.World(0)).Ground()*(pose.Dead ? Mathf.SmoothStep(0,1,rig.SkidAge/rig.SkidTime) :
                        Stroke(rig.SkidAge,0,rig.SkidTime,rig.SkidTime,end));
                    moved=true;
                }
            }
            bool mounted=Profile.Roster[(int)role].MountedGun;
            float pitch=rig.Pitching, bank=rig.Sway;
            bool down=rig.AtRest;
            if (aircraft)
            {
                (pitch,bank,height)=Attitude(f,pose,heading,age,out down);
                down&=!sliding;
            }
            var road=aircraft && !pose.Dead ? heading : f.GroundTilt*heading;
            var rotation=road*Quaternion.Euler(pitch,0,bank);
            var place=at.World(height);
            if (aircraft)
            {
                var (way,tilt,yaw)=rig.Rotor.Hover(pose,f.Phase,phase,dt,!f.Placed);
                var (still,upright)=(place,rotation);
                if (way!=default)
                {
                    var nose=pose.Facing;
                    place+=(nose*way.x+Vector2.Perpendicular(nose)*way.z).World(way.y);
                    rotation=road*Quaternion.Euler(0,yaw,0)*Quaternion.Euler(pitch+tilt.x,0,bank+tilt.y);
                }
                rig.Rotor.Hangs(still,upright,place,rotation,game.Ticks+tickFraction);
                if (!airframes.Contains(rig.Rotor))
                {
                    airframes.RemoveAll(hull=>!hull.Shown(game.Ticks+tickFraction));
                    airframes.Add(rig.Rotor);
                }
            }
            // A parked chassis can still steer, fire or take a hit. Test the
            // exact pose we submitted, before Unity normalizes the rotation.
            bool shifted=moved || place!=f.DisplayPoint || !rotation.Equals(rig.ChassisRotation);
            f.DisplayPoint=place;
            if (!aircraft && !pose.Dead && (shifted || rolling))
            {
                RunningGear(f,rotation);
                shifted|=height!=f.DisplayPoint.y;
            }
            if (shifted)
            {
                rig.ChassisRotation=rotation;
                f.Body.SetPositionAndRotation(f.DisplayPoint,rotation);
            }
            if (!aircraft || pose.Dead || pose.FlightHeight==0) footing.Add(game.Map,rig,f.Opacity);
            if (pose.Dead)
            {
                if (f.Wear.Dirty) Opacity(f,f.Opacity,true);
                rig.Rotor?.Still();
                effects.Motor(role,f.DisplayPoint,rotation,pose,f.Phase,age,0,rig);
                // Its blades fly once the wreck is there. After a load that can take a few frames.
                if (rig.Bellied) down&=rig.Wreck && rig.Rotor.Fling(game.Map,age);
                rig.Settled=down && age>=FieldEffects.Upheaval(rig);
                return;
            }
            if (rig.Battery!=null)
            {
                rig.Battery.Pose(this);
                AimSecondary(rig,pose,0);
            }
            else if ((rig.Turret || aircraft) && rig.Spec.Gun!=null)
                Traverse(f,mounted,pose,rotation,dt,returning);
            if (aircraft)
            {
                rig.Rotor.Update(pose,dt,rig,!f.Placed);
                effects.RotorDisc(rig.Rotor,f.Opacity);
            }
            float cargo=rig.CargoBlend;
            if (role==Role.Mole) rig.SalvagePoint=pose.Pose==Duty.Working ? SalvagePoint(f) : null;
            rig.Deploy(role,pose,dt,f.Placed || returning,game.Map);
            ServeGuns(f,pose,dt,!f.Placed && !returning);
            if (rig.Worn!=pose.Wear || f.Wear.Dirty || cargo!=rig.CargoBlend)
            {
                rig.Worn=pose.Wear;
                Opacity(f,f.Opacity,true);
            }
            if (Foley!=null && (rig.Latched || rig.FreightChanged))
            {
                var joint=rig.FreightChanged ? rig.Cargo : rig.Gate ? rig.Gate : rig.LeftDoor;
                Foley.Offer(rig.FreightChanged ? FoleyTone.Freight : FoleyTone.Latch,joint.position,
                    f.Opacity*(rig.FreightChanged ? 1 : .81f),f.Phase);
            }
            effects.Motor(role,f.DisplayPoint,rotation,pose,f.Phase,age,pose.Transferring ? 1 : rig.Work,rig);
        }

        void Traverse(Figure f,bool mounted,in Motion pose,Quaternion chassis,float dt,bool returning)
        {
            var v=f.Vehicle;
            // Traverse is already rate-limited and interpolated in world space.
            // Undo the rendered chassis rotation, including suspension and tilt.
            var sight=pose.TurretFacing.World(pose.Aiming ? pose.GunSlope : 0);
            var local=Quaternion.Inverse(chassis)*(sight.y==0 ? sight : sight.normalized);
            float yaw=Mathf.Atan2(-local.x,-local.z)*Mathf.Rad2Deg;
            // Take up what the gun turned out of sight over the next moment, never in one frame.
            if (returning) v.Swing=Mathf.DeltaAngle(yaw,v.Yaw);
            else if (!f.Placed) v.Swing=0;
            v.Swing=Mathf.MoveTowards(v.Swing,0,dt*160);
            yaw+=v.Swing;
            if (v.Turret && (!f.Placed || v.Yaw!=yaw)) v.Turret.localRotation=Quaternion.Euler(0,yaw,0);
            v.Yaw=yaw;
            float lift=pose.Aiming ? Mathf.Asin(Mathf.Clamp(local.y,-1,1))*Mathf.Rad2Deg : 2.2f;
            float floor=v.Spec.MinimumElevation(yaw);
            if (mounted && floor<=-90) lift=Mathf.Max(-5,lift); // Unmeasured pintles clear the rear deck.
            if (v.Cells!=null)
            {
                v.RaiseSight(pose.Aiming,f.Placed,dt);
                lift=pose.Aiming ? VehicleLibrary.MissileElevation : v.Model.TravelPitch;
            }
            var gun=v.Spec.Gun;
            if (v.Loader!=null) lift=v.Loader.Elevation(lift,pose.Firing);
            float level=Mathf.Asin(Mathf.Clamp((Quaternion.Inverse(chassis)*pose.TurretFacing.World(0)).y,-1,1))*Mathf.Rad2Deg;
            v.Lifting=f.Placed || returning ? Laws.Slew(v.Lifting,lift-level-v.Lay,0,gun.Elevation,gun.Elevation/gun.SpinUp,dt) : 0;
            float elevation=f.Placed || returning ? v.Lay+v.Lifting*dt+level : lift;
            if (elevation<floor) (elevation,v.Lifting)=(floor,0);
            v.Lay=elevation-level;
            int tick=pose.Firing ? pose.ActionUntil-Person.FireGestureTicks : -1;
            float stroke=v.Cells!=null || v.Backblast || MissileExit(pose,tick) ? 0 : RecoilStroke(gun,tick);
            // The pintle tips up a fraction of a degree without disturbing the next lay.
            if (v.Cradle && (!f.Placed || elevation!=v.Elevation || mounted && stroke!=v.Main.Stroke))
                v.Cradle.localRotation=Quaternion.Euler(elevation+(mounted ? stroke*8 : 0),0,0);
            v.Elevation=elevation;
            v.Main?.Recoil(tick,stroke);
            v.Loader?.Eject(this,v,dt);
            AimSecondary(v,pose,elevation);
        }

        void AimSecondary(VehicleRig v,in Motion pose,float elevation)
        {
            for (int i=0;i<v.Secondary.Length;i++)
            {
                var station=v.Secondary[i];
                ref readonly var fit=ref v.Spec.Secondary[i];
                if (fit.Id!=fit.Exit || !pose.TryMount(fit.Id,out var facing,out var slope,out int firedAt)) continue;
                if (!fit.Shared)
                    AimStation(station.Ring,station.Cradle,facing,slope,fit.Id==VehicleMount.Roof && !fit.OnHull ? v.Sight : null);
                else if (!fit.OnHull && station.Cradle!=v.Cradle)
                {
                    // Both rails train with the turret, but cannot follow the cannon up to its full elevation.
                    float pitch=Mathf.Clamp(elevation,Mathf.Atan(fit.MinSlope)*Mathf.Rad2Deg,
                        Mathf.Atan(fit.MaxSlope)*Mathf.Rad2Deg);
                    station.Cradle.localRotation=Quaternion.Euler(pitch,0,0);
                }
                if (game.Ticks-firedAt>=Person.FireGestureTicks) firedAt=-1;
                bool missile=fit.Weapon==Weapon.Launcher || fit.OnHull && fit.Shared || fit.Id==VehicleMount.Aux && MissileExit(pose,firedAt);
                station.Recoil(firedAt,missile ? 0 : RecoilStroke(fit.Gun,firedAt));
            }
        }

        static bool MissileExit(in Motion pose,int tick) =>
            tick>=0 && pose.TryMount(VehicleMount.Tube,out _,out _,out int missile) && missile==tick;

        float RecoilStroke(VehicleGun gun,int tick)
        {
            if (tick<0) return 0;
            float elapsed=(game.Ticks-tick+tickFraction)*Skirmish.Step;
            return BarrelSlide(elapsed,gun.Recoil,gun.RecoverySeconds);
        }

        static float BarrelSlide(float elapsed,float travel,float seconds)
        {
            if (elapsed<=0 || elapsed>=seconds) return 0;
            float peak=Laws.OutwardTime(seconds);
            return travel*Stroke(elapsed,0,peak,peak,seconds);
        }

        // The simulation already traversed the gun. Remove the parent turret's
        // rotation and the hull's tilt before applying the two local hinges.
        internal static void AimStation(Transform ring,Transform cradle,Vector2 facing,float slope,Transform sight=null)
        {
            var axis=ring.parent.InverseTransformDirection(facing.World(slope).normalized);
            var turn=Quaternion.Euler(0,Mathf.Atan2(-axis.x,-axis.z)*Mathf.Rad2Deg,0);
            ring.localRotation=turn;
            if (sight) sight.localRotation=turn;
            cradle.localRotation=Quaternion.Euler(Mathf.Asin(Mathf.Clamp(axis.y,-1,1))*Mathf.Rad2Deg,0,0);
        }

        internal GunRig ShotRig(in Shot shot)
        {
            if (shot.Vehicle<0 || !ShowsLaunch(shot)) return null;
            Figure f;
            if (shot.Side==game.Viewer)
            {
                if (shot.Vehicle>=groups.Count) return null;
                f=groups[shot.Vehicle][0];
            }
            else if (!sightings.TryGetValue(shot.Vehicle,out f) || !CurrentPose(f)) return null;
            var rig=f.Vehicle?.Station(shot.Mount,shot.TubeIndex);
            // At high speed several rounds can cross in a single frame.
            // The pose only carries the last one. Give the others the same
            // visible departure unless we already have their earlier sample.
            if (f.Shown && game.Ticks-shot.Tick<Person.FireGestureTicks) rig?.RememberLaunch(shot.Tick);
            return rig?.HasLaunch(shot.Tick)==true ? rig : null;
        }

        // Closed-form spring for both road motion and hits. Impulses can be
        // sampled partway through a frame without advancing the road twice.
        static void Spring(ref Vector3 error,ref Vector3 velocity,float step,float rate,float damping)
        {
            float decay=Mathf.Exp(-damping*step), c=decay*Mathf.Cos(rate*step), s=decay*Mathf.Sin(rate*step)/rate;
            var previous=error;
            error=previous*(c+damping*s)+velocity*s;
            velocity=velocity*(c-damping*s)-previous*((rate*rate+damping*damping)*s);
        }

        bool GroundRide(Figure f,in Motion pose,Quaternion heading,Quaternion previous,Vector2 drawn,bool moved,
            float dt,float age,ref float height)
        {
            var v=f.Vehicle;
            bool tracked=v.Hubs.Length>0;
            float speed=pose.Dead ? 0 : pose.Speed;
            float load=pose.LoadTonnes*(v.Lift is { Active:true } ? v.Lift.Stop.Pose.Weight : 1);
            if (!f.Placed)
            {
                v.Exhaust.Clear();
                v.Speed=speed;
                v.Backing=false;
                v.Load=load;
                v.Steering=v.Brake=v.Pitching=v.Sway=v.YawRate=f.LastPrint=0;
                v.PrintAcross=default;
                v.RideVelocity=v.Bed=Vector3.zero;
                v.SkidTime=0;
                v.Struck.Clear();
                v.Slack=v.SlackRate=Vector3.zero;
                v.Dusted=new Vector2(0,2); // the two sides take turns
            }
            bool advance=f.Placed && !pose.Dead && dt>0;
            v.SampleStep=advance ? dt : 0;
            v.TravelStep=advance ? pose.Position-f.Point : Vector2.zero;
            var forward=heading*Vector3.back;
            var before=advance ? previous*Vector3.back : forward;
            v.FacingStep=(forward-before).Ground();
            float turn=v.FacingStep.sqrMagnitude==0 ? 0 :
                Mathf.Atan2(-Vector3.Dot(previous*Vector3.right,forward),Vector3.Dot(before,forward));
            var mid=turn==0 ? forward.Ground() : (forward+before).Ground().normalized;
            float travel=Vector2.Dot(v.TravelStep,mid);
            // Keep the direction while settling to rest. The brake lamps
            // follow loss of speed in either gear, the springs follow force.
            if (travel!=0) v.Backing=travel<0;
            // The same chassis and tyres remain visible through every zoom.
            bool bedded=moved || !heading.Equals(previous) || v.BedRevision!=game.Map.GroundVersion;
            if (bedded)
            {
                var bed=v.Bedding(game.Map,drawn,forward.Ground());
                // Resolve the fitted plane relative to the centre grade so only
                // the difference loads the springs, including the full depth of a dip.
                var n=Quaternion.Inverse(f.GroundTilt*heading)*new Vector3(-bed.Slope.x,1,-bed.Slope.y);
                v.Bed=new Vector3(Mathf.Atan2(n.z,n.y)*Mathf.Rad2Deg,
                    Mathf.Atan2(-n.x,Mathf.Sqrt(n.y*n.y+n.z*n.z))*Mathf.Rad2Deg,bed.Height-f.GroundHeight);
                v.BedRevision=game.Map.GroundVersion;
                v.Grade=bed.Slope;
            }

            // A wheel rolls the way along the road under it, not its length on the map.
            float rolled=travel*SlopeLength(Vector2.Dot(v.Grade,mid));
            if (v.Rolling)
            {
                if (tracked) RollTracks(v,rolled,turn);
                // Retain spacing at fast forward; never backfill a teleport.
                const float spacing=.59f;
                var rear=pose.Position-forward.Ground()*v.Rear;
                var trail=v.PatchStep(0,v.Rear);
                float distance=trail.magnitude;
                f.LastPrint+=distance;
                if (distance>0 && f.LastPrint>=spacing)
                {
                    int count=Mathf.Min(3,(int)(f.LastPrint/spacing));
                    f.LastPrint=Mathf.Repeat(f.LastPrint,spacing);
                    if (v.PrintAcross==default || distance>3*spacing)
                    {
                        v.PrintAt=rear-trail;
                        v.PrintAcross=Vector2.Perpendicular(before.Ground());
                    }
                    for (int i=count-1;i>=0;i--)
                    {
                        float back=(f.LastPrint+spacing*i)/distance;
                        var at=rear-trail*back;
                        var across=Vector2.Perpendicular((forward.Ground()-v.FacingStep*back).normalized);
                        if ((at-v.PrintAt).sqrMagnitude<=spacing*spacing*1.1f)
                            effects.WheelPrint(v.PrintAt,v.PrintAcross,at,across,v.Track,v.Spec,load);
                        v.PrintAt=at;
                        v.PrintAcross=across;
                    }
                }
            }

            float response=1-Mathf.Exp(-dt*6);
            // Use the filtered change per second, not the gap between
            // samples, so longer fast-forward frames don't amplify braking.
            float acceleration=dt>0 ? Mathf.Clamp((speed-v.Speed)*response/dt,-6,6) : 0;
            v.Speed=Mathf.Lerp(v.Speed,speed,response);
            v.YawRate=Mathf.Lerp(v.YawRate,dt>0 ? turn/dt : 0,response);
            if (Mathf.Abs(v.YawRate)<.001f) v.YawRate=0;
            v.Brake=Mathf.Lerp(v.Brake,Mathf.Clamp01((-acceleration/6-.08f)*1.9f),response);
            if (tracked && advance)
            {
                // The inside run unloads in a turn. Braking feeds both returns.
                float yaw=Mathf.Clamp(v.YawRate*v.Track,-1,1);
                var targetSlack=new Vector3(v.Brake+Mathf.Max(0,yaw),v.Brake+Mathf.Max(0,-yaw),0)*
                    Mathf.Min(v.LeftRun.Stroke,v.Pitch*.49f);
                if (targetSlack.sqrMagnitude<1e-8f) targetSlack=default;
                if (targetSlack!=v.Slack || v.SlackRate!=Vector3.zero)
                {
                    var errorSlack=v.Slack-targetSlack;
                    Spring(ref errorSlack,ref v.SlackRate,dt*1.6f,10,4);
                    v.Slack=targetSlack+errorSlack;
                    if (targetSlack==default && v.Slack.sqrMagnitude+v.SlackRate.sqrMagnitude<1e-7f)
                        v.Slack=v.SlackRate=default;
                    v.TracksDirty=true;
                }
            }
            // The simulation steers in the ground plane. Model forward is
            // local -Z, so a positive rack angle becomes negative Unity yaw.
            float steer=tracked ? 0 : !f.Placed ? -pose.Rack :
                Mathf.MoveTowards(v.Steering,-pose.Rack,dt*WheelSteer.RackRate);
            bool changing=bedded || v.Rolling || steer!=v.Steering || v.Load!=load;
            if (!tracked && (v.Rolling || steer!=v.Steering || !f.Placed))
                RollTyres(v,steer,rolled,Vector2.Dot(v.TravelStep,Vector2.Perpendicular(mid)),turn);
            v.Steering=steer;
            v.Load=Mathf.MoveTowards(v.Load,load,dt*1.8f*Laws.FullLoadTonnes);

            // A damped spring in pitch, roll and heave. The closed form gives
            // the same settling time at 4x, without frame-dependent integration.
            var target=v.Bed+v.Lean(v.Backing ? -acceleration : acceleration,-v.YawRate*v.ForwardSpeed);
            var ride=new Vector3(v.Pitching,v.Sway,v.Heave);
            var error=ride-target;
            if (!f.Placed)
            {
                ride=target;
            }
            else if (dt>0 && error.sqrMagnitude+v.RideVelocity.sqrMagnitude>1e-6f)
            {
                v.Settle(ref error,ref v.RideVelocity,dt);
                ride=target+error;
                changing=true;
            }
            // Apply each witnessed departure once, so a burst adds to the
            // remaining motion instead of restarting a canned bounce.
            if (v.SkidTime>0) v.SkidAge+=dt;
            int shot=v.Battery?.FireTick ?? (pose.Firing ? pose.ActionUntil-Person.FireGestureTicks : -1);
            if (advance && shot>=0 && shot!=v.ShotTick && !MissileExit(pose,shot))
                Rock(v.Main,shot,v.Battery?.Lay ?? pose.ActionFacing,v.Battery?.Rise ?? pose.GunSlope,v.Spec.Ride.Impulse);
            v.ShotTick=shot;
            if (v.Spec.Ride.Auxiliary>0 && pose.TryMount(VehicleMount.Aux,out var auxiliary,out float slope,out int firedAt))
            {
                if (advance && firedAt>=0 && firedAt!=v.AuxiliaryTick && !MissileExit(pose,firedAt))
                    Rock(v.Station(VehicleMount.Aux),firedAt,auxiliary,slope,v.Spec.Ride.Auxiliary);
                v.AuxiliaryTick=firedAt;
            }

            void Rock(GunRig gun,int tick,Vector2 bearing,float rise,float impulse)
            {
                float since=(game.Ticks-tick+tickFraction)*Skirmish.Step;
                if (since<0 || since>dt+.001f || impulse<=0 || gun==null) return;
                var bore=Quaternion.Inverse(v.Body.rotation)*bearing.World(rise).normalized;
                ride+=v.RecoilResponse(gun,bore,impulse,since,Braked(),out var speedChange);
                v.RideVelocity+=speedChange;
                changing=true;
            }
            float Braked() => speed<.08f && Mathf.Abs(turn)<.05f*dt ? Hold(v,drawn) : 0;
            // Trophy stops a missile in the air beside the plate. That rocks the hull and does no damage.
            float stopped=(game.Ticks-pose.InterceptTick+tickFraction)*Skirmish.Step;
            if (pose.InterceptTick>=0 && pose.InterceptTick!=v.InterceptTick && stopped>=0 && stopped<=dt+.001f)
                v.Burst(-pose.InterceptFrom.World(0),VehicleRig.SmallLoad,v.Body.TransformPoint(v.Hull.center));
            v.InterceptTick=pose.InterceptTick;
            // A visible burst already pushed the hull in Rock. Only infer an unseen one from fresh damage.
            if (pose.DamageTick!=v.ImpactTick && pose.DamageTick>=0 && age<=dt+.001f && !v.DiscoveredWreck && pose.ImpactDirection==default &&
                pose.ImpactWeapon==Weapon.Cannon && BurstOn(f,pose)<0 && !MineUnder(pose))
                v.Burst(Blow(f,pose,out float under),under,v.Body.TransformPoint(v.Hull.center));
            v.ImpactTick=pose.DamageTick;
            // Every round and every blast shoves the hull, whether or not it gets through.
            foreach (var (push,point) in v.Struck)
                v.RideVelocity+=v.Shove(push,point,Braked(),pose.Dead ? VehicleRig.WreckRoom : float.PositiveInfinity);
            changing|=v.Struck.Count>0;
            v.Struck.Clear();
            if (pose.Dead && dt>0 && !v.DiscoveredWreck) v.RideVelocity+=FieldEffects.Thrust(v,pose.LoadedSideLoss,f.Phase,age,dt);
            if (dt>0 && v.Axles.Length>0)
            {
                // Springs can lag the road, but the body cannot roll through its stops.
                var offset=ride-v.Bed;
                float stop=v.Stop(offset);
                if (stop<1)
                {
                    ride=v.Bed+offset*stop;
                    v.RideVelocity*=stop;
                }
            }
            v.Pitching=ride.x;
            v.Sway=ride.y;
            v.Heave=ride.z;
            v.AtRest=(ride-target).sqrMagnitude+v.RideVelocity.sqrMagnitude<=1e-6f && v.SkidAge>=v.SkidTime;
            height+=v.Heave;
            return changing;
        }

        float Hold(VehicleRig v,Vector2 at)
        {
            var soil=Laws.SoilAt(game.Map,at);
            return Laws.Grip(soil,v.Spec.Contact(soil,v.Load).Pressure);
        }

        // A burst the player sees rocks every hull in its reach, hurt or not. Effects reports each shell, bomb and drone once.
        internal void Rock(BlastCharge charge,Vector3 at)
        {
            foreach (var body in groups)
                foreach (var f in body) Feel(f);
            foreach (var f in sightings.Values) Feel(f);

            void Feel(Figure f)
            {
                if (f is { Shown:true, Placed:true, Vehicle:{} v }) v.Strike(charge,at);
            }
        }

        // The hulls in the picture whose skin is so close to a point, for what flies over them there.
        internal void Near(Vector3 at,float reach,List<(VehicleRig hull,float far)> found)
        {
            found.Clear();
            foreach (var body in groups)
                foreach (var f in body) Look(f);
            foreach (var f in sightings.Values) Look(f);

            void Look(Figure f)
            {
                if (f is not { Shown:true, Placed:true, Vehicle:{ Rotor:null } v }) return;
                float far=Vector3.Distance(at,v.Body.TransformPoint(v.Hull.ClosestPoint(v.Body.InverseTransformPoint(at))));
                if (far<reach) found.Add((v,far));
            }
        }

        // Which way a blow pushes the hull, and how hard against the recoil of a 120 mm round.
        Vector3 Blow(Figure f,in Motion pose,out float load)
        {
            load=pose.ImpactWeapon switch { Weapon.Cannon=>.7f, Weapon.Launcher=>VehicleRig.MissileLoad, Weapon.Autocannon=>.04f,
                Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun or Weapon.MountedGun=>0 };
            if (pose.ImpactDirection!=Vector2.zero) return pose.ImpactDirection.World(0);
            // Nothing struck it from a side: a mine or a shell went off underneath, on top or close by.
            if (pose.ImpactWeapon==Weapon.Cannon) load=VehicleRig.HeavyLoad;
            int burst=BurstOn(f,pose);
            if (burst<0) return Vector2.Perpendicular(f.Phase>.5f ? pose.Facing : -pose.Facing).World(0);
            // Only the heavy ones carry a pressure wave. A drone or a mortar bomb has a fifth of that.
            var shell=Shells[burst];
            load=VehicleRig.Share(shell.Charge);
            return Clear(f,pose,shell).normalized;
        }

        IReadOnlyList<Shell> Shells => RevealEnemies ? game.AllShells : game.Shells;
        static Vector3 Clear(Figure f,in Motion pose,in Shell shell) => pose.Position.World(f.GroundHeight+1.2f)-shell.Landing;

        bool MineUnder(in Motion pose)
        {
            var rounds=GrenadePoses;
            for (int i=rounds.Count-1;i>=0;i--)
            {
                var round=rounds[i];
                if (round.Explosion==pose.DamageTick && round.HeavyGround &&
                    (round.Landing.Ground()-pose.Position).sqrMagnitude<=Skirmish.Minefields.Radius*Skirmish.Minefields.Radius) return true;
            }
            return false;
        }

        // The shell, bomb or drone in sight that did the latest harm, or -1.
        int BurstOn(Figure f,in Motion pose)
        {
            var shells=Shells;
            for (int i=shells.Count-1;i>=0;i--)
                if (shells[i].Explosion==pose.DamageTick && (shells[i].Burst || RevealEnemies) &&
                    Clear(f,pose,shells[i]).sqrMagnitude<=8*8) return i;
            return -1;
        }

        // Metres of road to a metre on the map where it rises this much in one.
        internal static float SlopeLength(float grade) => Mathf.Sqrt(1+grade*grade);

        internal static void RollTracks(VehicleRig v,float travel,float turn)
        {
            // On a skid turn one run can reverse even while advancing.
            float arc=turn*v.Track;
            var run=new Vector2(travel-arc,travel+arc);
            v.Roll=Wrap(v.Roll-run*(Mathf.Rad2Deg/v.Radius));
            // The Bradley carries two more shoes on its left track.
            v.Run=new Vector2(Mathf.Repeat(v.Run.x+run.x,v.LeftRun.Length),
                              Mathf.Repeat(v.Run.y+run.y,v.RightRun.Length));
            v.EndRoll=Wrap(v.EndRoll-run*(Mathf.Rad2Deg/v.LeftRun.DriveRadius));
            v.TracksDirty=true;

            static Vector2 Wrap(Vector2 degrees) => new(Mathf.Repeat(degrees.x,360),Mathf.Repeat(degrees.y,360));
        }

        internal static void RollTyres(VehicleRig v,float steer,float travel,float lateral,float turn)
        {
            // All steering axes intersect at one turn centre on the line
            // through the fixed axle or the centre of the rear bogie.
            float curvature=steer==0 ? 0 : Mathf.Tan(steer*Mathf.Deg2Rad)/(v.RearCentre-v.Front);
            float chord=turn==0 ? 0 : 2*Mathf.Sin(turn*.5f);
            for (int i=0;i<v.Tyres.Length;i++)
            {
                ref var tyre=ref v.Tyres[i];
                var axle=v.Axles[i];
                float angle=axle.z<0 && curvature!=0 ?
                    Mathf.Atan2(curvature*(v.RearCentre-axle.z),1+curvature*axle.x) : 0;
                float path=travel+chord*axle.x;
                // Project the patch displacement onto the rolling direction;
                // sideways scrub does not spin the tyre.
                if (tyre.Lock!=0 || angle!=0)
                {
                    float mid=(tyre.Lock+angle)*.5f;
                    path=path*Mathf.Cos(mid)-(lateral+chord*axle.z)*Mathf.Sin(mid);
                }
                tyre.Lock=angle;
                tyre.Spin=Mathf.Repeat(tyre.Spin-path*Mathf.Rad2Deg/v.Radius,360);
            }
        }

        // Lift off the compression stop. In a hollow, only lower the body
        // if even the highest wheel would hang at full extension.
        internal static float BodyLift(System.ReadOnlySpan<float> levels,float stroke)
        {
            float high=levels[0];
            for (int i=1;i<levels.Length;i++) high=Mathf.Max(high,levels[i]);
            return high-Mathf.Clamp(high,-stroke,stroke);
        }

        void RunningGear(Figure f,Quaternion chassis)
        {
            var v=f.Vehicle;
            if (v.Axles.Length==0) return;
            var origin=f.DisplayPoint;
            var normal=f.GroundTilt*Vector3.up;
            var up=chassis*Vector3.up;
            var map=game.Map;
            bool rough=map.NearExcavation(origin.Ground(),Mathf.CeilToInt(Mathf.Max(v.Rear,-v.Front)+v.Track+v.Radius));
            if (v.LeftRun!=null)
            {
                int count=v.Travel.Length/2;
                v.LeftRun.Ground(map,origin,chassis,v.PrintWidth,rough,new System.Span<float>(v.Travel,0,count));
                v.RightRun.Ground(map,origin,chassis,v.PrintWidth,rough,new System.Span<float>(v.Travel,count,count));
                float lift=BodyLift(v.Travel,v.Stroke*up.y);
                for (int i=0;i<v.Travel.Length;i++) v.Travel[i]=(v.Travel[i]-lift)/up.y;
                MoveBody(lift);
                v.TracksDirty=true;
                return;
            }
            for (int i=0;i<v.Wheels.Length;i++)
            {
                ref var tyre=ref v.Tyres[i];
                var axle=chassis*(tyre.Lock==0 ? Vector3.right : new Vector3(Mathf.Cos(tyre.Lock),0,-Mathf.Sin(tyre.Lock)));
                v.Travel[i]=Footing.SeatTyre(map,origin+chassis*v.Axles[i],axle,
                    normal,up,v.RollingRadius(i),out tyre.Contact,out tyre.Run,v.PrintWidth,rough);
                tyre.Travel=v.Travel[i];
            }
            PlaceWheels();
            if (!rough) return;

            // Axle tilt moves the patch sideways. On the wall of a crater the
            // displaced patch can sit on a different triangle. Seat it again.
            bool seated=true;
            for (int i=0;i<v.Wheels.Length;i++)
            {
                ref var tyre=ref v.Tyres[i];
                float gap=Footing.Surface(map,tyre.Contact.Ground())-tyre.Contact.y;
                v.Travel[i]=tyre.Travel+gap/up.y;
                if (gap>.005f || gap<-.005f && tyre.Travel>-v.Stroke) seated=false;
            }
            if (!seated) PlaceWheels();

            void PlaceWheels()
            {
                float rise=BodyLift(v.Travel,v.Stroke);
                MoveBody(rise*up.y);
                for (int i=0;i<v.Wheels.Length;i++)
                {
                    var pivot=v.Axles[i];
                    ref var tyre=ref v.Tyres[i];
                    float last=tyre.Travel;
                    tyre.Travel=Mathf.Clamp(v.Travel[i]-rise,-v.Stroke,v.Stroke);
                    if (v.Beams.Length>0 && pivot.z>=0) continue;
                    tyre.Contact+=up*(tyre.Travel-last)+Vector3.up*(rise*up.y);
                    var local=Quaternion.Euler(i==v.Flat ? 0 : tyre.Spin,tyre.Lock*Mathf.Rad2Deg,0);
                    pivot.y+=tyre.Travel;
                    v.Wheels[i].SetLocalPositionAndRotation(pivot,local);
                }
                foreach (var (left,right) in v.Beams) v.SeatBeam(left,right,chassis,f.DisplayPoint);
            }

            void MoveBody(float lift)
            {
                f.DisplayPoint.y+=lift;
                v.Heave+=lift;
                if (lift*v.RideVelocity.z<0) v.RideVelocity.z=0;
            }
        }

        readonly List<Figure> activeTracks=new();

        void ReleaseIdleTracks()
        {
            double now=Time.unscaledTimeAsDouble;
            for (int i=activeTracks.Count-1;i>=0;i--)
            {
                var f=activeTracks[i];
                var v=f.Vehicle;
                if (v.TrackDeadline>now) continue;
                activeTracks.RemoveAt(i);
                if (f.Body) ReleaseTracks(f);
            }
        }

        static void ReleaseTracks(Figure f)
        {
            var v=f.Vehicle;
            v.TrackDeadline=0;
            SetTrackDetail(f,false);
            f.RememberMaterials();
            v.LeftRun.ReleaseSkin(f.Renderers);
            v.RightRun.ReleaseSkin(f.Renderers);
            // Destroy completes at the end of the frame, even with multiple display passes.
            v.RestoreTracksAt=Time.frameCount+1;
        }

        static void SetTrackDetail(Figure f,bool detailed)
        {
            var v=f.Vehicle;
            if (detailed==v.DetailedTracks) return;
            v.DetailedTracks=detailed;
            foreach (var part in f.Renderers)
            {
                if (part.transform.IsChildOf(v.TrackFrame)) part.enabled=detailed;
                else if (part.transform==v.DistantGear) part.enabled=!detailed;
            }
            v.TracksDirty=true;
        }

        void DrawTracks(Figure f)
        {
            var v=f.Vehicle;
            if (v.Wreck || v.LeftRun==null) return;
            // Keep the live belt until a link and its gap occupy less than two pixels.
            bool detailed=v.LooseRun!=null || v.Pitch>=2*levels.PixelAt(f.DisplayPoint);
            if (detailed && v.LeftRun.Skinned)
            {
                if (v.RestoreTracksAt!=0)
                {
                    if (Time.frameCount<v.RestoreTracksAt) return;
                    var left=v.LeftRun.RestoreSkin(f.Renderers,f.Original);
                    var right=v.RightRun.RestoreSkin(f.Renderers,f.Original);
                    if (f.Opacity<1) { Skin(left,Thin(left.sharedMaterial)); Skin(right,Thin(right.sharedMaterial)); }
                    PaintWear(f,f.Opacity);
                    v.RestoreTracksAt=0;
                }
                if (v.TrackDeadline==0) activeTracks.Add(f);
                v.TrackDeadline=Time.unscaledTimeAsDouble+10;
            }
            SetTrackDetail(f,detailed);
            if (!detailed || !v.TracksDirty) return;
            int count=v.Travel.Length/2;
            v.LeftRun.Seat(new System.ReadOnlySpan<float>(v.Travel,0,count));
            v.RightRun.Seat(new System.ReadOnlySpan<float>(v.Travel,count,count));
            if (v.LeftRun!=v.LooseRun || v.LeftRun.Fitting) v.LeftRun.Draw(v.Run.x,v.Roll.x,v.EndRoll.x,v.Slack.x);
            if (v.RightRun!=v.LooseRun || v.RightRun.Fitting) v.RightRun.Draw(v.Run.y,v.Roll.y,v.EndRoll.y,v.Slack.y);
            v.LooseRun?.Derail(game.Map,v.PrintWidth,v.Backing);
            v.TracksDirty=false;
        }
    }
}
