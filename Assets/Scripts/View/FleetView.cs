using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal const float VehicleLift=.026f;
        readonly List<(Profile model,Preview ghost)> arrivals=new();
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
        Preview Arrival(int index,Profile model)
        {
            int slot=index;
            while (slot<arrivals.Count && arrivals[slot].model!=model) ++slot;
            if (slot==arrivals.Count)
            {
                var ghost=Translucent(model.ModelFor(game.Own.Faction),model);
                foreach (var r in ghost.Parts)
                    if (!EmptyChassisPart(r.name)) r.enabled=false;
                arrivals.Add((model,ghost));
            }
            var item=arrivals[slot];
            if (slot!=index)
            {
                arrivals[slot]=arrivals[index];
                arrivals[index]=item;
            }
            if (!item.ghost.Body.gameObject.activeSelf) item.ghost.Body.gameObject.SetActive(true);
            return item.ghost;
        }

        internal void ShowArrivals(FieldGame play)
        {
            var heading=Quaternion.LookRotation(-play.AimHeading.World(0));
            int count=0;
            for (int i=0;i<play.Selection.Count;i++)
            {
                var group=play.Selection[i];
                if (group.Stats.Human) continue;
                var at=game.MoveGoal(play.MoveSlot(i,play.AimPoint,play.AimHeading));
                var ghost=Arrival(count++,group.Stats);
                // The terrain bed is fixed, but another unit can block the order during a drag.
                if (!ghost.Placement.at.Ground().Equals(at) || !ghost.Placement.turn.Equals(heading))
                {
                    var point=at.World(game.Map.Natural(at)+VehicleLift);
                    ghost.Placement=(point,heading,1,0);
                    ghost.Body.SetPositionAndRotation(point,VehicleTilt(at)*heading);
                }
                Tint(ghost,game.CanOrder(group) && game.Map.PassableGoal(at,group.Stats.Travel));
            }
            while (ArrivalCount>count) ArrivalBody(--ArrivalCount).gameObject.SetActive(false);
            ArrivalCount=count;
        }

        Quaternion VehicleTilt(Vector2 at)
        {
            var map=game.Map;
            float x=map.Natural(at+Vector2.left)-map.Natural(at+Vector2.right);
            float z=map.Natural(at+Vector2.down)-map.Natural(at+Vector2.up);
            return Quaternion.FromToRotation(Vector3.up,new Vector3(x,2,z).normalized);
        }

        readonly Dictionary<string,VehicleLayout> chassis=new();

        VehicleLayout Chassis(string asset)
        {
            if (!chassis.TryGetValue(asset,out var layout))
                chassis.Add(asset,layout=new VehicleLayout(Prefab(asset).transform,asset));
            return layout;
        }

        // Measure the untouched prefab once. Different factions can have
        // different hulls and running gear even when the role is the same.
        internal sealed class VehicleLayout
        {
            public readonly Bounds Hull;
            public readonly (Bounds Box,int Joint)[] Plates;
            public readonly Vector3 Tip;
            public readonly int[] Wheels,Hubs;
            public readonly int Shoes;
            public readonly float BoomSide, WheelTrack;

            public VehicleLayout(Transform body,string asset)
            {
                var wheels=new List<int>();
                var hubs=new List<int>();
                string boom=asset+"_Boom", pad=asset+"_PadL";
                for (int i=0;i<body.childCount;i++)
                {
                    var joint=body.GetChild(i);
                    string name=joint.name;
                    if (name.Contains("_Wheel")) wheels.Add(i);
                    else if (name.Contains("_Roll")) hubs.Add(i);
                    else if (name.StartsWith(pad,System.StringComparison.Ordinal)) Shoes++;
                    else if (name==boom) BoomSide=joint.localPosition.x-body.Find(asset+"_Cab").localPosition.x;
                }
                Wheels=wheels.ToArray();
                Hubs=hubs.ToArray();
                if (Wheels.Length>0 || Hubs.Length>0)
                    WheelTrack=Mathf.Abs(body.GetChild(Wheels.Length>0 ? Wheels[0] : Hubs[0]).localPosition.x);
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
                    // Both detail levels use the same sliding mesh. Its front
                    // face is local -Z, even on off-centre turret mounts.
                    if (part==emitter) Tip=new Vector3(b.center.x,b.center.y,b.min.z);
                    var joint=filter.transform;
                    for (int c=0;c<8;c++)
                    {
                        var corner=body.InverseTransformPoint(joint.TransformPoint(
                            b.center+Vector3.Scale(b.extents,new Vector3((c&1)==0 ? -1 : 1,(c&2)==0 ? -1 : 1,(c&4)==0 ? -1 : 1))));
                        extent.Encapsulate(corner);
                        if (!chassis) continue;
                        if (!found) hull.center=corner;
                        hull.Encapsulate(corner);
                        found=true;
                    }
                }
                Hull=found ? hull : extent;
                Plates=BindPlates(body,asset,Wheels);
            }
        }

        // All pivots are authored in vehicle space. Link the moving subtrees
        // once, before the model is moved, scaled or given its unit name.
        internal sealed class VehicleRig
        {
            public readonly Transform Turret, Cab, Boom, Stick, Bucket, Cargo, Canopy, Gate, LeftDoor, RightDoor;
            public readonly Transform Cradle, Emitter;
            readonly Transform step, bow, mast, distantGear;
            Vector2 mastTilt,mastRate;
            float mastFold;
            readonly Vector3 bowTravel, cabPivot, boomPivot, stickPivot, bucketPivot;
            public readonly Vector3 TailLight, LoadingLight, RoofLight;
            public readonly int Livery;
            readonly Vector3 extended, tip;
            readonly (int Tick,Vector3 Point)[] launches;
            public Vector3 Muzzle => Emitter.TransformPoint(tip);
            public Vector3 Bore => -Emitter.forward;
            public float Elevation;
            internal float GunStroke;
            internal Quaternion ChassisRotation;
            public readonly Transform TrackFrame, LeftBelt, RightBelt, Debris, Breach;
            public readonly Transform[] Wheels, Hubs;
            public readonly TrackRun LeftRun, RightRun;
            public struct Tyre
            {
                public float Lock, Spin;
                public Vector3 Contact, Run;
            }
            public readonly Vector3[] Axles;
            public readonly Tyre[] Tyres;
            public readonly WheelBed Support;
            public float AxleMoment => Support.Longitudinal;
            public readonly float RearCentre, PrintWidth;
            public readonly float PitchGain, RollGain, RideRate;
            readonly Ram liftRam, reachRam, curlRam;
            readonly float boomLength, stickLength, restBend;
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
            public int BedCuts=-1;
            public bool Backing;
            public float ForwardSpeed => Backing ? -Speed : Speed;
            public float Brake, YawRate, Load, Heave, LastPhase, Spill, DigCycle;
            public Vector3 RideVelocity, Bed;
            public readonly FieldEffects.TyrePuff[] Dust;
            public float DustUntil, SampleStep;
            public Vector2 TravelStep, FacingStep;
            public bool Rolling => TravelStep.sqrMagnitude>0 || FacingStep.sqrMagnitude>0;
            public Vector2 PatchStep(float x,float z) => TravelStep+Vector2.Perpendicular(FacingStep)*x-FacingStep*z;
            public readonly FieldEffects.ExhaustPath Exhaust=new();
            // Negative and positive local X respectively. The model faces -Z.
            public Vector2 Roll, EndRoll, Run;
            public bool TracksDirty;
            bool tracksOffset;
            public SnowTrail LeftTrail, RightTrail;
            const float deployRate=1.3f, coverRate=1.72f;
            public float Stopped, Work, Yaw, LastYaw, Sunk, Cover, CargoBlend;
            enum ArmPose { Stowed, Pad, Trench }
            ArmPose armPose;
            float stroke;
            bool freightAboard;
            public bool Latched, FreightChanged;
            public FreightLift Lift;
            public FieldEffects.TumblingPiece[] Fragments;
            public int WreckTick=-1, ImpactTick=-1;
            public bool DiscoveredWreck;
            public bool Settled;
            public Color Tint=Color.white;

            public readonly VehicleSpec Spec;
            public readonly BatteryRig Battery;

            public VehicleRig(Transform body,string model,string asset,VehicleLayout layout=null,int livery=1,BatteryRig battery=null)
            {
                Body=body;
                Livery=livery;
                Battery=battery;
                layout??=new VehicleLayout(body,asset);
                Hull=layout.Hull;
                Spec=battery?.Spec ?? VehicleLibrary.For(asset);
                Plates=new (Bounds,Transform)[layout.Plates.Length];
                for (int i=0;i<Plates.Length;i++)
                {
                    var (box,joint)=layout.Plates[i];
                    var part=joint<0 ? body : body.GetChild(joint);
                    Plates[i]=battery!=null && !part.gameObject.activeSelf ?
                        (battery.Deck.sharedMesh.bounds,battery.Deck.transform) : (box,part);
                }
                tip=layout.Tip;
                // Resolve sibling indices on the clone before reparenting.
                Transform[] Bind(int[] indices)
                {
                    if (indices.Length==0) return System.Array.Empty<Transform>();
                    var parts=new Transform[indices.Length];
                    for (int i=0;i<indices.Length;i++) parts[i]=body.GetChild(indices[i]);
                    return parts;
                }
                Wheels=Bind(layout.Wheels);
                Hubs=Bind(layout.Hubs);
                // Fixed lamps sit just outside the exported lens faces.
                bool rival=asset.StartsWith("Rival",System.StringComparison.Ordinal);
                bool free=asset.StartsWith("Free",System.StringComparison.Ordinal);
                if (model=="Ambulance")
                    RoofLight=new Vector3(.619f,rival ? 2.775f : 3.11f,-1.352f);
                TailLight=model switch
                {
                    "Hauler" or "FieldBus"=>new Vector3(.95f,1,4.29f),
                    "Warden" when free=>new Vector3(1,1.48f,3.86f),
                    "IFV" when rival=>new Vector3(1.191f,1.327f,2.903f),
                    "IFV"=>new Vector3(1.115f,1.94f,2.79f),
                    "Warden"=>new Vector3(.97f,1.319f,2.58f),
                    "AFV"=>new Vector3(.932f,1.445f,2.821f),
                    "Tank" when rival=>new Vector3(1.376f,1.145f,3.278f),
                    "Tank"=>new Vector3(1.27f,1.355f,3.7f),
                    _=>new Vector3(.91f,.98f,2.79f)
                };
                // Only the carriers have separate amber lenses. The truck
                // flashes the same red pair it uses for braking.
                LoadingLight=model!="IFV" ? TailLight : rival
                    ? new Vector3(1.307f,1.327f,2.877f) : new Vector3(1.29f,1.94f,TailLight.z);
                (PitchGain,RollGain,RideRate,PrintWidth)=Spec.Ride;
                Axles=new Vector3[Wheels.Length>0 ? Wheels.Length : Hubs.Length];
                if (Wheels.Length>0)
                {
                    Tyres=new Tyre[Wheels.Length];
                    for (int i=0;i<Wheels.Length;i++) Axles[i]=Wheels[i].localPosition;
                    Radius=Mathf.Clamp(Axles[0].y,.4f,.8f);
                    Track=layout.WheelTrack;
                }
                else if (Hubs.Length>0)
                {
                    // Reuse the empty spec marker after reading its dimensions.
                    // Keep the distant mesh separate from the detailed renderers.
                    TrackFrame=body.Find(asset+"_TrackSpec");
                    var dimensions=TrackFrame.localPosition;
                    TrackFrame.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                    distantGear=body.Find(asset+"_Running_LOD1");
                    Pitch=Mathf.Abs(dimensions.x);
                    Radius=dimensions.y;
                    for (int i=0;i<Hubs.Length;i++) Axles[i]=Hubs[i].localPosition;
                    Track=Mathf.Abs(Axles[0].x);
                    var a=new TrackRun(TrackFrame,asset,"L",Hubs.Length/2,layout.Shoes+1,Pitch,dimensions.z);
                    var b=new TrackRun(TrackFrame,asset,"R",Hubs.Length/2,layout.Shoes+1,Pitch,dimensions.z);
                    LeftBelt=a.Belt;
                    RightBelt=b.Belt;
                    (LeftRun,RightRun)=LeftBelt.localPosition.x<0 ? (a,b) : (b,a);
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
                    Support=new WheelBed(Axles);
                    Dust=new FieldEffects.TyrePuff[8];
                }

                Transform Part(string suffix,Transform parent=null)
                {
                    var joint=body.Find(asset+"_"+suffix);
                    if (!joint) return null;
                    if (parent) joint.SetParent(parent,true);
                    var detail=body.Find(asset+"_"+suffix+"_Detail");
                    if (detail) detail.SetParent(joint,true);
                    return joint;
                }

                if (battery==null)
                {
                    Turret=Part("Turret");
                    Cargo=Part("Freight");
                    Canopy=Part("Canopy");
                    bow=Part("Bow_Detail");
                    if (bow) bowTravel=bow.localPosition-Canopy.localPosition;
                }
                if (Turret)
                {
                    Cradle=Part("Cradle",Turret);
                    Emitter=Part("Emitter",Cradle);
                    extended=Emitter.localPosition;
                    launches=new (int,Vector3)[Shot.RetentionTicks+1];
                    System.Array.Fill(launches,(-1,Vector3.zero));
                }
                Cab=Part("Cab");
                Boom=Part("Boom",Cab);
                Stick=Part("Stick",Boom);
                Bucket=Part("Bucket",Stick);
                if (Bucket)
                {
                    Debug.Assert(Cab.parent==Body);
                    cabPivot=Cab.localPosition;
                    boomPivot=Boom.localPosition;
                    stickPivot=Stick.localPosition;
                    bucketPivot=Bucket.localPosition;
                    boomLength=stickPivot.magnitude;
                    stickLength=bucketPivot.magnitude;
                    restBend=Vector3.Angle(stickPivot,bucketPivot);
                    liftRam=Hydraulic("Lift",Cab,Boom);
                    reachRam=Hydraulic("Reach",Boom,Stick);
                    curlRam=Hydraulic("Curl",Stick,Bucket);
                }
                Ram Hydraulic(string name,Transform baseLink,Transform movingLink) =>
                    new(Part(name+"Ram_Detail",baseLink),Part(name+"Rod_Detail",movingLink));
                Gate=Part("Gate");
                mast=Part("Mast");
                LeftDoor=Part("DoorL");
                RightDoor=Part("DoorR");
                step=Part("Step_Detail");
                Debris=Part("Debris");
                Breach=Part("Breach",Cab);
                Debris.gameObject.SetActive(false);
                Breach.gameObject.SetActive(false);
            }

            internal float CornerTravel(Vector3 offset,float end=0,float side=0) => Mathf.Abs(offset.z)+Mathf.Deg2Rad*(
                Mathf.Abs(offset.x)*(Mathf.Max(Rear,-Front)+end)+Mathf.Abs(offset.y)*(Track+side));

            // Let the hull rock past the arm stops without driving the whole
            // run through the ground. Keep the fitted road slope and heading.
            internal void RockTracks(Quaternion road,Vector3 ride,bool hit)
            {
                if (!hit && !tracksOffset) return;
                if (hit!=tracksOffset) TracksDirty=true;
                if (!TracksDirty) return;
                tracksOffset=hit;
                if (hit)
                {
                    var offset=ride-Bed;
                    var origin=Body.position-Vector3.up*offset.z;
                    // The rigid distant mesh has no arms to take up any travel.
                    distantGear.SetPositionAndRotation(origin+Vector3.up*VehicleLift,road*Quaternion.Euler(Bed.x,0,Bed.y));
                    // Include the roller radius and outer shoe edge beyond the hub centres.
                    float travel=CornerTravel(offset,Radius,PrintWidth);
                    if (travel>LeftRun.Stroke)
                    {
                        var shift=offset*(LeftRun.Stroke/travel);
                        TrackFrame.SetPositionAndRotation(origin+Vector3.up*shift.z,
                            road*Quaternion.Euler(Bed.x+shift.x,0,Bed.y+shift.y));
                        return;
                    }
                }
                else distantGear.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                TrackFrame.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            }

            // One departure per tick per rig. A burst can start its next
            // stroke while an earlier round is still being drawn.
            internal bool HasLaunch(int tick) =>
                launches!=null && tick>=0 && launches[tick%launches.Length].Tick==tick;
            internal Vector3 LaunchAt(int tick) => launches[tick%launches.Length].Point;

            internal void Recoil(int tick,float stroke)
            {
                if (GunStroke!=stroke)
                {
                    GunStroke=stroke;
                    Emitter.localPosition=extended+Vector3.forward*stroke;
                }
                // Only the flash follows the moving end after this frame.
                RememberLaunch(tick);
            }

            internal void RememberLaunch(int tick)
            {
                if (tick>=0 && launches!=null && !HasLaunch(tick)) launches[tick%launches.Length]=(tick,Muzzle);
            }

            // Each excavator carries its beacon on the side opposite the boom.
            public Vector3 CabLight => Cab.TransformPoint(new Vector3(-Mathf.Sign(boomPivot.x)*1.19f,2.34f,.016f));
            public Vector3 BucketEdge => Bucket.TransformPoint(new Vector3(0,-.94f,.82f));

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

            float Arm(float yaw,float raise,float bend,float curl,float travel,float dt=0)
            {
                var target=Quaternion.AngleAxis(yaw,Vector3.up);
                // A new cut can be on the opposite side without a duty change.
                // Keep the linkage together during a half-turn over one stroke.
                var cab=Cab.localRotation;
                float sweep=Quaternion.Angle(cab,target);
                float limit=Spec.Slew*dt;
                if (dt>0 && sweep*travel>limit) travel=limit/sweep;
                Cab.localRotation=Quaternion.Slerp(cab,target,travel);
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
                // The cab slews about the chassis centre, but the boom is mounted
                // off-centre. Keep that lateral offset when aiming the wrist.
                var local=Body.InverseTransformPoint(target)-cabPivot;
                var pivot=boomPivot;
                float forward=Mathf.Sqrt(Mathf.Max(0,local.x*local.x+local.z*local.z-pivot.x*pivot.x));
                // Stop short of the tracks if the vehicle crosses its own cut.
                var aim=new Vector3(pivot.x,local.y,-Mathf.Max(3.8f,forward));
                float yaw=Vector2.SignedAngle(local.Ground(),aim.Ground());
                var reach=aim-pivot;
                // Fold the rigid stick to the required length, then lift the
                // whole linkage onto the target. Pin travel limits also keep
                // unreachable cuts from pulling the pistons out of the rams.
                float cosine=(reach.sqrMagnitude-boomLength*boomLength-stickLength*stickLength)/(2*boomLength*stickLength);
                float bend=Mathf.Clamp(restBend-Mathf.Acos(Mathf.Clamp(cosine,-1,1))*Mathf.Rad2Deg,-58,35);
                var wrist=stickPivot+Quaternion.AngleAxis(bend,Vector3.right)*bucketPivot;
                float raise=Mathf.Clamp(Vector3.SignedAngle(wrist,reach,Vector3.right),-29,32);
                return Arm(yaw,raise,bend,Mathf.Clamp(pitch-raise-bend,-52,66),travel,dt);
            }

            internal static Vector3 PadRake(float side,float curl,float swing) =>
                Quaternion.Euler(0,32*swing-9,0)*new Vector3(side,0,-6.65f+1.25f*curl);

            void Dig(in Motion pose,float dt,Battlefield map,float travel)
            {
                // Start with an empty scoop. Curl into the cut, lift clear
                // of the lip, slew to the spoil bank and tip before returning.
                DigCycle=Mathf.Repeat(DigCycle+dt/4.5f,1);
                float Ramp(float a,float b) => Mathf.SmoothStep(0,1,(DigCycle-a)/(b-a));
                float lift=Ramp(.24f,.53f)-Ramp(.8f,1);
                float swing=Ramp(.42f,.65f)-Ramp(.72f,.96f);
                float curl=Ramp(.09f,.32f)-Ramp(.61f,.76f);
                Vector2 cut;
                if (pose.BucketOffset is Vector2 offset)
                    cut=pose.Position+offset+Vector2.Perpendicular(offset.normalized)*(1.86f*swing);
                else
                {
                    // On a building pad rake a strip toward the tracks.
                    cut=Body.TransformPoint(PadRake(boomPivot.x,curl,swing)).Ground();
                }
                // A long slew can outlast the nominal deployment stroke.
                float moved=MoveBucket(cut.World(map.Natural(cut)+.74f+1.68f*lift),12-53*curl+16*swing,travel,dt);
                Work=Mathf.Lerp(Work,1,moved);
                Spill=Mathf.SmoothStep(0,1,Work)*(Ramp(.64f,.71f)-Ramp(.75f,.84f));
            }

            // Consume this frame's share of the remaining stroke from the
            // actual joints. A new cut can interrupt a fold at any angle.
            void Excavator(in Motion pose,float dt,Battlefield map,bool placed,bool service,float step)
            {
                if (placed && dt<=0) return;
                var target=!service ? ArmPose.Stowed : pose.BucketOffset.HasValue ? ArmPose.Trench : ArmPose.Pad;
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
                    Arm(0,5,0,0,share);
                }
            }

            void Transfer(in Motion pose,float dt,bool placed,float collapse)
            {
                float previousCover=Cover;
                float target=pose.Loaded && !pose.Transferring ? 1 : 0;
                if (pose.Dead) Cover*=1-collapse;
                else if (Lift is { Active:true }) Cover=Lift.Stop.Pose.Cover;
                else Cover=placed ? Mathf.MoveTowards(Cover,target,dt*coverRate) : target;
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
                else if (pose.Dead) CargoBlend*=1-collapse;
                else if (pose.Loaded || CargoBlend>0 && bow.localPosition.z<=Cargo.localPosition.z)
                    CargoBlend=Mathf.MoveTowards(CargoBlend,load,dt*2*coverRate);
                // A reversal back to the same load is not a second landing.
                if (!placed || Lift!=null || pose.Dead) freightAboard=pose.Loaded;
                FreightChanged=dt>0 && freightAboard!=pose.Loaded && FreightPose.Landed(before,CargoBlend);
                if (FreightChanged) freightAboard=pose.Loaded;
                bool present=CargoBlend>0;
                if (!placed || present!=(before>0))
                {
                    var cargo=Cargo.gameObject;
                    if (cargo.activeSelf!=present) cargo.SetActive(present);
                }
            }

            public void Deploy(Role role,in Motion pose,float dt,float impact,bool placed,Battlefield map)
            {
                float previousImpact=Sunk;
                float collapse=Mathf.InverseLerp(Sunk,1,impact);
                Sunk=impact;
                if (mast)
                {
                    var tilt=mastTilt;
                    float folded=mastFold;
                    // The aerial follows load transfer. A bank under a parked
                    // chassis is already in the body rotation.
                    var target=Vector2.ClampMagnitude(new Vector2(Pitching-Bed.x,Sway-Bed.y)*3.4f,9);
                    if (!placed) mastTilt=mastRate=Vector2.zero;
                    else if (pose.Dead) mastTilt*=1-collapse;
                    else if (!target.Equals(mastTilt) || !mastRate.Equals(Vector2.zero))
                    {
                        for (float time=Mathf.Min(dt,.15f);time>0;time-=1f/90)
                        {
                            float h=Mathf.Min(time,1f/90);
                            mastRate+=((target-mastTilt)*242-9*mastRate)*h;
                            mastTilt+=mastRate*h;
                        }
                    }
                    if (role==Role.Hauler)
                    {
                        float fold=pose.BusDeployed ? 0 : 1;
                        mastFold=placed ? Mathf.MoveTowards(mastFold,fold,dt) : fold;
                    }
                    if (!placed || folded!=mastFold || !tilt.Equals(mastTilt))
                        mast.localRotation=Quaternion.Euler(mastTilt.x-76*Mathf.SmoothStep(0,1,mastFold),0,mastTilt.y);
                }
                if (!Cab && !Gate && !LeftDoor) return;
                float previous=Work;
                if (!pose.Dead)
                {
                    bool stopped=pose.Speed<.08f && pose.Pose!=Duty.Moving;
                    Stopped=stopped ? placed ? Mathf.Min(Stopped+dt,1) : 1 : 0;
                    bool service=pose.Pose==Duty.Working || pose.Transferring && stopped ||
                        Stopped>.7f && role==Role.Ambulance;
                    float advance=dt*deployRate*(stopped || service ? 1 : 2);
                    float deployed=service ? 1 : 0;
                    if (Cab) Excavator(pose,dt,map,placed,service,advance);
                    else if (Lift is { Active:true }) Work=Lift.Stop.Pose.Gate;
                    else Work=placed ? Mathf.MoveTowards(Work,deployed,advance) : deployed;
                }
                else if (Cab)
                {
                    DigCycle=Spill=0;
                    Arm(17,-3,0,23,collapse);
                }
                Latched=placed && dt>0 && !pose.Dead && (Gate || LeftDoor) &&
                    (previous<.87f && Work>=.87f || previous>.075f && Work<=.075f);
                const float stepDown=.27f;
                bool hingesChanged=!placed || impact!=previousImpact || Work!=previous;
                if (hingesChanged && Gate)
                {
                    float open=Lift!=null ? 90 : role==Role.Hauler ? 104 : 88;
                    float travel=role==Role.IFV && LeftDoor ? Work/stepDown : Work;
                    Gate.localRotation=Quaternion.Euler(Mathf.Lerp(open*Hinge(travel),59,impact),0,0);
                }
                if (Cargo) Transfer(pose,dt,placed,collapse);
                if (hingesChanged && LeftDoor)
                {
                    float hand=Mathf.Sign(LeftDoor.localPosition.x);
                    // The IFV's low tailboard clears the twin doors first.
                    float swing=Gate ? Mathf.InverseLerp(stepDown,1,Work) : Work;
                    LeftDoor.localRotation=Quaternion.Euler(0,hand*Mathf.Lerp(112*Hinge(swing*1.24f),57,impact),0);
                    RightDoor.localRotation=Quaternion.Euler(0,-hand*Mathf.Lerp(103*Hinge((swing-.18f)*1.22f),23,impact),0);
                    if (step) step.localRotation=Quaternion.Euler(-90*Hinge((Work-.32f)*1.48f)*(1-impact),0,0);
                }
                if (impact>=1) Work=0;
            }

            // Take up the latch, swing, hit the stop, then settle. A reversal
            // retraces this travel without a one-shot animation to interrupt.
            internal static float Hinge(float travel) =>
                Mathf.SmoothStep(0,1,(travel-.036f)/.84f)+.023f*Stroke(travel,.77f,.869f,.87f,1);
        }

        void Drive(Figure f,Role role,in Motion pose,float phase,float dt,Person gunner)
        {
            var rig=f.Vehicle;
            if (rig.WreckTick>=0 && (!pose.Dead || pose.DamageTick>=0 && pose.DamageTick!=rig.WreckTick))
            {
                // The road service reuses the truck model for a replacement
                // back at the yard. Don't interpolate or print across the map.
                rig.WreckTick=-1;
                rig.Fragments=null;
                rig.DiscoveredWreck=false;
                rig.Settled=f.Placed=false;
                rig.Work=rig.Stopped=rig.Sunk=rig.Sway=rig.Pitching=rig.Steering=0;
                f.LastPrint=0;
                rig.Debris.gameObject.SetActive(false);
                rig.Breach.gameObject.SetActive(false);
            }
            SetHeat(f,pose);
            bool newLoss=pose.Dead && rig.WreckTick<0;
            if (newLoss)
            {
                rig.WreckTick=pose.DamageTick>=0 ? pose.DamageTick : game.Ticks;
                rig.LastYaw=rig.Yaw;
            }
            int eventTick=pose.Dead ? rig.WreckTick : pose.DamageTick;
            float age=Mathf.Max(0,(game.Ticks-Mathf.Max(0,eventTick)+tickFraction)*Skirmish.Step);
            // Seeing the remains for the first time isn't witnessing the blast.
            if (pose.Dead && rig.DiscoveredWreck) age=Mathf.Max(2,age);
            if (rig.Settled)
            {
                // Retain the exact final pose through visibility changes.
                if (f.Wear.Dirty) Opacity(f,f.Opacity,true);
                f.DisplayPoint=f.Body.position;
                footing.Add(game.Map,rig,f.Opacity);
                if (age<FieldEffects.SmokeSeconds)
                    effects.Motor(role,f.DisplayPoint,f.Body.rotation,pose,f.Phase,age,0,rig);
                return;
            }
            // A contact can go missing briefly without losing its figure.
            // Never take a derivative or lay prints across that gap.
            if (rig.Track>0 && !pose.Dead && phase-rig.LastPhase>dt+.01f)
                f.Placed=false;
            rig.LastPhase=phase;
            bool moved=!f.Placed || !f.Point.Equals(pose.Position);
            var last=f.Bearing;
            var heading=pose.Dead && f.Placed ? last : Heading(f,pose.Facing,dt,false);
            if (moved || newLoss)
            {
                var at=pose.Position;
                var map=game.Map;
                f.GroundHeight=f.SampleCuts>=0 && f.SamplePoint.Equals(at) ? f.SampleNatural : map.Natural(at);
                f.GroundTilt=VehicleTilt(at);
            }
            float impact=pose.Dead ? Mathf.SmoothStep(0,1,age/.34f) : 0;
            float sign=f.Phase>.5f ? 1 : -1;
            // A wreck or area effect may have no incoming direction. Only those
            // events use the generic shake. Direct hits load the springs below.
            float shock=eventTick>=0 && age<.46f && pose.ImpactDirection==Vector2.zero ?
                Mathf.Sin(age*29)*(1-age/.46f)*(1-age/.46f) : 0;
            float height=f.GroundHeight+VehicleLift;
            bool hit=age<1 && pose.ImpactDirection!=Vector2.zero;
            bool rolling=GroundRide(f,pose,heading,last,dt,age,hit,ref height);
            // The suspension loads quickly, then rebounds once before settling.
            float recoil=rig.Battery?.Suspension(gunner,game.Ticks+tickFraction) ?? 0;
            bool mounted=Profile.Roster[(int)role].MountedGun;
            if (pose.Firing && !pose.Dead && rig.Spec.Gun is VehicleGun gun)
            {
                float since=(game.Ticks-(pose.ActionUntil-Person.FireGestureTicks)+tickFraction)*Skirmish.Step;
                if (since>=0)
                {
                    bool heavy=role==Role.Tank;
                    float t=since/(mounted ? gun.RecoverySeconds : heavy ? .55f : .31f);
                    float weight=mounted ? gun.Recoil*3 : heavy ? 4.6f : role==Role.IFV ? 2.1f : .85f;
                    // The chassis follows the first sharp impulse, then rocks back more slowly.
                    recoil=weight*Mathf.Sin(t*8.4f)*Mathf.Exp(-t*3.4f)*
                        (1-Mathf.SmoothStep(0,1,(t-.73f)/.27f));
                }
            }
            // A broadside rocks the suspension sideways, not along the road.
            var bearing=gunner!=null ? gunner.Team.Lay : pose.ActionFacing;
            var kick=recoil==0 ? Vector3.zero : Quaternion.Inverse(heading)*bearing.World(0)*recoil;
            float pitch=rig.Pitching+shock*3-2*impact-kick.z;
            float bank=rig.Sway+sign*(4.2f*impact+shock*5)+kick.x;
            if (pose.Dead && age>=.68f) { pitch=-2; bank=sign*4.2f; }
            var road=f.GroundTilt*heading;
            var rotation=road*Quaternion.Euler(pitch,0,bank);
            height-=rig.Battery!=null ? recoil*.024f : Mathf.Abs(recoil)*.019f;
            height+=Mathf.Abs(shock)*.046f-impact*(rig.Wheels.Length==0 ? .115f : .225f);
            // A parked chassis can still steer, fire or take a hit. Test the
            // exact pose we submitted, before Unity normalizes the rotation.
            bool shifted=moved || height!=f.DisplayPoint.y || !rotation.Equals(rig.ChassisRotation);
            f.DisplayPoint=pose.Position.World(height);
            if (shifted || rolling || rig.Sunk!=impact)
                RunningGear(f,rotation,impact);
            if (shifted)
            {
                rig.ChassisRotation=rotation;
                f.Body.SetPositionAndRotation(f.DisplayPoint,rotation);
            }
            if (rig.LeftRun!=null)
                rig.RockTracks(road,new Vector3(pitch,bank,height-f.GroundHeight),hit && !pose.Dead);
            footing.Add(game.Map,rig,f.Opacity);
            if (rig.Battery!=null) rig.Battery.Pose(gunner,game.Ticks+tickFraction,gunner?.Team.Side==game.Viewer,impact);
            else if (rig.Turret && rig.Spec.Gun!=null) Traverse(f,mounted,pose,rotation,phase,dt,impact);
            float cargo=rig.CargoBlend;
            rig.Deploy(role,pose,dt,impact,f.Placed,game.Map);
            if (pose.Dead)
            {
                if (!rig.Debris.gameObject.activeSelf)
                {
                    rig.Breach.gameObject.SetActive(true);
                    rig.Debris.gameObject.SetActive(true);
                }
                rig.Breach.localScale=Vector3.one*Mathf.Lerp(.18f,1,Mathf.Min(impact*2,1));
                rig.Debris.SetPositionAndRotation(pose.Position.World(f.GroundHeight-.014f),f.GroundTilt*heading);
                rig.Debris.localScale=new Vector3(.63f+.37f*impact,1+.48f*Mathf.Sin(impact*Mathf.PI),.68f+.32f*impact);
            }
            var tint=pose.Dead ? Color.Lerp(new Color(.69f,.6f,.49f),new Color(.31f,.31f,.33f),impact)
                : Color.Lerp(Color.white,new Color(.54f,.47f,.39f),pose.Wear);
            if (rig.Tint!=tint || f.Wear.Dirty || cargo!=rig.CargoBlend)
            {
                rig.Tint=tint;
                Opacity(f,f.Opacity,true);
            }
            if (Foley!=null && (rig.Latched || rig.FreightChanged))
            {
                var joint=rig.FreightChanged ? rig.Cargo : rig.Gate ? rig.Gate : rig.LeftDoor;
                Foley.Offer(rig.FreightChanged ? FoleyTone.Freight : FoleyTone.Latch,joint.position,
                    f.Opacity*(rig.FreightChanged ? 1 : .81f),f.Phase);
            }
            effects.Motor(role,f.DisplayPoint,rotation,pose,f.Phase,age,pose.Transferring ? 1 : rig.Work,rig);
            rig.Settled=pose.Dead && age>=.94f;
        }

        void Traverse(Figure f,bool mounted,in Motion pose,Quaternion chassis,float phase,float dt,float impact)
        {
            var v=f.Vehicle;
            if (pose.Dead)
            {
                v.Turret.localRotation=Quaternion.Euler(-7*impact,v.LastYaw+(f.Phase>.5f ? 23 : -23)*impact,6*impact);
                v.Cradle.localRotation=Quaternion.Euler(Mathf.Lerp(v.Elevation,-5,impact),0,0);
                return;
            }
            // Traverse is already rate-limited and interpolated in world space.
            // Undo the rendered chassis rotation, including suspension and tilt.
            var sight=pose.TurretFacing.World(pose.Aiming ? pose.GunSlope : 0);
            var local=Quaternion.Inverse(chassis)*(sight.y==0 ? sight : sight.normalized);
            float yaw=Mathf.Atan2(-local.x,-local.z)*Mathf.Rad2Deg;
            if (!f.Placed || v.Yaw!=yaw) v.Turret.localRotation=Quaternion.Euler(0,yaw,0);
            v.Yaw=yaw;
            float lift=pose.Aiming ? Mathf.Asin(Mathf.Clamp(local.y,-1,1))*Mathf.Rad2Deg :
                2.2f+1.35f*Mathf.Sin(phase*.71f+f.Phase*9);
            if (mounted) lift=Mathf.Max(-5,lift); // Clear the rear deck at full recoil.
            var gun=v.Spec.Gun;
            float elevation=f.Placed ? Mathf.MoveTowards(v.Elevation,lift,dt*gun.Elevation) : lift;
            float stroke=0;
            int tick=-1;
            if (pose.Firing)
            {
                tick=pose.ActionUntil-Person.FireGestureTicks;
                float elapsed=(game.Ticks-tick+tickFraction)*Skirmish.Step;
                float t=Mathf.Clamp01(elapsed/gun.RecoverySeconds);
                stroke=gun.Recoil*Mathf.SmoothStep(0,1,t/.09f)*(1-Mathf.SmoothStep(0,1,(t-.09f)/.91f));
            }
            // The pintle tips up a fraction of a degree without disturbing the next lay.
            if (!f.Placed || elevation!=v.Elevation || mounted && stroke!=v.GunStroke)
                v.Cradle.localRotation=Quaternion.Euler(elevation+(mounted ? stroke*8 : 0),0,0);
            v.Elevation=elevation;
            v.Recoil(tick,stroke);
        }

        internal VehicleRig ShotRig(in Shot shot)
        {
            if (shot.Vehicle<0 || !ShowsLaunch(shot)) return null;
            Figure f;
            if (shot.Side==game.Viewer)
            {
                if (shot.Vehicle>=groups.Count) return null;
                f=groups[shot.Vehicle][0];
            }
            else if (!sightings.TryGetValue(shot.Vehicle,out f) || !CurrentPose(f)) return null;
            var rig=f.Vehicle;
            // At high speed several rounds can cross in a single frame.
            // The pose only carries the last one. Give the others the same
            // visible departure unless we already have their earlier sample.
            if (f.Shown && game.Ticks-shot.Tick<Person.FireGestureTicks) rig?.RememberLaunch(shot.Tick);
            return rig?.HasLaunch(shot.Tick)==true ? rig : null;
        }

        // Fit the support plane through the tyre or track patches, relative to the
        // normal at the vehicle centre. Each axle encounters a rut at its own
        // time. The tyres follow it immediately; the load rides on springs.
        internal readonly struct WheelBed
        {
            readonly Vector3[] axles;
            readonly Vector2 centre;
            readonly float lateral, skew;
            public readonly float Longitudinal;

            public WheelBed(Vector3[] points)
            {
                this=default;
                axles=points;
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

            public Vector3 Fit(Battlefield map,Vector2 at,Quaternion frame,float height)
            {
                float sum=0,fore=0,side=0;
                foreach (var axle in axles)
                {
                    var patch=frame*new Vector3(axle.x,0,axle.z);
                    float surface=Footing.Surface(map,at+patch.Ground());
                    float rise=Mathf.Clamp(surface-height-patch.y,-.18f,.18f);
                    sum+=rise;
                    fore+=rise*(axle.z-centre.y);
                    side+=rise*(axle.x-centre.x);
                }
                // District sidecars have an off-centre third wheel. A two-wheel
                // bike has no lateral span, so keep the terrain bank.
                float determinant=Longitudinal*lateral-skew*skew;
                float roll=determinant>0 ? (Longitudinal*side-skew*fore)/determinant : 0;
                float pitch=Longitudinal>0 ? (skew*roll-fore)/Longitudinal : 0;
                return new Vector3(pitch*Mathf.Rad2Deg,roll*Mathf.Rad2Deg,sum/axles.Length+pitch*centre.y-roll*centre.x);
            }
        }

        // Integrate each shoe independently. On a pivot the inner and outer
        // tracks even run in opposite directions. Don't join separate sightings.
        internal struct SnowTrail
        {
            Vector2 last,heading;
            float travel;
            public void Roll(SnowSurface snow,VehicleRig rig,Vector2 center,Vector2 facing,int side,bool begin)
            {
                var p=center+Vector2.Perpendicular(facing)*(side*rig.Track);
                var delta=p-last;
                var turn=heading-facing;
                // A steering axle can sweep a full stride while the rear
                // hardly moves. Judge the step at both ends of this side.
                const float stride=.19f;
                begin|=delta.sqrMagnitude>36;
                if (!begin && (delta+turn*rig.Front).sqrMagnitude<stride*stride &&
                    (delta+turn*rig.Rear).sqrMagnitude<stride*stride) return;
                float advance=begin ? 0 : Vector2.Dot(delta,(heading+facing).normalized);
                travel=begin ? 0 : travel+advance;
                float width=rig.PrintWidth*2;
                if (rig.Hubs.Length>0)
                {
                    // A pivot scrubs the whole run. On a straight only the
                    // leading edge reaches fresh snow, in either gear.
                    if (begin || heading!=facing || Mathf.Abs(advance)<stride)
                    {
                        float mid=(rig.Front+rig.Rear)*.5f;
                        snow.Stamp(SnowMark.Track,p-facing*mid,facing,width,rig.Rear-rig.Front,
                            begin ? .94f : 1,travel-mid,rig.Pitch);
                    }
                    else
                    {
                        float edge=advance>0 ? rig.Front : rig.Rear;
                        snow.Stamp(SnowMark.Track,(last+p)*.5f-facing*edge,facing,width,
                            Mathf.Abs(advance)+.12f,1,travel-edge-advance*.5f,rig.Pitch);
                    }
                }
                else foreach (var axle in rig.Axles)
                {
                    if (axle.x*side<=0) continue;
                    var patch=p-facing*axle.z;
                    var step=begin ? Vector2.zero : delta+turn*axle.z;
                    float distance=step.magnitude;
                    float signed=Vector2.Dot(step,facing)<0 ? -distance : distance;
                    snow.Stamp(SnowMark.Wheel,patch-step*.5f,signed==0 ? facing : step/signed,width,
                        begin ? .35f : distance+.12f,begin ? .78f : .82f,travel-axle.z-signed*.5f);
                }
                last=p;
                heading=facing;
            }
        }

        // Closed-form spring for both road motion and hits. Impulses can be
        // sampled partway through a frame without advancing the road twice.
        static void Spring(ref Vector3 error,ref Vector3 velocity,float step)
        {
            float decay=Mathf.Exp(-6*step), c=decay*Mathf.Cos(10*step), s=decay*Mathf.Sin(10*step)*.1f;
            var previous=error;
            error=previous*(c+6*s)+velocity*s;
            velocity=velocity*(c-6*s)-previous*(136*s);
        }

        bool GroundRide(Figure f,in Motion pose,Quaternion heading,Quaternion previous,float dt,float age,bool hit,ref float height)
        {
            var v=f.Vehicle;
            bool tracked=v.Hubs.Length>0;
            float speed=pose.Dead ? 0 : pose.Speed;
            float load=pose.Payload*(v.Lift is { Active:true } ? v.Lift.Stop.Pose.Weight : pose.Loaded ? 1 : 0);
            if (!f.Placed)
            {
                v.Exhaust.Clear();
                v.Speed=speed;
                v.Backing=false;
                v.Load=load;
                v.Steering=v.Brake=v.Pitching=v.Sway=v.YawRate=f.LastPrint=0;
                v.RideVelocity=v.Bed=Vector3.zero;
                if (v.DustUntil>0)
                {
                    System.Array.Clear(v.Dust,0,v.Dust.Length);
                    v.DustUntil=0;
                }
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
            if (v.Rolling)
            {
                if (tracked) RollTracks(v,travel,turn);
                // Retain spacing at fast forward; never backfill a teleport.
                const float spacing=.59f;
                var rear=pose.Position-forward.Ground()*v.Rear;
                var trail=v.PatchStep(0,v.Rear);
                float distance=trail.magnitude;
                if (land.Snow==null) f.LastPrint+=distance;
                if (distance>0 && f.LastPrint>=spacing)
                {
                    int count=Mathf.Min(3,(int)(f.LastPrint/spacing));
                    f.LastPrint=Mathf.Repeat(f.LastPrint,spacing);
                    for (int i=0;i<count;i++)
                    {
                        float back=(f.LastPrint+spacing*i)/distance;
                        var at=rear-trail*back;
                        effects.Print(at,Quaternion.Slerp(heading,previous,back),true,v.Track,v.PrintWidth,trail);
                    }
                }
            }

            float response=1-Mathf.Exp(-dt*6);
            // Use the filtered change per second, not the gap between
            // samples, so longer fast-forward frames don't amplify braking.
            float push=dt>0 ? Mathf.Clamp((speed-v.Speed)*response/(6*dt),-1,1) : 0;
            v.Speed=Mathf.Lerp(v.Speed,speed,response);
            v.YawRate=Mathf.Lerp(v.YawRate,dt>0 ? turn/dt : 0,response);
            if (Mathf.Abs(v.YawRate)<.001f) v.YawRate=0;
            v.Brake=Mathf.Lerp(v.Brake,Mathf.Clamp01((-push-.08f)*1.9f),response);
            // The simulation steers in the ground plane. Model forward is
            // local -Z, so a positive rack angle becomes negative Unity yaw.
            float steer=tracked ? 0 : !f.Placed ? -pose.Rack :
                Mathf.MoveTowards(v.Steering,-pose.Rack,dt*WheelSteer.RackRate);
            bool changing=v.Rolling || steer!=v.Steering || v.Load!=load;
            if (!tracked && (v.Rolling || steer!=v.Steering || !f.Placed))
                RollTyres(v,steer,travel,Vector2.Dot(v.TravelStep,Vector2.Perpendicular(mid)),turn);
            v.Steering=steer;
            v.Load=Mathf.MoveTowards(v.Load,load,dt*1.8f);

            // The same chassis and tyres remain visible through every zoom.
            if (!pose.Dead && (!f.Placed || turn!=0 || !pose.Position.Equals(f.Point) || v.BedCuts!=game.Map.Cuts.Count))
            {
                v.Bed=v.Support.Fit(game.Map,pose.Position,f.GroundTilt*heading,f.GroundHeight);
                v.BedCuts=game.Map.Cuts.Count;
                changing=true;
            }

            // A damped spring in pitch, roll and heave. The closed form gives
            // the same settling time at 4x, without frame-dependent integration.
            var target=new Vector3((v.Backing ? -push : push)*2.5f*v.PitchGain,Mathf.Clamp(-v.YawRate*v.ForwardSpeed*1.25f,-4,4)*v.RollGain,0);
            target*=1+.13f*v.Load;
            target+=new Vector3(.39f,0,-.047f)*v.Load;
            if (!pose.Dead) target+=v.Bed;
            var ride=new Vector3(v.Pitching,v.Sway,v.Heave);
            var error=ride-target;
            // Freight lowers the natural frequency and settles more slowly.
            float rate=v.RideRate*(1-.24f*v.Load);
            if (!f.Placed)
            {
                ride=target;
            }
            else if (dt>0 && error.sqrMagnitude+v.RideVelocity.sqrMagnitude>1e-6f)
            {
                Spring(ref error,ref v.RideVelocity,dt*rate);
                ride=target+error;
                changing=true;
            }
            // Add once at contact. Reacquiring an old contact must not replay
            // a hit. Successive hits add to the motion already in the springs.
            if (pose.DamageTick!=v.ImpactTick && pose.DamageTick>=0 && age<=dt+.001f &&
                pose.ImpactDirection!=Vector2.zero && !v.DiscoveredWreck)
            {
                // Push the upper hull along the incoming direction. The longer
                // wheelbase resists pitch more than the track resists roll.
                var local=Quaternion.Inverse(heading)*pose.ImpactDirection.World(0);
                float strength=pose.ImpactWeapon switch
                {
                    Weapon.Cannon => 1,
                    Weapon.Launcher => .9f,
                    Weapon.Autocannon => .54f,
                    Weapon.MountedGun => .046f,
                    _ => .32f
                };
                var impulse=new Vector3(82*local.z,-140*local.x,-1.5f)*strength;
                var shift=Vector3.zero;
                Spring(ref shift,ref impulse,age*rate);
                ride+=shift;
                v.RideVelocity+=impulse;
                changing=true;
            }
            v.ImpactTick=pose.DamageTick;
            if (dt>0 && hit)
            {
                // Limit travel at the most compressed corner. A second hit
                // can reinforce the first without rolling the hull off its gear.
                var travelAtAxle=ride-target;
                float stroke=v.CornerTravel(travelAtAxle);
                const float stop=.30f;
                if (stroke>stop)
                {
                    ride=target+travelAtAxle*(stop/stroke);
                    v.RideVelocity*=stop/stroke;
                }
            }
            v.Pitching=ride.x;
            v.Sway=ride.y;
            v.Heave=ride.z;
            height+=v.Heave;
            return changing;
        }

        internal static void RollTracks(VehicleRig v,float travel,float turn)
        {
            // On a skid turn one run can reverse even while advancing.
            float arc=turn*v.Track;
            var run=new Vector2(travel-arc,travel+arc);
            v.Roll=Wrap(v.Roll-run*(Mathf.Rad2Deg/v.Radius),360);
            v.Run=Wrap(v.Run+run,v.LeftRun.Length);
            v.EndRoll=Wrap(v.EndRoll-run*(Mathf.Rad2Deg/v.LeftRun.Radius),360);
            v.TracksDirty=true;

            static Vector2 Wrap(Vector2 value,float length) =>
                new Vector2(Mathf.Repeat(value.x,length),Mathf.Repeat(value.y,length));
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

        void RunningGear(Figure f,Quaternion chassis,float impact)
        {
            var v=f.Vehicle;
            if (v.LeftRun!=null) v.TracksDirty=true;
            if (v.Wheels.Length==0) return;
            var origin=f.DisplayPoint;
            var normal=f.GroundTilt*Vector3.up;
            var up=chassis*Vector3.up;
            for (int i=0;i<v.Wheels.Length;i++)
            {
                var pivot=v.Axles[i];
                ref var tyre=ref v.Tyres[i];
                var local=Quaternion.Euler(tyre.Spin,tyre.Lock*Mathf.Rad2Deg,0);
                if (impact>0) local=Quaternion.Euler(0,0,Mathf.Sign(pivot.x)*impact*(pivot.z<0 ? 21 : 11))*local;
                pivot.y+=Footing.SeatTyre(game.Map,origin+chassis*pivot,chassis*(local*Vector3.right),
                    normal,up,v.Radius,out tyre.Contact,out tyre.Run);
                v.Wheels[i].SetLocalPositionAndRotation(pivot,local);
            }
        }

        void DrawTracks(VehicleRig v)
        {
            if (v.LeftRun==null || detailForward==Vector3.zero || !v.TracksDirty) return;
            v.LeftRun.Seat(game.Map);
            v.RightRun.Seat(game.Map);
            v.LeftRun.Draw(v.Run.x,v.Roll.x,v.EndRoll.x);
            v.RightRun.Draw(v.Run.y,v.Roll.y,v.EndRoll.y);
            v.TracksDirty=false;
        }
    }
}
