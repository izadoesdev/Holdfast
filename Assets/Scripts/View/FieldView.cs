using System.Collections.Generic;
using UnityEngine;
using Lights = Siltline.Skirmish.Illumination;

namespace Siltline
{
    // Commit paired poses together before the field draws equipment and departures.
    internal sealed class FieldPosePass : MonoBehaviour
    {
        internal FieldView View;
        void LateUpdate() => View?.FinishPoses();
    }

    // The local scene uses direct sight. The command map and status panels
    // continue to use delivered reports, even when a contact leaves sight.
    public sealed partial class FieldView
    {
        // All uniforms bind to the same skeleton. Only the drone operator
        // has the controller reference in addition to rifle and sling.
        internal const string SoldierRig=nameof(Role.Drone);
        const string Ground="Amber Vale";

        readonly Transform root;
        internal readonly Skirmish game;
        internal readonly Landscape land;
        internal readonly GroundSight sight;
        internal SightPreview Forecast => sight.Forecast;
        internal readonly FieldEffects effects;
        internal FieldEffects Effects => effects;
        readonly Footing footing;
        internal int EffectSprites => effects.Sprites;
        internal int FilmClouds => effects.FilmClouds;
        internal void CheckGround()
        {
            land.CheckGround();
            CheckLamps();
        }
        internal int FractureMeshes
        {
            get
            {
                int count=0;
                foreach (var b in buildings.Live) count+=b.Broken.Count;
                return count;
            }
        }
        // How hard this frame's blasts should jolt the view, 0 to 1.
        public float Jolt => effects.Jolt;
        // Wrecks burning now, for the crackle of their fires.
        public IReadOnlyList<(Vector3 At,float Megawatts)> Burning => effects.Burning;
        FieldPosePass posePass;
        FieldGame pendingFrame;
        bool posePending;
        float groundBlend, contactBlend, gestureBlend;
        internal float tickFraction;
        internal void SetDetail(float range,float foliage,int particles)
        {
            land.DrawDistance=range;
            land.Foliage=foliage;
            effects.Particles=particles;
        }
        readonly Dictionary<string,GameObject> library = new Dictionary<string,GameObject>();
        readonly Dictionary<string,(Mesh near,Mesh far,Material[] dyes)> uniforms = new();
        readonly Dictionary<Material,Material> winterClothes;
        readonly Dictionary<(Material,int),Material> painted = new Dictionary<(Material,int),Material>();
        internal readonly GroupPictures groups;
        internal readonly Dictionary<int,Figure> sightings = new Dictionary<int,Figure>();
        readonly List<Figure> activeContacts = new List<Figure>();
        // Places no tree crown may hide: people in the open and the floors of opened houses.
        readonly List<VisibleEnemy> visible = new List<VisibleEnemy>();
        readonly WorkPictures construction=new();
        Figure inbound;
        readonly Figure[] rivalDeliveries=new Figure[4];
        internal bool RivalDeliveryShown => rivalDeliveries[MatchRules.IndexOf(game.Foe.Side)]?.Shown==true;
        internal readonly HousePictures buildings=new();
        readonly MaterialPropertyBlock exposedRoom = new();
        // The tower above each podium has its own render and brick finish.
        // Weathered limewash over one brick: cream, grey, terracotta and pale sage.
        static readonly Color[] limewash={ new(1.14f,1.09f,.98f),new(.93f,.96f,.98f),new(1.06f,.95f,.88f),new(.95f,1f,.94f) };
        readonly Material[] apartments=new Material[limewash.Length];
        readonly Material faded;
        readonly MaterialPropertyBlock fade = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock ghostTint = new MaterialPropertyBlock();
        sealed class Preview
        {
            public string Model;
            public Transform Body;
            public Embankment Earth;
            public Renderer Fill;
            public Renderer[] Parts;
            public bool? Valid;
            public (Vector3 at,Quaternion turn,int cuts) Placement;
        }
        readonly Dictionary<string,Preview> ghosts = new Dictionary<string,Preview>();
        Preview ghost,bayGhost;
        readonly List<bool> validSegments=new(64);
        internal readonly List<(int leg,Vector2 point)> LineObstructions=new(64);
        Mesh postPreview;
        Camera displayed;

        // Levels of detail by zoom. Close-up meshes (<Model>_Detail, and the fine
        // soldier skin) sit on their own layers and the lens draws a layer only
        // inside its range, so zoomed out the field costs what the base meshes cost.
        internal const int DetailLayer = 8, NearLayer = 9, FarLayer = 10, RunningLayer = 11;
        internal static float PersonSize = 15;
        const float DetailSize = 32, CloseSize = 24, OverviewSize = 45, ReturnMargin = .5f;
        readonly ZoomLevels levels=new();
        readonly TownShadows townShadows=new();
        readonly CityPicture city; // null where no survey put houses

        internal sealed class ZoomLevels
        {
            (Camera lens,bool air,bool survey) view;
            Vector3 position,forward;
            float tick,size,heldSize,widens;
            public bool Detail => heldSize<DetailSize;
            public bool Person => heldSize<PersonSize;
            public bool Close => heldSize<CloseSize;
            // Art/streets.py puts the sash between .86 and 2.04 m. A closed
            // room can still be seen while its projected opening spans two pixels.
            public bool ThroughWindows => (2.04f-.86f)*forward.Ground().magnitude>=2*MetresPerPixel;
            public float MetresPerPixel { get; private set; }

            // Fine poses fade out long after the finer skin has gone: both hang on the same bones.
            // Use the real size so reversing the zoom never changes a held pose.
            public float FineBlend(float range) => Mathf.InverseLerp(CloseSize-ReturnMargin,CloseSize-range,size);

            // Exchange whole squads over the last metre before overview.
            // Their order stays fixed through pans, replacements and replays.
            public float RadiusAt(Vector3 at) => widens==0 ? heldSize : Vector3.Dot(at-position,forward)*widens;
            public float PixelAt(Vector3 at) => RadiusAt(at)*pixelScale;
            float pixelScale;
            public bool Overview(int group,Vector3 at) => OverviewAt(MotionPhase(group),at);
            public bool OverviewAt(float phase,Vector3 at) => OverviewSize-RadiusAt(at)<=phase;

            public void Apply(Camera camera,float now,bool air,bool survey)
            {
                var next=(camera,air,survey);
                var lens=camera.transform;
                var at=lens.position;
                var direction=lens.forward;
                float radius=FieldCamera.NearSize(camera);
                // The same lens can jump across the map or cut to a replay shot.
                bool continuous=view==next && now>=tick && (position-at).sqrMagnitude<radius*radius &&
                    Vector3.Dot(forward,direction)>.9f && Mathf.Abs(size-radius)<radius*.25f;
                view=next;
                tick=now;
                position=at;
                forward=direction;
                size=radius;
                widens=camera.orthographic ? 0 : Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad);

                // One held size gives every cutoff the same return margin.
                // Zooming out crosses the original thresholds immediately.
                heldSize=continuous ? Mathf.Clamp(heldSize,size,size+ReturnMargin) : size;
                pixelScale=2f/Mathf.Max(1,camera.scaledPixelHeight);
                MetresPerPixel=heldSize*pixelScale;
                int previous=camera.cullingMask;
                int mask=previous & ~(1<<DetailLayer | 1<<NearLayer | 1<<FarLayer | 1<<RunningLayer);
                mask |= 1<<(Detail ? DetailLayer : RunningLayer);
                mask |= 1<<(Person ? NearLayer : FarLayer);
                if (previous!=mask) camera.cullingMask=mask;
            }
        }

        // Each job owns its temporary geometry. Compound sites have two builds
        // under the same footprint; laid line sections can stay on completion.
        sealed class Project
        {
            public Transform Body;
            public CourseMesh Main;
            public List<WallLayout> Legs;
            public int PostArcs, LastPass, Lifts;
            public float Shown = -1;

            internal static void Remove(Transform item)
            {
                if (!item) return;
                item.gameObject.SetActive(false);
                Object.Destroy(item.gameObject);
            }

            public void Clear()
            {
                Remove(Body);
                if (Main!=null) Object.Destroy(Main.Mesh);
            }
        }

        // One enterable building: its shell, roof, sandbags, timber and damage
        // are separate meshes from the same Blender model, switched by state. A
        // farmhouse or mill repeats them for its upper storey (`_Upper_` parts), which
        // is cut away while the player looks at the ground floor. Rooms (partitions,
        // stairs, furniture) come in three furnishings; each building keeps one, and
        // draws it only with the roof lifted or the camera close.
        internal sealed partial class Building
        {
            public Structure Data;
            internal DistantHouse Distant;
            public int RoofStyle;
            public bool OpenNest;
            public Transform Body, Ruin;
            public CourseMesh Station;
            public EntryDoor Entry;
            public Renderer RoofStairs, RoofDetail;
            public readonly List<Renderer> Shells = new List<Renderer>();
            public Renderer Shell, ShellDamaged, Roof, RoofDamaged, Sandbags, Bunker, Rubble, Fallen, Glass, Rooms;
            public Renderer Whole, Ground, UpperShell, UpperDamaged, UpperSandbags, UpperBunker, UpperGlass, UpperDetail, Loft;
            public MeshFilter GlassFilter, UpperGlassFilter;
            MeshFilter rubbleFilter;
            public MeshFilter RubbleFilter => rubbleFilter??=Rubble.GetComponent<MeshFilter>();
            public Bounds RoomBounds;
            public WindowSky Sky;
            public int LightVersion=-1, LightSurvey;
            public bool FireSeen;
            public float LitShown, LitFire, LitBy; // what the light in its rooms was last worked out for
            public bool Lit;
            public int LitLamps;
            public CutFloor LowerFloor, UpperFloor;
            public readonly List<(Renderer part, Material paint, bool room)> Storey = new List<(Renderer,Material,bool)>();
            public Material Paint;
            public float Open, Cut;
            public bool Inspecting, Lowered, LitWindows, Hushed, Awake;
            public int HushedUntil;
            public int ViewLevel, FloorLock=-1, Pointed=-1;
            public float FloorWait, Closed=float.PositiveInfinity;
            public readonly List<(Renderer part,MeshFilter filter,Mesh original,Mesh low,bool upper)> Sections=new();
            public readonly List<Renderer> Trim=new();
            // What hangs on the ground storey's outer wall, and its own paint. It fades with that wall.
            public readonly List<(Renderer part,Material paint)> Dress=new();
            public bool Faded, DressFaded, Near;
            public int Shown = -1, Upstairs, Downstairs, OnRoof, OnFlight;
            // Men on each storey of a house of the city, its roof last.
            public int[] Men;
            public int Counted;
            public int Fullest
            {
                get
                {
                    int best=0;
                    for (int i=1;i<Men?.Length;i++) if (Men[i]>Men[best]) best=i;
                    return best;
                }
            }
            public Renderer StandingRoof => !Data.RoofRemains ? null :
                Data.Damaged && RoofDamaged ? RoofDamaged : Roof;
            public Renderer StandingLower => Data.Damaged && ShellDamaged ? ShellDamaged : Data.TwoStorey ? Ground : Whole;
            public Renderer StandingUpper => Data.Damaged && UpperDamaged ? UpperDamaged : UpperShell;
            const int FractureSteps=32;
            public int Fracture;
            public int WallRevision;
            int damageStage;
            public int Opened;
            public Mesh LowerPanes, UpperPanes;
            public readonly Dictionary<MeshFilter,(Mesh original,Mesh copy,Vector3[] source,Vector3[] buffer)> Broken=new();

            // An inspection changes the displayed mesh, not the standing wall.
            public Mesh StandingMesh(MeshFilter filter)
            {
                if (Broken.TryGetValue(filter,out var part)) return part.copy;
                foreach (var section in Sections)
                    if (section.filter==filter) return section.original;
                return filter.sharedMesh;
            }

            // How far the outer wall of the ground storey is gone, from 0 to 1. Below an upper storey it goes with that.
            public float Stripped => Data.Collapsed ? 0 : Data.TwoStorey ? Cut : Inspecting ? 1 : 0;

            public void Inspect(bool active)
            {
                bool before=Inspecting;
                Inspecting=active;
                bool lower=Stripped>.02f;
                if (active==before && Lowered==lower) return;
                Lowered=lower;
                foreach (var (_,filter,original,low,upper) in Sections)
                    filter.sharedMesh=(upper ? active : lower) ? low :
                        Broken.TryGetValue(filter,out var part) ? part.copy : original;
            }

            // A single shared draw per floor until the first window is opened.
            // Remove its sash once on this instance, keeping the outside frame
            // and the other windows intact even after the occupant moves away.
            public void OpenWindow(int post,List<Vector3> vertices,List<int> indices)
            {
                if (post<0 || (Opened & (1<<post))!=0 || Data.IsRoof(post)) return;
                bool upstairs=Data.Level(post)==1;
                var filter=upstairs ? UpperGlassFilter : GlassFilter;
                if (!filter) return;
                var source=filter.sharedMesh;
                if (!source || !source.isReadable) return;
                var mesh=upstairs?UpperPanes:LowerPanes;
                if (!mesh)
                {
                    mesh=Object.Instantiate(source);
                    mesh.lodCount=1;
                    if (upstairs) UpperPanes=mesh;
                    else LowerPanes=mesh;
                    filter.sharedMesh=mesh;
                }
                mesh.GetVertices(vertices);
                var transform=filter.transform.localToWorldMatrix;
                var at=Data.Post(post);
                var normal=Data.Facing(post);
                var tangent=Vector2.Perpendicular(normal);
                for (int part=0;part<mesh.subMeshCount;part++)
                {
                    mesh.GetTriangles(indices,part);
                    int kept=0;
                    for (int i=0;i<indices.Count;i+=3)
                    {
                        var center=(vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3;
                        var delta=transform.MultiplyPoint3x4(center).Ground()-at;
                        float depth=Vector2.Dot(delta,normal);
                        if (depth>0 && depth<1.15f && Mathf.Abs(Vector2.Dot(delta,tangent))<.76f)
                            continue;
                        indices[kept++]=indices[i];
                        indices[kept++]=indices[i+1];
                        indices[kept++]=indices[i+2];
                    }
                    if (kept!=indices.Count) mesh.SetTriangles(indices,0,kept,part,false);
                }
                Opened|=1<<post;
            }

            // Only the roof and its supporting wall settle. Preserve the decks,
            // door heads, stairs and floors people are still standing on.
            public void Settle(bool detailed,Blockwork kit,Battlefield map)
            {
                if (Fracture==0 && Data.Integrity==1) return;
                bool down=Data.Collapsed;
                int level=down ? 0 : Mathf.FloorToInt((1-Data.Integrity)*FractureSteps);
                // What the damage threw out stays as it lay when the rest comes down.
                int stage=down && damageStage>0 ? damageStage : Mathf.Min(Data.Stage,3);
                if (level==Fracture && (level==0 && !down || damageStage==stage || Airborne)) return;
                // At map scale use the authored stages. Repair and collapse
                // still release any close-up copies while the camera is away.
                if (!detailed && (level>0 || level==Fracture) || !Structure.Enterable(Data.Model)) return;

                long t=Timings.Now;
                Fracture=level;
                var hit=BreakAtWall(Data,out var outward);
                if (level==0) Clear(keepSpill:down);
                else if (!Data.CanAdapt) Bend(Whole,hit);
                else if (!Data.HasTerrace)
                {
                    if (!Data.Tower) Bend(StandingRoof,hit);
                    if (Data.Damaged) Bend(Data.TwoStorey ? UpperDamaged : ShellDamaged,hit);
                }
                if (detailed && !Airborne && damageStage!=stage)
                {
                    if (Rubble)
                    {
                        var filter=RubbleFilter;
                        if (!Broken.TryGetValue(filter,out var spill))
                        {
                            spill=(filter.sharedMesh,new Mesh { name="Fallen masonry" },null,null);
                            Broken.Add(filter,spill);
                            filter.sharedMesh=spill.copy;
                        }
                        HouseParts.Spill(kit,spill.copy,spill.original,Body,Data,stage,hit,outward,map);
                    }
                    damageStage=stage;
                }
                Timings.Lap(Timings.Part.Fracturing,t);
            }

            // How far the roof and the wall above the door heads have sunk towards the strike.
            internal readonly struct Slump
            {
                internal readonly float Head;
                const float Course=.4f;
                readonly float reach,progress;
                readonly Vector2 hit;
                readonly bool broken;

                internal Slump(Structure house,Vector2 hit,int fracture,bool broken)
                {
                    this.hit=hit;
                    this.broken=broken && house.Shell!=null;
                    Head=house.Shell!=null ? Structure.FloorFor(house.Model)+house.RoofLevel-house.Pitch+house.DoorHeight : .18f;
                    reach=Mathf.Max(house.Half.x,house.Half.y);
                    progress=(float)fracture/FractureSteps;
                }

                internal Vector3 At(Vector3 v)
                {
                    if (v.y<=Head) return v;
                    float x=v.x-hit.x,z=v.z-hit.y;
                    float dist=Mathf.Sqrt(x*x+z*z)/reach;
                    float front=progress-dist*.62f;
                    // Beyond the maximum ripple SmoothStep clamps the drop to zero.
                    const float ripple=.07f;
                    if (front > -ripple)
                    {
                        float fall=Mathf.SmoothStep(0,1,front+ripple*Mathf.Sin(3*x+4*z));
                        float drop=(v.y-Head)*fall;
                        // What is left of broken masonry leans and drops a course or two. It doesn't melt.
                        if (broken) drop=Course*(1-Mathf.Exp(-drop/Course));
                        v.y-=drop;
                        v.x+=drop*.12f*Mathf.Sin(z);
                        v.z+=drop*.11f*Mathf.Cos(x);
                    }
                    return v;
                }
            }

            void Bend(Renderer renderer,Vector2 hit)
            {
                if (!renderer) return;
                var filter=renderer.GetComponent<MeshFilter>();
                if (!Broken.TryGetValue(filter,out var part))
                {
                    var mesh=StandingMesh(filter);
                    if (!mesh || !mesh.isReadable) return;
                    part=(mesh,Object.Instantiate(mesh),mesh.vertices,new Vector3[mesh.vertexCount]);
                    Broken.Add(filter,part);
                    if (filter.sharedMesh==mesh) filter.sharedMesh=part.copy;
                }
                var transform=Body.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                var inverse=transform.inverse;
                var slump=new Slump(Data,hit,Fracture,Data.Damaged);
                for (int i=0;i<part.source.Length;i++)
                {
                    var v=transform.MultiplyPoint3x4(part.source[i]);
                    part.buffer[i]=v.y<=slump.Head ? part.source[i] : inverse.MultiplyPoint3x4(slump.At(v));
                }
                part.copy.SetVertices(part.buffer,0,part.buffer.Length,UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
                part.copy.RecalculateBounds();
                if (renderer==StandingLower || renderer==StandingUpper) ++WallRevision;
            }

            public void Clear(bool keepSpill=false)
            {
                ClearFractures();
                Scars.Dispose();
                (Mesh,Mesh,Vector3[],Vector3[]) spill=default;
                bool kept=keepSpill && Rubble && Broken.Remove(RubbleFilter,out spill);
                foreach (var pair in Broken)
                {
                    if (pair.Key && pair.Key.sharedMesh==pair.Value.copy) pair.Key.sharedMesh=pair.Value.original;
                    Object.Destroy(pair.Value.copy);
                }
                Broken.Clear();
                if (kept) Broken.Add(RubbleFilter,spill);
                else damageStage=0;
            }
        }

        internal sealed class Figure
        {
            public Transform Body, MortarLoad, SpareTube;
            public Figure Incoming;
            public Vector3 SpareHome;
            public bool PassingTube;
            public (Performer.Kit kind,Transform part) Tool,OtherTool;
            public bool CarryingMortar => MortarLoad && MortarLoad.gameObject.activeSelf;
            public VehicleRig Vehicle;
            // At its guns in the open, and on the bed of a pickup. Nobody is there until he enlists.
            public Crewman[] Crew=System.Array.Empty<Crewman>();
            public Rider[] Riders=System.Array.Empty<Rider>();
            public Rider Cabin;
            // Who fights it, and who climbs out once it is lost. Null until that is settled.
            public int CrewSide=-1, CrewKey;
            public Leaver[] Leaving;
            // Close and from afar, whoever sits behind its windows.
            public Renderer[] Cab=System.Array.Empty<Renderer>();
            public Quaternion GroundTilt;
            public float GroundHeight;
            public WearPart[] Panels;
            public (Renderer[] renderers,WearPart[] panels,Material[] paints,float alpha) Live;
            public Animation Animation;
            public Performer Act;
            public Performer PerformerForRig()
            {
                if (Act!=null) return Act;
                Act=Performer.For(this,Animation.GetClip("Aim")) ??
                    throw new System.InvalidOperationException($"Missing aim reference for {ModelRole} ({Army})");
                // Hips are written in body space. Remove the FBX axis conversion after grip sampling.
                var rig=Act.Bone(Takes.Hips).parent;
                if (rig!=Body) rig.SetLocalPositionAndRotation(Vector3.zero,Turn.None);
                return Act;
            }
            public MedicKit Medic;
            public MagazineKit Magazine;
            public GunnerKit Pair;
            public Role WeaponRole => Pair!=null && Magazine==Pair.Rifle ? Role.Line : ModelRole;
            public LightTube Tube;
            public int RaidSlot=-1;
            public bool GogglesDown;
            public OperatorKit Operator;
            public ContactShape Bags;
            public bool Belt,EmptyTube;
            public Vector2 Velocity,Trend;
            // Whoever leads this squad now, and whether an order for it is on its way.
            public bool Leads,Called,Fired,Advanced,Solo,GuardAid;
            public Vector3 MortarGrip;
            public float MortarWeight;
            public int Listening;
            public float Signal,Retake;
            public Vector2 Leader;
            public bool Marching,Noticed,Halt,Pinned;
            public Vector2 PointAt;
            public float WatchYaw;
            // From his eyes to those of the man he talks with, whether he has the floor, and which line of theirs it is.
            public Vector3 Partner;
            public bool Speaks;
            public int Line;
            public Vector3 StreetLook;
            public int ActionUntil;
            public bool UnseenShot, Releasing;
            public Vector2 ActionFacing, RifleFacing;
            public float SmokeSeconds, SmokePull, SmokeWeight;
            public Reaction Hit;
            public FallDynamics Fall;
            public int ContactSide;
            public ActionBeat Action;
            public Individual Person;
            public DistantMotion Distant;
            public bool Shouldered, Helping, CarryHidden;
            public Evacuation Load;
            public float Transfer;
            public bool InTransfer => Shouldered || Transfer>0;
            public Vector3? CarryMarker => InTransfer && Placed && !CarryHidden ? Load.Marker(this) : null;
            public Vector3 Marker => CarryMarker ?? DisplayPoint;
            public string ClipName;
            public int ActiveIndex=-1, SampleCuts=-1;
            public Vector2 SamplePoint;
            public float SampleWeight, SampleNatural, SampleHeight;
            public Quaternion SampleTilt;
            public Quaternion ProneTilt(LandingSurface surface)
            {
                if (SampleTilt.w==0)
                    SampleTilt=Quaternion.RotateTowards(Quaternion.identity,
                        Quaternion.FromToRotation(Vector3.up,surface.Normal(DisplayPoint,.64f)),23);
                return SampleTilt;
            }
            public bool OnBank => LastRoom<0 && SampleWeight>.13f;
            public Quaternion Bearing = Quaternion.identity;
            public Renderer[] Renderers;
            public bool Shown;
            public Role ModelRole;
            public bool BareHands;
            // The weapon's end face on the Prop bone, whether the skin has its
            // own baked sheet or shares the painted swatches, and whose it is.
            public Vector3 Muzzle, EyeCup;
            public Transform SightRim;
            public float Kick;
            public bool Suppressor; // on the rifle he was issued
            public Faction Army;
            public Vector3 OverviewMuzzle, OverviewHip, OverviewAxis;
            public (int Stamp,Vector3 Point)[] Departures;
            public int OverviewFrame=-1;
            // An enemy figure that is dead or down: no ring, and a body fades.
            public bool Down;
            public int? Died;
            public float Phase, Speed, LastPrint;
            public bool QuietSteps;
            public float Stature=1;
            public float Peek;
            public int SeenAt, SeenPass;
            public bool Placed, WindowBlend;
            public float PosedPhase=float.NegativeInfinity;
            public float Rise, RiseVelocity, Standing, PortLift, PortHeight, TuckWeight;
            public Vector3 MountEdge,TuckNormal,Sash;
            public float SashHalf;
            public void LeaveSill(bool sameRoom,float dt)
            {
                TuckWeight=PortLift=0;
                if (!sameRoom || SashHalf<=0 || (DisplayPoint-Sash).Ground().magnitude>
                    (Takes.UpperArm+Takes.Forearm+Muzzle.magnitude)*Stature)
                {
                    SashHalf=Rise=RiseVelocity=0;
                    return;
                }
                Rise=Mathf.MoveTowards(Rise,0,dt/Performer.LowerTime);
            }
            public int LastRoom=-1, LastPost=-1;
            public float LastFloor, LastDeck, Missing, Opacity=1;
            public FieldWear Wear;
            public float Heat;
            public WoundTrace Wound;
            public Material[] Original;
            // The sheets his army's clothes come in, its own first.
            public Material[] Dyes;
            // Puts him in his own dye, even in the middle of a fade.
            public void Colour()
            {
                if (Dyes==null || Dyes.Length<2) return;
                var own=Dyes[Person.Dye];
                for (int i=0;i<Renderers.Length;i++)
                {
                    if (System.Array.IndexOf(Dyes,Renderers[i].sharedMaterial)>=0) Renderers[i].sharedMaterial=own;
                    if (Original!=null && System.Array.IndexOf(Dyes,Original[i])>=0) Original[i]=own;
                }
            }
            public void RememberMaterials() => Original??=System.Array.ConvertAll(Renderers,r=>r.sharedMaterial);
            // What a man takes up later comes with its own material, even in the middle of a fade.
            public void Add(params Renderer[] parts)
            {
                int first=Renderers.Length;
                System.Array.Resize(ref Renderers,first+parts.Length);
                parts.CopyTo(Renderers,first);
                if (Original==null) return;
                System.Array.Resize(ref Original,Renderers.Length);
                for (int i=first;i<Original.Length;i++) Original[i]=Renderers[i].sharedMaterial;
            }
            public Vector2 Point;
            public Vector2 RejoinOffset, WorkOffset;
            public ExitStep Exit;
            // Last step into the bed, relative to the moving hull.
            public (int Carrier,float Since,Vector3 From)? Entry;
            // Where he has got to along his row when called to jump.
            public Vector3? Rises;
            // Sight has returned out of this fading figure's reach. The latest sample waits here.
            public VisibleEnemy? Elsewhere;
            public Vector3 DisplayPoint;
            // ThroughHouses.cs: whether a house may hide him, asked at this place, and the outline he has there.
            public (Vector3 at,Vector3 toLens,int until,bool hidden) Covered;
            public int Outline;
            public float Drawn;
            public float AliveAt=float.NegativeInfinity;
        }

        public FieldView(Skirmish game, Transform parent)
        {
            Frame.Forget();
            this.game = game;
            root = parent;
            if (game.Map.Layout.Id==District.Rimewater) winterClothes=new();
            scansLoaded=BindScans();
            groups=new GroupPictures(this);
            var district = new GameObject(Ground).transform;
            district.SetParent(parent,false);
            game.Map.ViewedCraters=game.ObservedCraters;
            land = new Landscape(game.Map,district);
            through=new ThroughHouses(game,land);
            water=Water(district).GetEnumerator();
            wires=new StreetWires(game.Map,district);
            city=CityPicture.Of(game.Map,land.Beyond);
            sight = new GroundSight(game.Map);
            effects = new FieldEffects(game.Map,root,land) { Through=through };
            footing = new Footing(root,game.Map.Size,effects.Paint);
            lampRows=new Texture2D(4,LampLimit,TextureFormat.RGBAFloat,false,true);
            lampCells=new Texture2D(LampSlots/4*(1+game.Map.Width/LampCell),1+game.Map.Height/LampCell,TextureFormat.RGBAHalf,false,true);
            faded = Resources.Load<Material>("Field/Faded");
            exposedRoom.SetColor("_BaseColor",new Color(.48f,.43f,.39f,1));
        }

        internal Landscape.SurveyMeshes DetachSurvey() => new(land);
        internal (int seen,int cast) CityCorners => city?.Corners ?? default;
        internal string CityReport() => city?.Report();
        internal int CityBegun => city?.Begun ?? 0;
        internal bool CityAtRest => city?.AtRest ?? true;

        IEnumerator<object> water;
        internal IEnumerable<object> Build(Landscape.SurveyMeshes survey)
        {
            // Goes on beside the ground, a step of each in every frame.
            using var river=water;
            using var sheets=effects.LoadSheets().GetEnumerator();
            using var strung=wires.String().GetEnumerator();
            // Not lazily: every one of them has its turn.
            bool Beside() => river.MoveNext() | sheets.MoveNext() | strung.MoveNext();
            var camp=Resources.LoadAsync<GameObject>("Field/Models/Bivouac");
            int yardsReady=0;
            foreach (var army in game.Armies)
                LoadLosses(Profile.Roster[(int)Role.Hauler].ModelFor(army.Faction));
            PrepareLosses();
            foreach (var _ in land.Build(survey))
            {
                // Use existing loading frames to start the opening survey. Nobody sees it fade.
                PumpLosses(FieldGame.LoadStep);
                if (yardsReady<game.Armies.Count && camp.isDone) PitchYard(yardsReady++,(GameObject)camp.asset);
                if (!sight.Settled) sight.Update(game,-1,false,false,1);
                // The city goes up on the other processors while the ground is laid here.
                city?.Advance();
                Beside();
                yield return null;
            }
            while (Beside()) yield return null;
            yield return null;
            foreach (var (model,at,yaw,side) in game.Map.FixedWorks)
                Finished(model,at,yaw,PaintSide(side));
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while (yardsReady<game.Armies.Count)
            {
                PitchYard(yardsReady++,camp.isDone ? (GameObject)camp.asset : Prefab("Bivouac"));
                if (clock.ElapsedMilliseconds<FieldGame.LoadStep) continue;
                yield return "Raising buildings";
                clock.Restart();
            }
            foreach (var step in LayWalks())
                if (clock.ElapsedMilliseconds>=FieldGame.LoadStep)
                {
                    yield return step;
                    clock.Restart();
                }
            land.FollowGround(CampGround);
            MeshCopy.Try(Prefab(Profile.Roster[(int)Role.Tank].ModelFor(game.Armies[0].Faction)));
            while (buildings.Count<game.Structures.Count)
            {
                RaiseNext();
                if (clock.ElapsedMilliseconds>=FieldGame.LoadStep)
                {
                    yield return null;
                    clock.Restart();
                }
            }
            foreach (var b in buildings)
            {
                if (b.Data.City!=null || !b.Data.CanAdapt) continue;
                buildings.Overlook(b,game.Map);
                if (clock.ElapsedMilliseconds<FieldGame.LoadStep) continue;
                yield return null;
                clock.Restart();
            }
            contactScenery.Sync(game.Map);
            yield return null;
            // Warm the active factions for the current roster. Replays bind retired
            // roles on demand through the same prefab and uniform caches.
            clock.Restart();
            JudgeShapes();
            foreach (var force in game.Armies)
            {
                Fit(CrewSkin(force.Faction));
                effects.LoadAircraft(force.Faction);
            }
            foreach (var profile in Profile.Orders)
            {
                foreach (var force in game.Armies)
                {
                    if (!force.Offers(profile)) continue;
                    if (!profile.Human)
                    {
                        string model=profile.ModelFor(force.Faction);
                        Chassis(model);
                        Cab(model,PaintSide(force.Side));
                    }
                    else
                        for (int slot=0;slot<profile.Members;slot++)
                        {
                            var member=profile.Member(slot,force.Faction);
                            Fit(member.UniformFor(force.Faction,profile.Family,slot).skin);
                        }
                }
                if (clock.ElapsedMilliseconds<FieldGame.LoadStep) continue;
                city?.Advance();
                yield return null;
                clock.Restart();
                JudgeShapes();
            }
            // Nothing before this needs the city, so only what is left of it by now holds up the battle.
            clock.Restart();
            for (;city is { Ready:false };city.Advance()) yield return "Raising buildings";
            if (city!=null) Debug.Log($"Load: everything else stood, then {clock.ElapsedMilliseconds} ms for the rest of the city");
            inbound=Supplier(1,0);
            Show(inbound,false);
            SyncGroups();
            posePass=root.gameObject.AddComponent<FieldPosePass>();
            posePass.View=this;
            JudgeShapes();
            MeshCopy.Report();

            // Some vehicles were bound before the card had proved itself.
            void JudgeShapes()
            {
                if (MeshCopy.Judge()) foreach (var asset in chassis.Keys) ReleaseShapes(asset);
            }

            void Fit(string skin)
            {
                var outfit=Uniform(skin);
                Individual.Prepare(outfit.near);
                Individual.Prepare(outfit.far);
            }
        }

        // Existing materials distinguish friend (+1), neutral (0) and enemy (-1).
        // In larger matches keep the enemy army in the negative material key.
        int PaintSide(int side) => side==0 || side==game.Viewer || game.Rules.TeamCount==2
            ? game.Relative(side) : -2-MatchRules.IndexOf(side);
        internal Faction PaintFaction(int side) => side<=Livery ? (Faction)(Livery-side) :
            side<-1 ? game.Armies[-2-side].Faction : (side>0 ? game.Own : game.Foe).Faction;
        // In the playground a side can lead units of an army it doesn't field.
        int ArmyPaint(Faction army,int side) => PaintFaction(PaintSide(side))==army ? PaintSide(side) : Livery-(int)army;

        Transform Make(string name,int side,out Renderer[] parts,bool scenery=false)
        {
            var t = Model(name,side,out parts,scenery);
            if (scenery)
                foreach (var part in parts)
                    if (part is MeshRenderer mesh) mesh.SetShaderUserValue(Scenery);
            return t;
        }

        // The preview and the first courses mark out four open arcs.
        // On completion the earthworks mesh takes over the rim and the cut.
        internal static Transform Outpost(Transform parent,System.Func<string,Transform> spawn)
        {
            var post=new GameObject("Outpost").transform;
            post.SetParent(parent,false);
            for (int course=0;course<3;course++)
            for (int face=0;face<4;face++)
            {
                var piece=spawn(Blueprint.Of(Works.Sandbags).Model);
                piece.SetParent(post,false);
                var rotation=Quaternion.Euler(0,90*face+25+20*course,0);
                piece.localPosition=rotation*Vector3.forward*(Skirmish.PostRadius+1.4f);
                piece.localRotation=rotation*Quaternion.Euler(0,90,0);
            }
            return post;
        }

        // Bed the level deck at the uphill side of the island. Its skids
        // extend into the ground while the four arcs follow the local slope.
        void SeatPost(Transform post)
        {
            var center=post.position.Ground();
            float height=Trenchworks.StationBase(game.Map,center,post.forward.Ground());
            post.position=center.World(height);
            for (int i=0;i<post.childCount;i++)
            {
                var part=post.GetChild(i);
                var p=part.position.Ground();
                if (p==center) continue;
                part.position=p.World(game.Map.DugHeight(p));
            }
        }

        internal GameObject Prefab(string name) =>
            FindPrefab(name) ?? throw new System.InvalidOperationException("No model "+name);

        GameObject FindPrefab(string name)
        {
            if (!library.TryGetValue(name,out var model))
            {
                model=Resources.Load<GameObject>("Field/Models/"+name);
                library.Add(name,model);
            }
            return model;
        }

        Transform Model(string name,int side,out Renderer[] parts,bool scenery)
        {
            // Keep the same compound footprint for placement, construction and completed sites.
            if (name=="Outpost")
            {
                var post=Outpost(root,part=>Model(part,side,out _,true));
                parts=post.GetComponentsInChildren<Renderer>();
                return post;
            }
            var faction=PaintFaction(side);
            bool free=side!=0 && faction==Faction.FreeTowns;
            var model=side==0 ? name : Blueprint.ModelFor(name,faction);
            var t=Object.Instantiate(Prefab(model),root,false).transform;
            t.name=name;
            if (name=="Command" && side!=0 && !free) CoverCommand(t,faction);
            // Wreck() places what is left of a built work.
            if (Blueprint.OfModel(name)!=null)
                foreach (Transform part in t)
                    if (part.name.EndsWith("_Fallen")) part.gameObject.SetActive(false);
            parts=t.GetComponentsInChildren<Renderer>();
            // A model with its own distant version swaps with it at the zoom where walls do.
            if (System.Array.Exists(parts,r=>r.name.EndsWith("_Far")))
                foreach (var renderer in parts)
                    if (renderer.name.EndsWith("_Far")) renderer.gameObject.layer=FarLayer;
                    else if (renderer.name==model || renderer.name.EndsWith("_Detail")) renderer.gameObject.layer=NearLayer;
            // A building keeps its glazing and fittings on the shell's layer.
            // Its national design is already selected by ModelFor.
            if (scenery) return t;
            foreach (var renderer in parts)
            {
                var part=renderer.name;
                if (renderer.gameObject.layer is NearLayer or FarLayer) {}
                else if (part.EndsWith("_Detail") || part.EndsWith("_Glass")) renderer.gameObject.layer = DetailLayer;
                else if (part.EndsWith("_Running_LOD1")) renderer.gameObject.layer = RunningLayer;
                else if (renderer is SkinnedMeshRenderer) renderer.gameObject.layer = part.EndsWith("_LOD1") ? FarLayer : NearLayer;
                if (side>0 && faction==Faction.Union) continue;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; ++i) slots[i] = Team(slots[i],side);
                renderer.sharedMaterials = slots;
            }
            return t;
        }

        // The paint an army has of its own for a model that others drive or wear too.
        static string PaintOf(Material paint,Faction army) =>
            army==Faction.Union ? null : "Field/Materials/"+paint.name+"_"+Profile.National("",army);

        // Unit paint follows the faction even when the LAN viewer is on Thorn.
        internal Material Team(Material paint,int side)
        {
            if (!paint || side==0 || paint.name=="VehicleWorks") return paint;
            if (!painted.TryGetValue((paint,side),out var result))
            {
                string own=PaintOf(paint,PaintFaction(side));
                result = own==null ? paint : Resources.Load<Material>(own);
                if (!result) result = paint;
                painted.Add((paint,side),result);
            }
            return result;
        }

        // The works and fleet share an atlas. FieldWear uses the low 30 bits.
        internal const uint Scenery=1u<<30;
        const uint Lamps=1u<<29; // whole panes of a house, where Glazing.shader may light a room
        // Scenery takes the fog at its pivot, so a house never splits. A long wire takes it along its length.
        const uint Long=1u<<31;

        Transform Place(string name,Vector2 at,int side,float angle,out Renderer[] parts)
        {
            var item = Make(name,side,out parts,scenery:true);
            var plan=Blueprint.OfModel(name);
            item.SetPositionAndRotation(at.World(game.Map.PadHeight(plan,at,angle)),Quaternion.Euler(0,angle,0));
            if (name=="Outpost") SeatPost(item);
            else if (plan is { Line:false, Garrison:false }) BankPad(item,plan);
            return item;
        }

        static bool Stage(string name) => name.EndsWith("_Site") || name.EndsWith("_Frame");

        // A finished building shows none of its construction stages.
        Transform Finished(string name,Vector2 at,float angle,int side)
        {
            var item = Place(name,at,side,angle,out var parts);
            foreach (var r in parts) if (Stage(r.name)) r.enabled = false;
            return item;
        }

        // Swap the two weighted meshes and their paint before applying personal kit.
        // Sharing the animated rig also keeps the same pose when a unit changes LOD.
        internal (Mesh near,Mesh far,Material[] dyes) Uniform(string name)
        {
            if (uniforms.TryGetValue(name,out var pair)) return pair;
            pair=LoadUniform(name);
            for (int i=0;i<pair.dyes.Length;i++) pair.dyes[i]=DressForWeather(pair.dyes[i]);
            uniforms.Add(name,pair);
            return pair;
        }

        // One colour sheet per cut and dye during loading. Keep the relief, wetness and
        // metal of the issued kit. Other maps and portraits still use the original material.
        Material DressForWeather(Material paint)
        {
            if (winterClothes==null) return paint;
            if (winterClothes.TryGetValue(paint,out var worn)) return worn;
            var cloth=Resources.Load<Texture2D>("Field/Models/"+paint.name+"Winter");
            if (!cloth) throw new System.InvalidOperationException("Missing winter dress for "+paint.name);
            worn=new Material(paint) { name=paint.name+"Winter" };
            worn.SetTexture("_BaseMap",cloth);
            winterClothes.Add(paint,worn);
            return worn;
        }

        // An army without a uniform has its clothes in other dyes as well. Each is a colour sheet over the same relief
        // (DYES in Art/kit.py), named after the army's own, which comes first.
        internal static readonly string[] MoreDyes={"B","C"};

        internal static (Mesh near,Mesh far,Material[] dyes) LoadUniform(string name)
        {
            var prefab=Resources.Load<GameObject>("Field/Models/"+name);
            Mesh near=null,far=null;
            Material paint=null;
            foreach (var skin in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.name.EndsWith("_LOD1")) far=skin.sharedMesh;
                else near=skin.sharedMesh;
                paint=skin.sharedMaterial;
            }
            var dyes=new List<Material> { paint };
            foreach (string dye in MoreDyes)
                if (Resources.Load<Material>("Field/Materials/"+paint.name+dye) is { } more) dyes.Add(more);
            return (near,far,dyes.ToArray());
        }

        internal static Figure Register(Profile unit,int key,PersonalKit kit) => Register(new Figure(),unit,key,kit);

        static Figure Register(Figure f,Profile unit,int key,PersonalKit kit)
        {
            f.ModelRole=unit.Family;
            f.BareHands=unit==Profile.Crewman;
            f.Phase=MotionPhase(key);
            if (unit.Human)
            {
                f.Departures=new (int,Vector3)[Shot.RetentionTicks+1];
                Dress(f,key,kit);
            }
            return f;
        }

        Figure Create(Profile unit,int side,int key,PersonalKit kit=default,string uniform=null)
        {
            var f=Register(unit,key,kit);
            BindModel(f,unit,side,uniform:uniform);
            return f;
        }

        internal static string RaidWeapon(Profile member,Faction army,int slot)
        {
            if (InfantryKit.RaidVariant(army,slot) || member.Family is not (Role.Guard or Role.Sniper))
                return Profile.RaidSkin(army,slot);
            return member.UniformFor(army,Role.Line,slot).skin;
        }

        readonly Dictionary<string,(Mesh near,Mesh far)> weaponMeshes=new();
        Renderer[] ArmWith(Figure f,string model,int side,Transform separate=null)
        {
            if (!weaponMeshes.TryGetValue(model,out var pair))
            {
                var meshes=Resources.LoadAll<Mesh>("Field/Models/"+model);
                pair=(System.Array.Find(meshes,m=>m.name=="Weapon"),System.Array.Find(meshes,m=>m.name=="Weapon_LOD1"));
                if (!pair.near || !pair.far) throw new System.InvalidOperationException(model+" missing weapon mesh");
                weaponMeshes.Add(model,pair);
            }
            var paint=Team(Uniform(model).dyes[0],side);
            var weapons=new Renderer[2];
            foreach (var part in f.Renderers)
            {
                if (part is not SkinnedMeshRenderer coat) continue;
                bool far=part.gameObject.layer==FarLayer;
                var joints=coat.bones;
                if (separate) joints[System.Array.FindIndex(joints,b=>b && b.name=="Prop")]=separate;
                else coat.SetBlendShapeWeight(Individual.Shape(coat.sharedMesh,"RifleOff"),100);
                var obj=new GameObject(model) { layer=part.gameObject.layer };
                obj.transform.SetParent(coat.transform,false);
                var gun=obj.AddComponent<SkinnedMeshRenderer>();
                gun.sharedMesh=far ? pair.far : pair.near;
                gun.bones=joints;
                gun.rootBone=coat.rootBone;
                gun.localBounds=coat.localBounds;
                gun.sharedMaterial=paint;
                weapons[far ? 1 : 0]=gun;
            }
            f.Add(weapons);
            return weapons;
        }

        internal void BindModel(Figure f,Profile unit,int side,Role team=Role.Line,int slot=0,string uniform=null)
        {
            var faction=PaintFaction(side);
            string model=unit.Human ? SoldierRig : unit.ModelFor(faction);
            var body=Make(model,side,out var parts);
            f.Body=body;
            f.Renderers=parts;
            f.Shown=true;
            if (unit.Human)
            {
                f.Animation=body.GetComponentInChildren<Animation>();
                if (!f.Animation) throw new System.InvalidOperationException("Missing soldier reference poses");
                uniform??=f.BareHands ? CrewSkin(faction) : unit.UniformFor(faction,team,slot).skin;
                if (team==Role.Specialist && Profile.RaidSkin(faction,slot)!=null) f.RaidSlot=slot;
                if (uniform!=SoldierRig || winterClothes!=null)
                {
                    var outfit=Uniform(uniform);
                    var paint=Team(outfit.dyes[0],side);
                    f.Dyes=outfit.dyes;
                    f.Person=f.Person.Dyed(f.Dyes.Length,faction,f.RaidSlot);
                    foreach (var part in parts)
                        if (part is SkinnedMeshRenderer skin)
                        {
                            skin.sharedMesh=part.gameObject.layer==FarLayer ? outfit.far : outfit.near;
                            skin.sharedMaterial=paint;
                        }
                }
                f.Kick=Kick(InfantryKit.For(faction),unit.Family,team,slot);
                f.Suppressor=InfantryKit.For(faction).Weapon(team,unit.Family,slot)?.Quiet==true;
                f.Army=faction;
                f.Animation.playAutomatically = false;
                // Only sample the bind grips. No Animator pass may replace a fitted pose.
                f.Animation.Stop();
                f.Animation.enabled=false;
                f.Fall=new FallDynamics();
                if (unit.Family==Role.Drone) EquipOperator(f,faction,side);
                else
                {
                    var weapon=f.RaidSlot>=0 ? RaidWeapon(unit,faction,slot) : uniform;
                    var kit=MagazineKit.Bind(f,weapon,weapon==uniform ? parts : ArmWith(f,weapon,side));
                    kit?.Equip(f);
                    if (unit.CarriesLauncher) f.Pair=new GunnerKit(this,f,side,unit.Sidearm.SkinFor(faction));
                }
                Debug.Assert(!f.BareHands || f.Magazine==null);
                if (unit.Family==Role.Medic) f.Medic=MedicKit.Bind(f,uniform);
                if (team==Role.AirDefense && slot==1) BindSpare(f,faction,side);
                // The field uses spatial AA and no motion blur. Keep one skinned vertex buffer.
                foreach (var part in f.Renderers)
                    if (part is SkinnedMeshRenderer rig) rig.skinnedMotionVectors=false;
                FitUniform(f,default);
            }
            else
            {
                if (side>Livery || game.Rules.Contest.Sandbox) LoadLosses(model);
                f.Vehicle = new VehicleRig(body,unit,faction,Chassis(model));
                // Live vehicles choose their running gear by projected shoe size.
                foreach (var part in f.Renderers)
                    if ((!unit.Helicopter || part.name.EndsWith("_Glass",System.StringComparison.Ordinal)) &&
                        part.gameObject.layer is DetailLayer or RunningLayer) part.gameObject.layer=0;
                f.Panels = Panels(model,f);
                for (int i=0;i<f.Renderers.Length;i++)
                    if (f.Renderers[i] is { } part) part.sharedMaterial=Own(part.sharedMaterial,f.Vehicle.Model,f.Panels[i]==WearPart.Hull);
                // A figure starts opaque, so Opacity would skip a clean hull and leave its paint unset.
                PaintWear(f,f.Opacity);
            }
        }

        void BindMember(Figure f,Group group,int slot,int livery)
        {
            int crew=livery;
            if (game.EquipmentSide(group)!=group.Side) livery=ArmyPaint(group.Equipment,game.EquipmentSide(group));
            else if (game.Rules.Contest.Sandbox) crew=livery=ArmyPaint(group.Equipment,group.Side);
            BindModel(f,group.Member(slot),group.Party<0 ? livery : 0,group.Role,slot);
            f.Body.name=$"{group.Call} {slot+1}";
            if (f.Vehicle!=null && group.Party<0) Enlist(f,crew,group.Id);
            if (group.Stats==Profile.Convoy) f.Vehicle.Lift=new FreightLift(this,f.Vehicle,crew,group.Id);
        }

        internal void SyncGroups(int livery=1,bool displaying=false)
        {
            Frame.Part(this,static v => v.PrepareLosses());
            while (groups.Count < game.OwnGroups.Count)
            {
                Group g = game.OwnGroups[groups.Count];
                var figures = new Figure[g.Party >= 0 ? 3 : g.Stats.Members];
                // Everybody has his place even if nothing else about him can be drawn: the rest counts on it.
                for (int i=0;i<figures.Length;i++) figures[i]=new Figure();
                groups.Add(figures);
                if (g.Stats.Human) groups.People+=figures.Length;
                Frame.Each((v:this,g,figures,livery,displaying),figures.Length,static (x,i) =>
                {
                    var (v,g,figures,livery,displaying)=x;
                    var f=figures[i];
                    int key=g.Stats.Human && g.HasReports ? g.Reports[i].Key : g.Id*13+i;
                    Register(f,g.Member(i),key,g.HasReports ? g.Reports[i].Kit : default);
                    // The loading pass and explicit replay liveries build up front.
                    // Vehicles need their axle spacing even offscreen for snow and wear.
                    if (displaying && g.Stats.Human) return;
                    v.BindMember(f,g,i,livery);
                    if (!displaying) Show(f,false);
                },static (x,i) => Frame.Of(x.g,i));
            }
            groups.SyncBodies(game);
        }

        public Vector3 Anchor(Group g)
        {
            int leader=g.Ready ? g.LeaderSlot : 0;
            var pos = g.Party < 0 ? Member(g,leader) : g.Position.World(game.Map.Elevation(g.Position));
            return pos + Vector3.up*1.05f;
        }

        // A battle begun anew while paused asks before its men are in the picture.
        public Vector3 Member(Group group,int member) => group.Id<groups.Count ? groups[group.Id][member].Marker :
            group.Position.World(game.Map.Elevation(group.Position));

        internal Vector3 FollowPoint(Group group,int member,in Motion pose,float height)
        {
            var body=groups[group.Id][member];
            // A casualty keeps the stance he was hit in while the animated torso falls.
            if (pose.Health==Condition.Unable && !pose.Indoors && body.Shown && body.Placed && !body.CarryHidden && body.Act!=null)
                return body.Act.Bone(Takes.Chest).position;
            return (body.CarryMarker ?? Sample(body,pose))+Vector3.up*height;
        }

        internal float CameraFloor(Vector2 at) => game.Map.Size.Inside(at) ? game.Map.ViewedFloor(at) : land.Beyond.Height(at);

        internal sealed partial class Performer
        {
            public Vector3 Pupil => Bone(Takes.Head).TransformPoint(Eye);
            public Vector2 ChestFacing => Turn.Ahead(Heading(Bone(Chest).rotation)).Ground();
            // When the cheek rolls onto the stock, the eye still looks down the sights.
            public Vector3 EyeDirection => Vector3.Slerp(-Bone(Takes.Head).forward,-Gun.forward,OnSight*(1-scan));
            public bool Kicks => kick!=0;
            public Vector3 Fixation => sights && scan==0 ? Eyes.normalized : default;
        }

        internal Figure watchedBody;
        SightGlass sightGlass;
        internal Transform hiddenHead;
        internal readonly List<(SkinnedMeshRenderer skin,Transform[] bones)> headSkins=new();

        internal bool SoldierEye(Group group,int slot,out Vector3 pupil,out Vector3 head,out Vector3 gaze,out Vector2 chest)
        {
            var f=groups[group.Id][slot];
            pupil=head=gaze=default;
            chest=default;
            if (!f.Shown || f.CarryHidden || !f.Placed || f.Act?.Gun==null) return false;
            pupil=f.Act.Pupil;
            head=f.Act.EyeDirection;
            chest=f.Act.ChestFacing;
            // Sweep records the visible aim before the shoulders catch up. For a lost
            // contact use only the reported position, never the enemy's current body.
            gaze=f.Act.Fixation;
            if (gaze==default && group.Reports[slot].News(game.Ticks) is { } news && game.OwnDesk.IsContact(news,game.Ticks))
                gaze=(news.Position-pupil.Ground()).normalized.World(0);
            if (gaze==default && f.Velocity.sqrMagnitude>.09f) gaze=f.Velocity.normalized.World(0);
            if (gaze==default) gaze=f.StreetLook.normalized;
            if (gaze==default) gaze=Turn.Ahead(Turn.Bearing(f.ActionFacing)+f.WatchYaw);
            if (group.Reports[slot].Stance==Stance.Prone)
            {
                var ahead=pupil+gaze;
                if (ahead.y<=CameraFloor(ahead.Ground())) return false;
            }
            return true;
        }

        // Remap only the wearer's skinned head and helmet. Keep the animated head
        // joint live for his gaze, cheek contact, recoil and the next pose.
        internal bool HideHead(Group group,int slot)
        {
            var f=groups[group.Id][slot];
            var head=f.Act.Bone(Takes.Head);
            foreach (var part in f.Renderers)
            {
                if (part is not SkinnedMeshRenderer skin) continue;
                var bones=skin.bones;
                int index=System.Array.IndexOf(bones,head);
                if (index<0) continue;
                if (!hiddenHead)
                {
                    hiddenHead=new GameObject("Hidden head").transform;
                    hiddenHead.SetParent(head,false);
                    hiddenHead.localScale=Vector3.zero;
                }
                headSkins.Add((skin,bones));
                var view=(Transform[])bones.Clone();
                view[index]=hiddenHead;
                skin.bones=view;
                if (skin==f.Magazine?.near) sightGlass??=SightGlass.For(skin,f.Act.Gun,f.EyeCup,f.SightRim);
            }
            if (!hiddenHead) return false;
            watchedBody=f;
            return true;
        }

        internal void LookThrough(Vector3 eye,float dt) => sightGlass?.Look(eye,watchedBody.Act.Kicks,dt);

        internal void HideHelmetNear(Vector3 from,Vector3 pupil) =>
            hiddenHead.localScale=(from-pupil).sqrMagnitude<Skirmish.BodyGap*Skirmish.BodyGap ? Vector3.zero : Vector3.one;

        internal void RestoreHead()
        {
            sightGlass?.Close();
            sightGlass=null;
            foreach (var (skin,bones) in headSkins)
                if (skin) skin.bones=bones;
            headSkins.Clear();
            watchedBody=null;
            if (hiddenHead) Object.Destroy(hiddenHead.gameObject);
            hiddenHead=null;
        }

        internal bool BehindSoldier(Group rider,int slot,Vector3 eye,Vector3 target)
        {
            var line=(target-eye).Ground();
            float length=line.sqrMagnitude;
            if (length<.01f) return false;
            for (int i=0;i<groups.Count;i++)
            {
                var unit=game.OwnGroups[i];
                if (!unit.Stats.Human || !unit.HasReports) continue;
                for (int j=0;j<groups[i].Length;j++)
                {
                    var person=groups[i][j];
                    if (!person.Shown || unit==rider && slot==j) continue;
                    var here=person.Marker;
                    float t=Vector2.Dot((here-eye).Ground(),line)/length;
                    if (t<=0 || t>=1) continue;
                    var cross=Vector3.Lerp(eye,target,t)-here;
                    var stance=unit.Reports[j].Stance;
                    float top=stance==Stance.Prone ? ShotPath.ProneHeight : Skirmish.TorsoHeight(true,stance)+ShotPath.ChestToCrown;
                    if (cross.y>0 && cross.y<top &&
                        cross.Ground().sqrMagnitude<RoadUser.Shoulder*RoadUser.Shoulder) return true;
                }
            }
            return false;
        }

        internal bool VehicleHull(Group group,out Transform body,out Bounds hull)
        {
            var figure=groups[group.Id][0];
            body=figure.Body;
            hull=figure.Vehicle?.Hull ?? default;
            return figure.Shown && figure.Vehicle!=null;
        }

        internal Vector2 LocateMember(Group group,int member)
        {
            ref readonly var report=ref group.Reports[member];
            // A vacancy can already have a new occupant before the next report.
            if (!report.CanFollow) return report.Position;
            if (group.Id<groups.Count)
            {
                var f=groups[group.Id][member];
                if (f.Person.Key==report.Key && f.CarryMarker is Vector3 marker) return marker.Ground();
            }
            return game.FriendlyMotion(group,member,1).Position;
        }

        public int VisibleGroups => groups.Count;
        public static float Radius(Group group) => group.Role switch
        {
            _ when group.Stats.Helicopter => group.Vehicle.Airframe.Radius,
            Role.Tank => 4.5f, Role.IFV => 3.6f,
            Role.Mole => 3.9f, Role.Hauler => 4.3f,
            Role.Warden or Role.AFV or Role.Ambulance => 3.3f, _ => .67f
        };

        // Space out copies as the street is built. A coordinate hash gave
        // adjacent shops the same profile on both sides of the crossing.
        int RoofStyle(Structure house,int count)
        {
            var nearest=Vector3.positiveInfinity;
            foreach (var other in buildings)
            {
                if (other.Data==house || other.Data.Model!=house.Model) continue;
                int style=other.RoofStyle;
                nearest[style]=Mathf.Min(nearest[style],(other.Data.Center-house.Center).sqrMagnitude);
            }
            int best=nearest.y>nearest.x ? 1 : 0;
            return count==3 && nearest.z>nearest[best] ? 2 : best;
        }

        // A new house takes its place in the list before it goes up. One that can't be raised never holds up the next.
        void RaiseNext()
        {
            var b=new Building { Data=game.Structures[buildings.Count] };
            buildings.Enter(b);
            Frame.Each((v:this,b),1,static (x,_) => x.v.Raise(x.b),static (x,_) => Frame.Of(x.b.Data));
        }

        void Raise(Building b)
        {
            var data=b.Data;
            if (data.City!=null) // CityPicture draws all of those together.
            {
                b.LitWindows=!data.Damaged;
                lampsChanged=true;
                return;
            }
            if (data.Ring)
            {
                CampWork(Blueprint.Of(Works.Outpost),data.Center,data.Yaw,shared:true);
                var post=new GameObject(data.Name).transform;
                post.SetParent(root,false);
                post.SetPositionAndRotation(data.Center.World(game.Map.Natural(data.Center)),Quaternion.Euler(0,data.Yaw,0));
                SeatPost(post);
                b.Body=post;
                b.Station=SiteCourses.Station(kit,post,game.Of(data.BuiltBy).Faction);
                return;
            }
            string model=data.Desert ? "Salt"+data.Model : data.Model;
            if (game.Map.Layout.Id==District.Rimewater && model is "Farm" or "Lodge" or "Hangar" or "SignalBox")
                model="Rime"+model;
            var body = Place(model,data.Center,PaintSide(data.BuiltBy),data.Yaw,out var parts);
            b.Body=body;
            b.OpenNest=data.Nest;
            if (data.HasFixedGun)
                if (Backfill(body,data.Row) is Renderer fill)
                    b.Shells.Add(fill);
            char furnishing = (char)('0'+data.Furnishing);
            // Pick a matched intact/damaged pair once. Alternate roofs never
            // enter the shell list, so cuts and collapse can't resurrect them.
            bool sharedWreck=data.Model is "SaltArcade" or "MerchantHouse" or "Slab";
            int style=sharedWreck || data.Model is "Farm" or "Mill" or "Barn" ? RoofStyle(data,data.Model=="Slab" ? 2 : 3) : -1;
            b.RoofStyle=style;
            foreach (var r in parts)
            {
                string name = r.name;
                bool upper = name.Contains("_Upper");
                bool roofDetail=name.EndsWith("_Roof_Detail");
                if (roofDetail || name.EndsWith("_Yard_Detail")) r.gameObject.layer=DetailLayer;
                if (style>=0 && (name.EndsWith("_Roof") || roofDetail || !sharedWreck && name.EndsWith("_RoofDamaged") || name.EndsWith("_Facade")) &&
                    (name.Contains("_Style1_") ? 1 : name.Contains("_Style2_") ? 2 : 0)!=style)
                    r.gameObject.SetActive(false);
                else if (roofDetail) b.RoofDetail=r;
                else if (Stage(name)) r.enabled = false;
                else if (b.Fit(r,name,upper)) { }
                else if (name.Contains("_Rooms"))
                {
                    r.enabled = false;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (name[name.Length-1] != furnishing) r.gameObject.SetActive(false);
                    else if (upper) b.Loft = r;
                    else b.Rooms = r;
                    if (upper) b.Storey.Add((r,r.sharedMaterial,true));
                }
                else if (upper)
                {
                    b.Storey.Add((r,r.sharedMaterial,false));
                    if (name.EndsWith("_ShellDamaged")) b.UpperDamaged = r;
                    else if (name.EndsWith("_Sandbags")) b.UpperSandbags = r;
                    else if (name.EndsWith("_Bunker")) b.UpperBunker = r;
                    else if (name.EndsWith("_Glass")) b.UpperGlass = r;
                    else if (name.EndsWith("_Detail")) b.UpperDetail = r;
                    else b.UpperShell = r;
                }
                else if (name.EndsWith("_Glass")) b.Glass = r;
                else if (name.EndsWith("_Ground")) { b.Ground = r; r.enabled = false; }
                else if (name.EndsWith("_RoofDamaged")) b.RoofDamaged = r;
                else if (name.EndsWith("_Roof")) b.Roof = r;
                else if (name.EndsWith("_ShellDamaged")) b.ShellDamaged = r;
                else if (name.EndsWith("_Sandbags")) b.Sandbags = r;
                else if (name.EndsWith("_Bunker")) b.Bunker = r;
                else if (name.EndsWith("_Rubble")) b.Rubble = r;
                else if (name.EndsWith("_Fallen")) { b.Fallen = r; r.enabled = false; }
                else if (name.EndsWith("_Far")) b.Shells.Add(r);
                else
                {
                    b.Shell = r;
                    b.Shells.Add(r);
                    if (name == model) b.Whole = r;
                }
            }
            b.Paint = b.Shell.sharedMaterial;
            foreach (var part in new[]{b.Roof,b.RoofDamaged,b.RoofDetail}) PaintRoof(b,part);
            b.GlassFilter=PrepareGlass(b.Glass);
            b.UpperGlassFilter=PrepareGlass(b.UpperGlass);
            if (data.CanAdapt)
            {
                DressDistrict(b);
                if (FindPrefab(model+"Far") is GameObject distant) b.Distant=new DistantHouse(this,b,distant);
                DressWalls(b);
                PrepareFalls(b,model);
                b.Entry=FitDoor(b);
                // The two-storey combined shell is only used with the roof on.
                PrepareCut(b,data.TwoStorey ? b.Ground : b.Whole,false);
                PrepareCut(b,b.ShellDamaged,false);
                // Furniture made for the open house is already low enough.
                if (data.Model!="Hangar" && !b.Lower.Floor) PrepareCut(b,b.Rooms,false,true);
                PrepareCut(b,b.UpperShell,true);
                PrepareCut(b,b.UpperDamaged,true);
                if (!b.Upper.Floor) PrepareCut(b,b.Loft,true,true);
                foreach (var r in b.Shells)
                    if (r!=b.Whole) b.Trim.Add(r);
                foreach (var r in new List<Renderer>(b.Trim) { b.Glass,b.Sandbags,b.Bunker })
                    if (r) b.Dress.Add((r,r.sharedMaterial));
            }
            Light(b);
        }

        readonly bool scansLoaded;
        static bool BindScans()
        {
            foreach (string name in new[]{"WallColour","WallNormal","WallFinish","WallWear"})
            {
                var map=Resources.Load<Texture2DArray>("Field/"+name);
                if (!map || map.depth!=(name=="WallWear" ? 3 : 8) || map.mipmapCount<2)
                {
                    Debug.LogError("Missing or incomplete scan array: "+name);
                    return false;
                }
                Shader.SetGlobalTexture("_"+name,map);
            }
            return true;
        }

        void DressWalls(Building b)
        {
            var house=b.Data;
            bool mill=game.Map.Layout.Id==District.Foundry && house.Model=="Mill" && house.Center==new Vector2(797,447);
            bool merchant=game.Map.Layout.Id==District.RedSalt && house.Model=="MerchantHouse" && house.Center==new Vector2(647,526);
            if (!scansLoaded || !mill && !merchant) return;

            // One trial lot per district. Bit 28 is above the damage fields and below the lamp flag.
            Shader.SetGlobalVector("_WallPlan",new Vector4(house.Half.x,house.Half.y,merchant ? 1 : 0,b.RoofStyle));
            // Loose shards move in this same space. Keep their own UVs, as for furniture and glazing.
            foreach (var part in new[]{b.Whole,b.Ground,b.UpperShell,b.ShellDamaged,b.UpperDamaged,b.Roof,b.RoofDamaged})
                if (part is MeshRenderer mesh) mesh.SetShaderUserValue(Scenery | 1u<<28);
        }

        readonly List<int> paneIndices=new();

        MeshFilter PrepareGlass(Renderer glass)
        {
            if (!glass || !glass.TryGetComponent<MeshFilter>(out var filter)) return null;
            var mesh=filter.sharedMesh;
            if (!mesh || !mesh.isReadable) return filter;
            if (wallVertices.Capacity<mesh.vertexCount) wallVertices.Capacity=mesh.vertexCount;
            for (int i=0;i<mesh.subMeshCount;i++)
            {
                int count=(int)mesh.GetIndexCount(i);
                if (paneIndices.Capacity<count) paneIndices.Capacity=count;
            }
            return filter;
        }

        // Test the segment against its own building, then require support from the
        // actual facade. Neither glass nor moving door leaves are part of the shell.
        internal float WallSupport(int id,Vector3 from,Vector3 to,float within,out Vector3 at,out Vector3 normal)
        {
            at=normal=default;
            if ((uint)id>=(uint)buildings.Count) return 0;
            var wall=buildings[id].Data;
            if (wall.Collapsed) return 0;
            var a=wall.ToLocal(from.Ground());
            var path=wall.ToLocal(to.Ground())-a;
            var half=wall.Half;
            float enter=0, exit=1;
            int face=-1;
            for (int k=0; k<2; ++k)
            {
                if (Mathf.Abs(path[k])<1e-5f)
                {
                    if (Mathf.Abs(a[k])>half[k]) return 0;
                    continue;
                }
                float near=(-half[k]-a[k])/path[k], far=(half[k]-a[k])/path[k];
                if (near>far) (near,far)=(far,near);
                if (near>enter) { enter=near; face=k; }
                exit=Mathf.Min(exit,far);
            }
            if (face<0 || enter>exit) return 0;
            var hit=a+path*enter;
            var outward=face==0 ? new Vector2(Mathf.Sign(hit.x),0) : new Vector2(0,Mathf.Sign(hit.y));
            normal=(wall.ToWorld(outward)-wall.Center).World(0).normalized;
            at=wall.ToWorld(hit).World(Mathf.Lerp(from.y,to.y,enter));
            return WallClearance(id,at,normal,within);
        }

        readonly List<Vector3> wallVertices=new();
        // Bend changes positions only. Instances and their deformed copies
        // keep the original single-submesh triangle order from PrepareCut.
        readonly Dictionary<Mesh,int[]> wallTopology=new();
        readonly HashSet<(Vector2,Vector2)> wallEdges=new();

        // One plane of a house, seen from outside and from where it was first hit. Each standing shell keeps the corners
        // of its triangles in it, three by three, and the edges around them.
        sealed class WallFace
        {
            internal Vector3 At, Normal;
            internal readonly (List<Vector2> corners,List<(Vector2 from,Vector2 to)> rim)[] Shells={ (new(),new()),(new(),new()) };
        }

        // Those of the house that was asked about last, for as long as its walls keep their shape.
        readonly List<WallFace> wallFaces=new();
        (int id,int shape,int repair) wallFacesOf;
        int wallFaceCount;

        // How far the wall goes on around a mark on it, in metres, or 0 where there is none. Exact only up to `within`.
        internal float WallClearance(int id,Vector3 at,Vector3 normal,float within)
        {
            var b=buildings[id];
            if (b.Data.Collapsed) return 0;
            if (b.Data.City!=null) return city.Clearance(b.Data,at,normal,within);
            var house=(id,WallState(id).shape,b.Data.Repaired);
            if (house!=wallFacesOf) (wallFacesOf,wallFaceCount)=(house,0);
            WallFace face=null;
            // A tenth of the tolerance is far more than rounding moves the marks of one wall.
            for (int i=0;i<wallFaceCount && face==null;i++)
                if (wallFaces[i].Normal==normal && Mathf.Abs(Vector3.Dot(at-wallFaces[i].At,normal))<.0002f) face=wallFaces[i];
            face??=ReadFace(b,at,normal);
            var off=at-face.At;
            var mark=new Vector2(Vector3.Dot(off,Vector3.Cross(Vector3.up,normal)),off.y);
            // Check both shells at the seam. The deck height and the mesh
            // split need not coincide, particularly after deformation.
            foreach (var (corners,rim) in face.Shells)
            {
                bool supported=false;
                for (int i=0;i<corners.Count && !supported;i+=3)
                {
                    Vector2 p=corners[i]-mark, q=corners[i+1]-mark, r=corners[i+2]-mark;
                    float a=Cross(p,q), c=Cross(q,r), d=Cross(r,p);
                    supported=(a>=0 && c>=0 && d>=0) || (a<=0 && c<=0 && d<=0);
                }
                if (!supported) continue;
                float nearest=float.MaxValue;
                foreach (var (from,to) in rim)
                {
                    var line=to-from;
                    float t=Mathf.Clamp01(Vector2.Dot(mark-from,line)/line.sqrMagnitude);
                    nearest=Mathf.Min(nearest,(from+line*t-mark).sqrMagnitude);
                }
                return Mathf.Max(0,Mathf.Sqrt(nearest)-.002f);
            }
            return 0;
        }

        static float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;

        // Project only exterior triangles into the impact plane. Opposing edges
        // cancel so a diagonal inside a plaster panel cannot split the mark.
        WallFace ReadFace(Building b,Vector3 at,Vector3 normal)
        {
            if (wallFaceCount==wallFaces.Count) wallFaces.Add(new WallFace());
            var face=wallFaces[wallFaceCount++];
            (face.At,face.Normal)=(at,normal);
            var right=Vector3.Cross(Vector3.up,normal);
            var (ground,upper)=(b.StandingLower,b.StandingUpper);
            int shell=0;
            foreach (var (corners,rim) in face.Shells) { corners.Clear(); rim.Clear(); }
            foreach (var (renderer,filter,original,_,_) in b.Sections)
            {
                if (renderer!=ground && renderer!=upper) continue;
                var (corners,rim)=face.Shells[shell++];
                var mesh=b.Broken.TryGetValue(filter,out var part) ? part.copy : original;
                var place=filter.transform.localToWorldMatrix;
                mesh.GetVertices(wallVertices);
                int onPlane=0;
                for (int i=0;i<wallVertices.Count;i++)
                {
                    var d=place.MultiplyPoint3x4(wallVertices[i])-at;
                    // Retain the index and use z as the on-plane flag for every incident triangle.
                    bool flat=Mathf.Abs(Vector3.Dot(d,normal))<=.002f;
                    wallVertices[i]=flat ? new Vector3(Vector3.Dot(d,right),d.y,1) : default;
                    if (flat) ++onPlane;
                }
                if (onPlane<3) continue;
                var wallIndices=wallTopology.TryGetValue(mesh,out var cut) ? cut : wallTopology[original];
                wallEdges.Clear();
                for (int i=0;i<wallIndices.Length;i+=3)
                {
                    var p=wallVertices[wallIndices[i]];
                    var q=wallVertices[wallIndices[i+1]];
                    var r=wallVertices[wallIndices[i+2]];
                    if (p.z==0 || q.z==0 || r.z==0) continue;
                    if (Mathf.Abs(Cross(p,q)+Cross(q,r)+Cross(r,p))<1e-7f) continue;
                    corners.Add(p); corners.Add(q); corners.Add(r);
                    Edge(p,q); Edge(q,r); Edge(r,p);
                }
                rim.AddRange(wallEdges);
            }
            return face;

            void Edge(Vector2 a,Vector2 b)
            {
                if (!wallEdges.Remove((b,a))) wallEdges.Add((a,b));
            }
        }

        // A scenario can add a structure between Update and LateUpdate.
        // Only refresh marks on walls whose models have been placed.
        internal int WallCount => buildings.Count;
        internal (int shape,bool cut) WallState(int id)
        {
            var b=buildings[id];
            // Roof-only movement leaves the backing for wall marks unchanged.
            int shape=b.Data.Collapsed ? -1 : (b.Data.City!=null ? b.Data.FractureRevision : b.WallRevision)+(b.Data.Damaged ? 1 : 0);
            return (shape,b.Inspecting || b.Cut>.02f || b.Data.City!=null && b.Open>.02f);
        }

        // Cut walls at sill height and partitions just above the furniture.
        // Keep the floorboards, footings and stairwell in their original place.
        // All mesh work happens while raising the district, never on hover.
        void PrepareCut(Building b,Renderer renderer,bool upper,bool room=false)
        {
            if (!renderer || !renderer.TryGetComponent<MeshFilter>(out var filter)) return;
            var mesh=filter.sharedMesh;
            if (!mesh || !mesh.isReadable || mesh.subMeshCount!=1) return;
            if (!wallTopology.TryGetValue(mesh,out var shell) &&
                (renderer==b.Whole || renderer==b.Ground || renderer==b.ShellDamaged ||
                 renderer==b.UpperShell || renderer==b.UpperDamaged))
            {
                shell=mesh.triangles;
                wallTopology.Add(mesh,shell);
                if (wallVertices.Capacity<mesh.vertexCount) wallVertices.Capacity=mesh.vertexCount;
            }
            if (!buildings.LowWalls.TryGetValue(mesh,out var low))
            {
                var local=b.Body.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                low=CutInterior(mesh,local,b.Data.Model,upper,room,shell);
                low.UploadMeshData(true);
                buildings.LowWalls.Add(mesh,low);
            }
            b.Sections.Add((renderer,filter,mesh,low,upper));
        }

        internal const float CutSill=.58f, CutRoom=1.05f;
        internal static Mesh CutInterior(Mesh mesh,Matrix4x4 local,string model,bool upper,bool room,int[] shell=null)
        {
            float top=Structure.FloorFor(model)+(upper ? Structure.Upstairs : 0)+(room ? CutRoom : CutSill);
            var inverse=local.inverse;
            var vertices=mesh.vertices;
            var above=new bool[vertices.Length];
            // The furnished mesh includes the flight. Allow its projecting
            // nosings and handrail, but keep the adjacent partitions cut.
            bool stairs=room && !upper && (model is "Farm" or "Mill" || Architecture.Find(model)?.upper==true);
            var well=stairs ? RoofOpening : default;
            for (int i=0;i<vertices.Length;i++)
            {
                var p=local.MultiplyPoint3x4(vertices[i]);
                above[i]=p.y>top && !(stairs && p.x>=well.xMin-.061f && p.x<=well.xMax+.011f &&
                    p.z>=well.yMin-.006f && p.z<=well.yMax+.041f);
            }

            // Keep the tops of the wall blocks that actually cross the cut.
            // Opposite edges meet across the FBX's split normals. A lintel
            // shares corners with both jambs, but has no sides reaching down.
            var indices=shell ?? mesh.triangles;
            var rim=new HashSet<(Vector3,Vector3)>();
            for (int i=0;i<indices.Length;i+=3)
            {
                int a=indices[i], b=indices[i+1], c=indices[i+2];
                if (!above[a] && above[b] && above[c]) rim.Add((vertices[c],vertices[b]));
                if (!above[b] && above[c] && above[a]) rim.Add((vertices[a],vertices[c]));
                if (!above[c] && above[a] && above[b]) rim.Add((vertices[b],vertices[a]));
            }
            // Compact only the cutaway. Impacts need the original triangles above the sill.
            var kept=shell==null ? indices : new int[indices.Length];
            int count=0;
            for (int i=0;i<indices.Length;i+=3)
            {
                int a=indices[i], b=indices[i+1], c=indices[i+2];
                if (above[a] && above[b] && above[c])
                {
                    // Each half of a rectangular cap has two supported edges.
                    int sides=(rim.Contains((vertices[a],vertices[b])) ? 1 : 0)
                        +(rim.Contains((vertices[b],vertices[c])) ? 1 : 0)
                        +(rim.Contains((vertices[c],vertices[a])) ? 1 : 0);
                    if (sides<2) continue;
                    var u=local.MultiplyVector(vertices[b]-vertices[a]);
                    var v=local.MultiplyVector(vertices[c]-vertices[a]);
                    if (Vector3.Cross(u,v).normalized.y<.999f) continue;
                }
                kept[count++]=a;
                kept[count++]=b;
                kept[count++]=c;
            }
            for (int i=0;i<vertices.Length;i++)
            {
                if (!above[i]) continue;
                var v=local.MultiplyPoint3x4(vertices[i]);
                v.y=top;
                vertices[i]=inverse.MultiplyPoint3x4(v);
            }
            var low=Object.Instantiate(mesh);
            low.lodCount=1;
            low.vertices=vertices;
            low.SetTriangles(kept,0,count,0);
            return low;
        }

        static void Toggle(Renderer r,bool on)
        {
            if (r && r.enabled != on) r.enabled = on;
        }

        Transform PlaceRuin(Building b)
        {
            // A house leaves its own walls, floors and heap (Shell.fallen in Art/district.py).
            if (b.Fallen)
            {
                b.Fallen.enabled=true;
                return b.Fallen.transform;
            }
            var s=b.Data;
            return Wreck(s.Model,s.BuiltBy==0 ? default : game.Of(s.BuiltBy).Faction,b.Body.position,s.Yaw);
        }

        // Every ruin is dusted over and burnt around the hit by the same rule in Glazing.shader.
        static uint Burnt(Vector2 hit,float reach,float share)
        {
            static uint Pack(float value,int bits) => (uint)Mathf.Clamp(Mathf.RoundToInt(value),0,(1<<bits)-1);
            return Scenery|Pack(hit.x*4+128,8)|Pack(hit.y*4+128,8)<<8|Pack(reach*4,6)<<16|Pack(share*63,6)<<22;
        }

        // The share of the dust that has come down since `start`, in ticks.
        float Settled(float start) => Mathf.SmoothStep(0,1,(game.Ticks+tickFraction-start)*Skirmish.Step/Dusting);

        static uint SiteDust(float share) => Burnt(default,3,share);

        // The dust settles while the last of the walls comes down.
        void Blacken(Building b)
        {
            if (!b.Ruin) return;
            var s=b.Data;
            float share=b.Last.Began is float start ? Settled(start) : 1;
            uint paint=Burnt(s.BreakOrigin-s.Center,Mathf.Max(2,.8f*Mathf.Max(s.Half.x,s.Half.y)),share);
            if (paint==b.Burnt) return;
            b.Burnt=paint;
            foreach (var part in b.Ruin.GetComponentsInChildren<MeshRenderer>()) part.SetShaderUserValue(paint);
            if (b.Rubble is MeshRenderer spill) spill.SetShaderUserValue(paint);
            b.Last.Cascade?.Paint(paint);
            b.First.Cascade?.Paint(paint);
        }

        // A built work leaves its own parts where they fell, in one mesh for every distance.
        Transform Wreck(string model,Faction faction,Vector3 at,float yaw)
        {
            string name=Blueprint.Fallen(model,faction)+"_Fallen";
            var parts=Prefab(Blueprint.ModelFor(model,faction)).GetComponentsInChildren<MeshRenderer>(true);
            var wreck=new GameObject(name).transform;
            wreck.SetParent(root,false);
            wreck.SetPositionAndRotation(at,Quaternion.Euler(0,yaw,0));
            // Taken over by the other side or blown up unseen, it burnt from the middle.
            Object.Instantiate(System.Array.Find(parts,r=>r.name==name),wreck).SetShaderUserValue(SiteDust(1));
            return wreck;
        }

        void FadePart(Renderer part,Material paint,float amount,MaterialPropertyBlock tint=null)
        {
            bool fading=amount>.02f;
            var material=fading ? faded : paint;
            // Floor, furniture and walls are parts of one picture: only the nearest of them shows, as when they are solid.
            if (part.sharedMaterial!=material) Skin(part,material);
            if (fading)
            {
                var color=tint?.GetColor("_BaseColor") ?? paint.GetColor("_BaseColor");
                color.a=1-amount;
                fade.SetColor("_BaseColor",color);
                FadeMaps(fade,paint);
                part.SetPropertyBlock(fade);
            }
            else if (tint!=null || part.HasPropertyBlock()) part.SetPropertyBlock(tint);
        }

        // The same from the first picture on, whatever happens to the house later.
        void PaintRoof(Building b,Renderer part)
        {
            if (part) FadePart(part,RoofPaint(b),b.Open);
        }
        // Tower blocks that stand together differ in their roofs. Each colour is a paint of its own: with property blocks two
        // towers of one colour were drawn as copies of each other, and one of them took its brick from where the other stands.
        Material RoofPaint(Building b)
        {
            if (!b.Data.Tower) return b.Paint;
            int colour=b.Data.Id%apartments.Length;
            if (!apartments[colour])
            {
                apartments[colour]=new Material(b.Paint) { enableInstancing=false };
                apartments[colour].SetColor("_BaseColor",limewash[colour]);
            }
            return apartments[colour];
        }

        static void Interior(Building b,bool inside,bool upper)
        {
            bool wrecked=inside && b.Data.Damaged;
            Toggle(b.Rooms,inside);
            Toggle(b.Lower.Floor,inside);
            Toggle(b.Lower.Wreck,wrecked);
            Toggle(b.Strewn,inside && (upper || !b.Data.TwoStorey));
            if (b.Storey.Count==0) return;
            Toggle(b.Loft,upper && inside);
            Toggle(b.Upper.Floor,upper && inside);
            Toggle(b.Upper.Wreck,upper && wrecked);
            Toggle(b.RoofStairs,upper && inside);
        }

        // The upper storey of a farmhouse or mill: shown with the roof lifted, cut away
        // (faded, then switched off) while the player looks at the ground floor: the
        // hovered window is downstairs, or, with nothing hovered, most of the garrison is.
        // Rooms draw only while they can be seen.
        void Storeys(Building b,bool near)
        {
            var s = b.Data;
            bool broken = s.Damaged && !s.Collapsed;
            bool upper = !s.Collapsed && b.Cut < .98f, inside = !s.Collapsed && (b.Open > .01f || near);
            Interior(b,inside,upper);
            // Refresh the probes after the damage tint and any floor fade.
            b.LightVersion=-1;
            b.LowerFloor.Restore();
            b.UpperFloor.Restore();
            var exposed=broken ? Exposed(b) : null;
            b.WallsStale=true;
            foreach (var part in new RoomParts(b.Rooms,b.Lower)) part.SetPropertyBlock(exposed);
            bool dressed=!s.Collapsed && b.Stripped<.98f, stripping=dressed && b.Lowered;
            foreach (var trim in b.Trim) Toggle(trim,dressed && !(broken && b.ShellDamaged));
            Toggle(b.Glass,dressed && b.LitWindows);
            Toggle(b.Sandbags,dressed && s.Fortification>=1);
            Toggle(b.Bunker,dressed && s.Fortification>=2);
            if (stripping || b.DressFaded)
                foreach (var (part,paint) in b.Dress) FadePart(part,paint,stripping ? b.Stripped : 0);
            b.DressFaded=stripping;
            if (b.Storey.Count == 0) return;
            // Whole, the house is one mesh; cut, its ground storey and the fading upper one.
            bool intact = !s.Collapsed && !(broken && b.UpperDamaged), split = b.Cut > .02f || b.Inspecting;
            Toggle(b.Whole,intact && !split);
            Toggle(b.Ground,intact && split);
            Toggle(b.UpperDetail,upper && intact && !b.Inspecting);
            Toggle(b.UpperShell,upper && intact && split);
            Toggle(b.UpperDamaged,upper && broken);
            Toggle(b.UpperSandbags,upper && !b.Inspecting && s.Fortification >= 1);
            Toggle(b.UpperBunker,upper && !b.Inspecting && s.Fortification >= 2);
            Toggle(b.UpperGlass,upper && !b.Inspecting && !broken && s.Fortification == 0);
            foreach (var (part,paint,room) in b.Storey)
            {
                if (!part.enabled || !split && !b.Faded && !room) continue;
                FadePart(part,paint,b.Cut,room ? exposed : null);
            }
            b.Faded = split;
        }

        internal void SwitchFloor(Structure house)
        {
            if (house.Id>=buildings.Count) return;
            var b=buildings[house.Id];
            buildings.Schedule(b);
            b.FloorLock=(b.ViewLevel+1)%(house.Levels+(house.RoofAccess ? 1 : 0));
        }

        internal bool LookingDownstairs(Structure house) =>
            house.Id<buildings.Count && buildings[house.Id].ViewLevel==0;

        internal bool LookingAtRoof(Structure house) =>
            house.Id<buildings.Count && house.RoofAccess && buildings[house.Id].ViewLevel==house.Levels;

        // Upstairs people of a building whose upper storey is cut away are not drawn.
        bool CutAway(in Motion pose) => CutAway(pose.Building,pose.Storey);

        bool CutAway(int room,float storey)
        {
            if (storey<=1.2f || room<0 || room>=buildings.Count) return false;
            var b=buildings[room];
            if (b.Data.City!=null) return b.Open>.5f && b.Data.LevelAt(storey)>b.ViewLevel;
            return b.Cut>.5f || storey>Structure.Upstairs+1.2f && b.Open>.5f && !OnFlight(storey);
        }

        // Between the open upper floor and the roof the stairs carry him, so both stay in view.
        static bool OnFlight(float storey) => storey>Structure.Upstairs+.1f && storey<2*Structure.Upstairs-.25f;

        // Both ground views see more the farther they look.
        internal readonly struct FigureFrame
        {
            readonly Matrix4x4 eye;
            readonly float aspect,height,widens,far;

            public FigureFrame(Camera camera)
            {
                eye=camera.worldToCameraMatrix;
                aspect=camera.aspect;
                far=camera.farClipPlane;
                (height,widens)=camera.orthographic ? (camera.orthographicSize,0f) :
                    (0f,Mathf.Tan(.5f*camera.fieldOfView*Mathf.Deg2Rad));
            }

            // Heads, prone legs and booms can remain visible after the root leaves the close view.
            static Vector3 Limits(float width,float height,float extent) => new(
                width+Mathf.Max(.32f*width,extent),
                -height-Mathf.Max(.8f*height,extent),
                height+Mathf.Max(.5f*height,extent));

            public bool Contains(Vector3 at,Role role)
            {
                float depth=-(eye.m20*at.x+eye.m21*at.y+eye.m22*at.z+eye.m23);
                if (widens>0 && (depth < -15 || depth>far+15)) return false;
                float open=height+widens*depth;
                // The Mi-8's rotor reaches 14.2 m ahead of its middle, the Z-8L's tail 13.6 m behind.
                var limits=Limits(open*aspect,open,Profile.Roster[(int)role].Human ? 1.8f :
                    Profile.Roster[(int)role].Helicopter ? 15 :
                    role==Role.Katyusha ? 8.6f : role==Role.Sokol ? 8 :
                    role is Role.Mole or Role.Branik ? 7.4f : 5.5f);
                float x=eye.m00*at.x+eye.m01*at.y+eye.m02*at.z+eye.m03;
                if (Mathf.Abs(x)>=limits.x) return false;
                float y=eye.m10*at.x+eye.m11*at.y+eye.m12*at.z+eye.m13;
                return y>limits.y && y<limits.z;
            }
        }

        static bool InFrame(Camera camera,Vector3 at,Role role) => new FigureFrame(camera).Contains(at,role);

        readonly ThroughHouses through;
        bool rigPrepared;
        public void Display(Camera camera,float dt,float phase,float fraction,Dictionary<int,Sighting> picture,HashSet<int> open,FieldGame owner=null)
        {
            BeginPicture(camera,fraction,owner);
            effects.BurningOutside.Clear();
            LocalTraverse(owner,dt,fraction);
            long t=Timings.Now;
            var (survey,real)=DrawGround(camera,phase,fraction,dt,owner);
            t=Timings.Lap(Timings.Part.Ground,t);
            buildings.Draw(this,camera,AirFeed ? 1 : real,open,survey,levels.ThroughWindows);
            if (!NoCity) Frame.Part((v:this,camera),static x => x.v.townShadows.Draw(x.v,x.camera));
            if (city!=null && !NoCity) Frame.Part((city,camera),static x => x.city.Draw(x.camera));
            SyncGroups(displaying:true);
            construction.Draw(this,dt,phase,owner);
            t=Timings.Lap(Timings.Part.Buildings,t);
            Frame.Part(this,static v => v.Mortars(v.tickFraction));
            var frame=new FigureFrame(camera);
            groups.Draw(this,frame,fraction,phase,dt);
            t=Timings.Lap(Timings.Part.Figures,t);
            DrawContacts(frame,phase,dt,picture);
            Timings.Lap(Timings.Part.Contacts,t);
            // LateUpdate submits the finished bones before the weapon effects.
            // Standalone display probes have no such late pass.
            pendingFrame=owner;
            posePending=true;
            if (owner==null) RenderEffects(camera,phase,fraction,open);
        }

        (float Age,float Wind) dustFront;
        bool fieldJobs;

        void BeginPicture(Camera camera,float fraction,FieldGame owner)
        {
            tickFraction=fraction;
            dustFront=effects.Storm.Front(game.Ticks,fraction);
            fieldJobs=game.Engineering.Jobs.Count!=0 || game.Own.Claims.Count!=0 ||
                game.Deployed.All.Exists(static item=>item.Kind==FieldOp.Camouflage && item.Builder!=null) ||
                game.Own.Phones.Exists(static line=>line.Builder!=null);
            displayed=camera;
            lowView=owner?.Rig.LowView==true;
            AirFeed=owner!=null && owner.InAir;
            LensDrone=owner?.LensDrone ?? -1;
            Frame.Part(this,static v => v.game.VisibleEnemyDrones(v.tickFraction,v.AirFeed,v.SeenDrones));
            // Compensate for the moving light in broad steps. Repaint only
            // when a visible rig actually crosses a step or changes mode.
            through.Begin(camera,game.Ticks+fraction,!lowView && !AirFeed && LensDrone<0);
            thermalGain=AirFeed && owner.Infrared ?
                Mathf.Clamp(Mathf.Round(8/Mathf.Max(.4f,RenderSettings.sun.intensity)),2,18) : 0;
            footing.Begin();
            assistance.Clear();
            contactPatients.Clear();
            ++wearPass;
            Frame.Each(this,performing.Count,static (v,i) => v.performing[i].Fall.Restore(),performer);
            performing.Clear();
            Frame.Part(this,static v => v.contactScenery.Sync(v.game.Map));
        }

        (bool survey,float real) DrawGround(Camera camera,float phase,float fraction,float dt,FieldGame owner)
        {
            bool survey=AirFeed || owner?.Display?.SupplyOpen==true;
            levels.Apply(camera,game.Ticks+fraction,AirFeed,survey);
            groundBlend=levels.FineBlend(7);
            gestureBlend=Mathf.SmoothStep(0,1,levels.FineBlend(4));
            contactBlend=1-Mathf.SmoothStep(0,1,(FieldCamera.NearSize(camera)-9)/7);
            // The fog lifts and houses open while the battle is paused, so in the game both keep the screen's own time.
            // A picture drawn without the game has only the time it is handed.
            float real=owner!=null ? Time.deltaTime : dt;
            long observing=Timings.Now;
            Frame.Part((v:this,owner,real),static x => x.v.sight.Update(x.v.game,x.owner?.Lan.LocalSeat ?? -1,x.v.AirFeed,
                x.v.RevealEnemies,x.real));
            sight.ShowFrom(owner);
            Timings.Lap(Timings.Part.GroundSight,observing);
            PaintWalks();
            Frame.Part((v:this,phase,covered:NoPlants || owner?.Rig.Covered==true),static x =>
                x.v.land.Render(x.v.displayed,x.phase,x.v.game.Ticks+x.v.tickFraction,x.v.game,x.covered));
            return (survey,real);
        }

        internal sealed class GroupPictures : List<Figure[]>
        {
            public readonly DistantSoldiers Overview;
            public int People;

            public GroupPictures(FieldView view) => Overview=new DistantSoldiers(view);

            readonly List<Figure> bodies=new();

            public void SyncBodies(Skirmish game)
            {
                var losses=game.OwnDesk.LeftBehind;
                while (bodies.Count<losses.Count)
                {
                    var (group,slot,key,pose)=losses[bodies.Count];
                    ref var current=ref this[group.Id][slot];
                    // Keep the actual fall, including its settled bones. A late first view may have missed several recruits.
                    if (current.Person.Key==key)
                    {
                        var recruit=game.Sections(group.Side)[group.Id].People[slot];
                        bodies.Add(current);
                        var incoming=current.Incoming;
                        current.Incoming=null;
                        if (incoming!=null && incoming.Person.Key!=recruit.Key) DestroyFigure(incoming);
                        current=incoming?.Person.Key==recruit.Key ? incoming : Register(group.Member(slot),recruit.Key,recruit.Kit);
                    }
                    else
                    {
                        var body=Register(group.Member(slot),key,pose.Kit);
                        Dress(body,key,pose.Kit,game.BattleEvents.Face(key));
                        bodies.Add(body);
                    }
                }
                Overview.Reserve(People+bodies.Count+Count);
            }

            public void Draw(FieldView view,in FigureFrame frame,float fraction,float phase,float dt)
            {
                view.rigPrepared=false;
                Overview.Begin();
                Frame.Each((v:view,frame,fraction,phase,dt),Count,static (x,id) =>
                {
                    var v=x.v;
                    Group g = v.game.OwnGroups[id];
                    var team = v.groups[id];
                    if (g.ReportedAt<0 || g.Safe || v.Deserted && g.Stats.Human)
                    {
                        foreach (var member in team)
                        {
                            Show(member,false);
                            if (member.Incoming!=null) Show(member.Incoming,false);
                        }
                        return;
                    }
                    var section=g.Stats.Human ? v.game.Sections(g.Side)[id] : null;
                    var people=section?.People;
                    if (section?.Arrival is { } walk)
                    {
                        var f=team[walk.Slot].Incoming ??=Register(g.Member(walk.Slot),section.RecruitKey,walk.Marcher.Kit);
                        var pose=walk.At(v.game.Ticks,x.fraction);
                        DrawMember(v,g,walk.Slot,f,section.RecruitKey,pose,x.frame,x.fraction,x.phase,x.dt,false);
                    }
                    bool rescue=people!=null && System.Array.Exists(people,static p=>p.InCare);
                    Frame.Each((v,g,team,people,x.frame,x.fraction,x.phase,x.dt,rescue),team.Length,static (x,i) =>
                    {
                        var (v,g,team,people,frame,fraction,phase,dt,cover)=x;
                        var game=v.game;
                        bool human=g.Stats.Human;
                        var f = team[i];
                        if (f.Incoming is { } recruit && people[i].Team.Arrival?.Slot!=i)
                        {
                            // Recovered casualties have no body to transfer in SyncBodies.
                            f.Incoming=null;
                            if (people[i].Key==recruit.Person.Key)
                            {
                                DestroyFigure(f);
                                f=team[i]=recruit;
                            }
                            else DestroyFigure(recruit);
                        }
                        var pose = game.FriendlyMotion(g,i,fraction);
                        if (!pose.Aboard && !pose.Roping) f.Cabin=null;
                        if (g==v.turningGun) pose=v.LocalMotion(g,pose);
                        f.GuardAid=cover && pose.Pose==Duty.Waiting;
                        if (!pose.Aboard || f.Entry?.Carrier!=pose.CarrierKey) f.Entry=null;
                        if (pose.CarrierKey<0 || pose.Transit>0) f.Rises=null;
                        f.Exit=human && pose.CarrierKey>=0 ? v.VehicleStep(g,i,pose,f,phase,dt) : default;
                        if (pose.Aboard && !f.Exit.Active)
                        {
                            Show(f,false);
                            ResetPlacement(f);
                            f.DisplayPoint=v.Sample(f,pose.Position);
                            return;
                        }
                        // The roll call can still name the dead man when his replacement starts walking.
                        int key=human ? people[i].Key : g.Reports[i].Key;
                        bool gone=!human && game.People[key].Scrapped;
                        if (pose.Recovered || gone && v.RevealEnemies || v.Deserted && !pose.Dead) { Show(f,false); return; }
                        if (human)
                        {
                            // The roster can name a veteran after his figure was first dressed.
                            int look=game.BattleEvents.Face(key);
                            if (f.Person.Key!=key) Outfit(f,key,pose.Kit,look);
                            else if (f.Person.Look!=look) Dress(f,key,pose.Kit,look);
                        }
                        if (!human) v.ClearCamp(pose.Position,pose.Facing,Routes.WreckSize(g));
                        DrawMember(v,g,i,f,key,pose,frame,fraction,phase,dt,gone);
                    },static (x,i) => Frame.Of(x.g,i),static (x,i) => Show(x.team[i],false));
                    if (Profile.IsLauncher(g.Role)) v.FinishExchange();
                },static (x,id) => Frame.Of(x.v.game.OwnGroups[id]));
                Frame.Each((v:view,frame,fraction,phase,dt),bodies.Count,static (x,n) =>
                {
                    var (g,slot,key,pose)=x.v.game.OwnDesk.LeftBehind[n];
                    var f=x.v.groups.bodies[n];
                    if (g.Safe || x.v.Deserted) { Show(f,false); return; }
                    DrawMember(x.v,g,slot,f,key,pose,x.frame,x.fraction,x.phase,x.dt,false);
                },static (x,n)=>x.v.Named(x.v.groups.bodies[n]),static (x,n)=>Show(x.v.groups.bodies[n],false));
                Overview.Draw(view.displayed);
            }

            static void DrawMember(FieldView v,Group g,int i,Figure f,int key,in Motion pose,in FigureFrame frame,
                float fraction,float phase,float dt,bool gone)
            {
                var game=v.game;
                bool human=g.Stats.Human;
                f.Wear.Observe(game.Map,key,f.ModelRole,pose,game.Ticks,v.wearPass,f.Vehicle?.Track ?? 0);
                v.buildings.Observe(v,pose);
                Vector3 coordinate=v.Sample(f,pose);
                var lift=f.Vehicle?.Lift;
                bool docked=false;
                if (lift!=null)
                {
                    lift.Mark(f.Placed);
                    lift.Stop.Serve(pose,game.People[key].Team,game.Ticks+fraction);
                    docked=lift.Holds(v.displayed,game.Map);
                }
                bool inFrame=(docked || v.watchedBody==f || frame.Contains(coordinate,g.Role)) && !v.CutAway(pose);
                // Keep the mesh that witnessed take-off until contact. A
                // newly bound skeleton has no outgoing stride to launch.
                if (human) v.ReceiveCall(f,g,i,pose,dt);
                bool distant=human && v.watchedBody!=f && !f.Called && f.Signal<=0 && v.levels.Overview(g.Id,coordinate);
                if (inFrame && pose.Blast.Push>0 && (game.Ticks-pose.Blast.Tick+fraction)*Skirmish.Step<FallDynamics.Sleep)
                {
                    if (f.Placed) distant=false;
                    else if (f.Distant.Follows(v.wearPass,phase,dt,pose.Position)) distant=true;
                }
                // The overview mesh cannot clear a wall or carry another figure.
                bool draw=inFrame && (!distant || f.Exit.Active || pose.ClimbTicks>0 || pose.Pose is Duty.Carrying or Duty.Evacuated ||
                    f.InTransfer || f.ClipName=="Carry");
                // As with contacts, prepare at most one unseen rig per pass.
                // Anyone in view gets their full rig before this frame's pose.
                if (f.Renderers==null && (draw || !v.rigPrepared))
                {
                    v.BindMember(f,g,i,1);
                    v.rigPrepared=true;
                }
                if (human && (pose.InjuryTick>=0 || f.Wound.Active)) v.ObserveWound(f,pose,draw);
                if (!draw)
                {
                    if (inFrame)
                    {
                        var body=v.DistantPose(f,pose,coordinate.y,phase,dt);
                        v.groups.Overview.Add(f,pose.Kit.Load,body);
                    }
                    else f.DisplayPoint=coordinate;
                    if (!human && pose.Wear>0 && !gone && !v.CutAway(pose) && v.InPicture(coordinate))
                        v.FireOutside(g.Vehicle,g.Role,key,pose,coordinate,phase,true);
                    Show(f,false);
                    f.Placed=false;
                    lift?.Display(v,f.Phase,phase,dt,false,pose,0);
                    return;
                }
                Show(f,true);
                v.through.Mark(f,coordinate,g.Side,pose);
                if (!human) v.Opacity(f,v.HullAlpha(key,pose,game.Ticks+fraction));
                f.Vehicle?.Observe(pose,pose.Dead || gone ? null : game.People[key],game.Ticks+fraction,true);
                f.PassingTube=pose.AssistedReload && pose.Labour!=Labour.Feed;
                if (f.SpareTube && f.SpareTube.gameObject.activeSelf!=pose.CarriesTube)
                    f.SpareTube.gameObject.SetActive(pose.CarriesTube);
                v.Animate(f,pose,coordinate.y,phase,dt,f.Signal>0 && f.Leads);
                lift?.Display(v,f.Phase,phase,dt,true,pose,0);
                if (NeedsHelp(f,pose))
                {
                    bool paired=game.FriendlyHelper(g,i,out int teamId,out int slot);
                    v.QueueRescue(f,paired ? v.groups[teamId][slot] : null);
                }
            }
        }

        void DrawContacts(in FigureFrame frame,float phase,float dt,Dictionary<int,Sighting> picture)
        {
            Frame.Part((v:this,frame,phase,dt,picture),static x => x.v.Contacts(x.frame,x.v.tickFraction,x.phase,x.dt,x.picture));
            Frame.Part((v:this,phase,dt),static x => x.v.DrawCamp(x.phase,x.dt));
            Frame.Part(this,static v => v.ReleaseIdleTracks());
            Frame.Part(this,static v => v.DrawVehicleParts());
            Frame.Part(this,static v => v.DrawEw());
            Frame.Part(this,static v => v.MoveDoors(v.game.Ticks+v.tickFraction));
            Frame.Part(this,static v => v.footing.End());
            Frame.Part(this,static v => v.MatchRescues());
        }

        internal void RenderEffects(Camera camera,float phase,float fraction,HashSet<int> open)
        {
            long start=Timings.Now;
            Frame.Part((v:this,camera,phase,fraction,open),static x => x.v.effects.Render(x.camera,x.phase,x.v.game,x.fraction,x.open,x.v));
            if (drawYards) Frame.Part((v:this,camera),static x => x.v.DrawYards(x.camera));
            Timings.Lap(Timings.Part.Effects,start);
        }

        (Mesh grip,Mesh end) netCord,phoneCord;
        // A cable or a net stay uses the strand grip, without the barbs. Both ends fall to the ground.
        const float CordHalf=.3f;
        Transform Cord(Transform chest,string name,out Renderer[] parts)
        {
            bool phone=name==nameof(Performer.Kit.PhoneWire);
            ref var cord=ref (phone ? ref phoneCord : ref netCord);
            if (!cord.grip)
            {
                float diameter=phone ? PhoneWidth : .010f;
                var tile=phone ? PhoneRubber : Tile.Web;
                kit.Start();
                kit.Beam(0,tile,Vector3.left*CordHalf,Vector3.right*CordHalf,diameter,diameter);
                cord.grip=Bake(kit,name);
                // A slack end leaves the hand steeply and meets the ground horizontally.
                kit.Start();
                var last=Vector3.up;
                for (int i=1;i<=6;i++)
                {
                    float along=i/6f;
                    var next=new Vector3(0,(1-along)*(1-along),along);
                    kit.Beam(0,tile,last,next,diameter,diameter);
                    last=next;
                }
                cord.end=Bake(kit,"Loose end");
            }
            var line=AttachMesh(chest,cord.grip,WorksPaint);
            parts=new Renderer[]{line,AttachMesh(line.transform,cord.end,WorksPaint),AttachMesh(line.transform,cord.end,WorksPaint)};
            return line.transform;
        }

        static void LayEnds(Figure f)
        {
            var line=f.Tool.part;
            for (int i=0;i<2;i++)
            {
                float side=i==0 ? -1 : 1;
                var from=line.TransformPoint(Vector3.right*(side*CordHalf));
                var end=f.DisplayPoint+Turn.Rot(f.Bearing,new Vector3(side,0,-1).normalized*Performer.Stretch)*f.Stature;
                end.y=f.Fall.Surface.Floor(end);
                var run=end-from;
                run.y=0;
                var tail=line.GetChild(i);
                tail.SetPositionAndRotation(new Vector3(from.x,end.y,from.z),run==default ? Quaternion.identity : Quaternion.LookRotation(run));
                tail.localScale=new Vector3(1,(from.y-end.y)/f.Stature,run.magnitude/f.Stature);
            }
        }

        Transform AttachKit(Figure f,Transform chest,string name)
        {
            int side=f.ContactSide==0 ? 1 : PaintSide(f.ContactSide);
            var part=name==nameof(Performer.Kit.Round) ? LooseRound(f.Army,side,out var pieces) :
                name is nameof(Performer.Kit.Cord) or nameof(Performer.Kit.PhoneWire) ?
                Cord(chest,name,out pieces) : Make(name,side,out pieces);
            part.SetParent(chest,false);
            f.Add(pieces);
            // A first sighting may still be fading in when the tool arrives.
            if (f.Opacity<1) foreach (var piece in pieces) Skin(piece,Thin(piece.sharedMaterial));
            f.Wear.Dirty=true;
            return part;
        }

        void CarryMortar(Figure f,in PersonalKit kit,bool laid)
        {
            // The first contact can precede identification of the man's pack slot.
            bool carrying=!laid && kit.CrewPackGroup is 0 or 1 && kit.Load!=FieldLoad.NoPack;
            if (carrying && !f.MortarLoad)
            {
                var skin=(SkinnedMeshRenderer)f.Renderers[0];
                var chest=System.Array.Find(skin.bones,bone=>bone.name=="Chest");
                var part=kit.CrewPackGroup==0 ? "Barrel" : "Plate";
                f.MortarLoad=AttachKit(f,chest,Emplacement.Model(f.Army)+part);
            }
            if (f.MortarLoad && f.CarryingMortar!=carrying)
                f.MortarLoad.gameObject.SetActive(carrying);
        }

        readonly List<Transform>[] tubes={ new(), new(), new(), new() };
        readonly int[] usedTubes=new int[4];
        readonly HashSet<int> deployedCarriers=new();
        // Each laid mortar where its crew set it down, pointed along its lay:
        // the company's always, the enemy's while their crew is in sight. The
        // tube settles a few centimetres into the ground as each round leaves.
        void Mortars(float fraction)
        {
            deployedCarriers.Clear();
            System.Array.Clear(usedTubes,0,usedTubes.Length);
            var emplacements=RevealEnemies ? game.AllEmplacements : game.Emplacements;
            for (int i=0;i<emplacements.Count;i++)
            {
                var e=emplacements[i];
                if (!e.Laid || Deserted || AirFeed && e.Side!=game.Viewer) continue;
                deployedCarriers.Add(e.TubeCarrier);
                deployedCarriers.Add(e.PlateCarrier);
                int army=(int)e.Equipment;
                var pool=tubes[army];
                int index=usedTubes[army]++;
                if (index==pool.Count) pool.Add(Make(Emplacement.Tube(e.Equipment),ArmyPaint(e.Equipment,e.Side),out _));
                var tube=pool[index];
                if (!tube.gameObject.activeSelf) tube.gameObject.SetActive(true);
                float since=game.Ticks+fraction-(e.Fired-Person.FireGestureTicks);
                float kick=since>=0 && since<3 ? .035f*Mathf.Sin(since*Mathf.PI/3) : 0;
                tube.SetPositionAndRotation(e.Base(game.Map)-Vector3.up*kick,e.Rotation);
            }
            for (int army=0;army<tubes.Length;army++)
                for (int i=usedTubes[army];i<tubes[army].Count;i++)
                    if (tubes[army][i].gameObject.activeSelf) tubes[army][i].gameObject.SetActive(false);
        }

        // Hide without deactivating: re-enabling a skinned, animated body costs
        // far more than switching its renderers, and bodies cross the frame edge constantly.
        static void Show(Figure f,bool on)
        {
            if (f.Shown == on) return;
            f.Shown = on;
            f.CarryHidden=false;
            if (!on) f.Vehicle?.Lift?.Hide();
            foreach (var r in f.Renderers)
                if (r is not null) r.forceRenderingOff = !on;
            // His gun or his seat brings each man back once it has moved him to where he belongs.
            if (!on) ShowCrew(f,false);
            // His kit is culled with him. A paused return reuses this exact pose.
            if (!on && f.Animation) f.Placed=false;
        }

        static Quaternion Heading(Figure f,Vector2 forward,float dt,bool foot,bool returning=false)
        {
            bool continuous=f.Placed || returning;
            if (continuous && dt==0 || forward.sqrMagnitude < .001f) return f.Bearing;
            Quaternion goal = Quaternion.LookRotation(-forward.World(0));
            float rate=foot ? 386 : f.Vehicle?.Rotor?.YawRate ?? 119;
            f.Bearing = continuous ? Quaternion.RotateTowards(f.Bearing,goal,dt*rate) : goal;
            return f.Bearing;
        }

        // Terrain changes as cuts and surveyed shell holes arrive. Keep this separate from
        // DisplayPoint, which may be smoothed or offset inside a room.
        Vector3 Sample(Figure f,Vector2 point)
        {
            var map=game.Map;
            int revision=map.GroundVersion;
            if (f.SampleCuts!=revision || !f.SamplePoint.Equals(point))
            {
                f.SamplePoint=point;
                f.SampleCuts=revision;
                f.SampleTilt=default;
                f.SampleWeight=map.CutWeight(point);
                f.SampleNatural=map.Natural(point);
                f.SampleHeight=map.GroundHeight(point,f.SampleWeight,f.SampleNatural);
            }
            return point.World(f.SampleHeight);
        }

        static void ResetPlacement(Figure f)
        {
            f.Placed=false;
            f.Distant=default;
            f.OverviewFrame=-1;
            f.PosedPhase=float.NegativeInfinity;
            f.Listening=0;
            f.Retake=f.Signal=0;
            f.ActionUntil=0;
        }

        // Cull, pick and draw against the same floor, including on first sight.
        // A storey can change without a change of horizontal position or terrain.
        Vector3 Sample(Figure f,in Motion pose,Vector2 offset=default)
        {
            // A frame can skip the entire exit and approach. Keep ordinary walks into the hall continuous.
            bool skippedExit=f is { LastPost:>=0 } &&
                (f.LastRoom!=pose.Building || pose.Post>=0 && f.LastPost!=pose.Post);
            // A new report can skip the stairs without moving a step across the map.
            float rise=f!=null ? pose.Storey-f.LastFloor : 0;
            // A roofed nest keeps the room ID but lowers the whole floor at once.
            // Interpolating down from the old deck leaves the crew above the roof on pause.
            bool newDeck=pose.Indoors && f!=null && f.LastRoom==pose.Building && f.LastDeck!=pose.Lift;
            bool ejectedCasualty=!pose.Indoors && f is { LastRoom:>=0 } && Fallen(pose);
            if (pose.Pose!=Duty.Evacuated && (newDeck || skippedExit || ejectedCasualty || rise*rise>=MaxStepSquared))
            {
                ResetPlacement(f);
                if (ejectedCasualty) f.Hit=default;
            }
            var point=pose.Position+offset;
            if (pose.FlightHeight>0 || pose.FlightLevel!=0) return point.World(pose.FlightLevel);
            if (pose.Roping) return point.World(pose.Lift);
            if (pose.BelowDeck) return point.World(game.Map.Bed(point));
            if (pose.Building>=0)
                return point.World(game.Map.SightBase(point,game.Structures[pose.Building])+pose.Lift+pose.Storey);
            var ground=f==null ? point.World(game.Map.GroundHeight(point)) : Sample(f,point);
            ground.y+=pose.Mound;
            return ground;
        }

        static bool PlaceAtPost(Figure f,in Motion pose,Structure building,bool fallen,bool continuous,
            float dt,ref Vector2 point)
        {
            bool window=building!=null && building.HasPort(pose.Post) && !fallen &&
                pose.Pose==Duty.Holding && !pose.Throwing && !pose.Diving;
            if (window)
            {
                // A first sighting can be paused. Ease in only on a visible approach.
                bool raised=!pose.Ducked && (pose.Exposed || pose.Aiming);
                if (!continuous || f.LastRoom!=pose.Building || f.LastPost!=pose.Post)
                {
                    // A cut to a different post has no intervening steps to turn him.
                    if (dt==0) f.Placed=continuous=false;
                    f.Rise=!continuous && raised ? 1 : 0;
                    f.RiseVelocity=0;
                }
                // At fast forward several simulation ticks can pass between pictures.
                int steps=Mathf.CeilToInt(dt/Skirmish.Step);
                for (int i=0;i<steps;i++)
                    f.Rise=Mathf.SmoothDamp(f.Rise,raised?1:0,ref f.RiseVelocity,raised?.19f:.24f,2.8f,dt/steps);
                // KneelAim and Aim put the muzzle at 1.02 and 1.38 m at bind scale.
                float height=building.PortHeight(pose.Post,pose.Stance);
                f.PortHeight=height;
                float standing=1.38f*f.Stature;
                f.Standing=Mathf.InverseLerp(1.02f*f.Stature,standing,height)*f.Rise;
                f.PortLift=Mathf.Max(0,height-standing)*f.Rise;
                f.MountEdge=pose.Post==0 && Profile.IsLauncher(f.ModelRole) && pose.TubeUp ? building.GripEdge.World(0) : default;
                var post=building.Post(pose.Post);
                // The authored post already sits inside the sill, clear of the aisle.
                var side=Vector2.ClampMagnitude(building.Cover(pose.Post)-post,.13f);
                var desired=post+side*(1-f.Rise);
                point=continuous && (f.DisplayPoint.Ground()-desired).sqrMagnitude<1
                    ? Vector2.MoveTowards(f.DisplayPoint.Ground(),desired,dt*.65f) : desired;
            }
            else
            {
                if (!fallen && building!=null && continuous && f.LastRoom==pose.Building &&
                    (point-f.DisplayPoint.Ground()).sqrMagnitude<1)
                    point=Vector2.MoveTowards(f.DisplayPoint.Ground(),point,dt*2.4f);
                f.LeaveSill(continuous && !fallen && building!=null && f.LastRoom==pose.Building &&
                    f.LastFloor==pose.Storey && !pose.Diving && !pose.Throwing,dt);
            }
            f.LastRoom=pose.Building;
            f.LastPost=pose.Post;
            f.LastFloor=pose.Storey;
            f.LastDeck=pose.Lift;
            return window;
        }

        Figure FriendlyFigure(int id,int slot)
        {
            return id>=0 && id<groups.Count && slot>=0 && slot<groups[id].Length ? groups[id][slot] : null;
        }

        // Whether that round left a rifle with a suppressor.
        internal bool Suppressed(in Shot shot) => shot.Weapon is Weapon.Rifle or Weapon.Marksman &&
            (shot.Side==game.Viewer ? FriendlyFigure(shot.Shooter,shot.Slot) : sightings.GetValueOrDefault(shot.Shooter))?.Suppressor==true;

        int SeenLaunch(Figure f,int until,out Vector2 rifleFacing)
        {
            // The newest round owns the gesture. A launcher lowers sooner than a rifle.
            rifleFacing=default;
            var shots=ShotPoses;
            for (int i=shots.Count-1;i>=0;i--)
            {
                var shot=shots[i];
                if (shot.Tick<until-Person.FireGestureTicks) break;
                if (shot.Side==game.Viewer ? FriendlyFigure(shot.Shooter,shot.Slot)!=f :
                    f.ActiveIndex<0 || shot.Shooter!=f.Person.Key) continue;
                if (!ShowsLaunch(shot)) return -1;
                // A close obstruction can be behind the barrel. Stay on the sight line.
                if (!shot.Travelling && shot.Tick==until-Person.FireGestureTicks &&
                    (shot.Impact-shot.Muzzle).Ground().sqrMagnitude>=4)
                    rifleFacing=(shot.Impact-shot.Muzzle).Ground().normalized;
                return shot.Tick;
            }
            return -1;
        }

        void Animate(Figure f,in Motion pose,float height,float phase,float dt,bool signal)
        {
            var role=f.ModelRole;
            bool human=Profile.Roster[(int)role].Human;
            if (human)
            {
                var kit=pose.Kit;
                // Everyone keeps his own pack on. Only the tube and plate come off it and stand on the ground.
                if (role==Role.Mortar) CarryMortar(f,kit,deployedCarriers.Contains(f.Person.Key));
                if (!f.Person.Wearing(kit)) Dress(f,f.Person.Key,kit);
                if (f.RaidSlot>=0 && f.GogglesDown!=(Landscape.DaylightFactor==0))
                    FitGoggles(f,f.Person.Face);
                SetHeat(f,pose);
                if (f.Wear.Dirty) Opacity(f,f.Opacity,true);
            }
            bool fallen=human && Fallen(f,pose);
            // A stride can trail its goal. Restoring the drawn root here would
            // solve the elbows again even when the camera alone moved.
            bool returning=!f.Placed && f.Distant.Follows(wearPass,phase,dt,pose.Position);
            if (!f.Placed && !fallen && dt==0 && f.Point==pose.Position && (!human || f.ClipName!=null) &&
                (f.PosedPhase==phase || human && returning && phase<=f.PosedPhase+Skirmish.Step))
            {
                f.Placed=true;
                f.DisplayPoint=f.Act?.Goal ?? f.Body.position;
                returning=false;
            }
            if (fallen) f.RejoinOffset=Vector2.zero;
            var point=pose.Position;
            if (f.RejoinOffset!=Vector2.zero)
            {
                // The way was clear when it set off. Cutting it short at a corner would be a jump.
                f.RejoinOffset=Vector2.MoveTowards(f.RejoinOffset,Vector2.zero,dt*CatchUp(f));
                point+=f.RejoinOffset;
                if (f.RejoinOffset!=Vector2.zero) height=Sample(f,pose,f.RejoinOffset).y;
            }
            var forward=pose.DisplayFacing;
            var building=pose.Building>=0 ? game.Structures[pose.Building] : null;
            // A throw can start or be cancelled while paused. Keep the outgoing
            // grip and sill pose together until the arm has time to move.
            if (human && dt==0 && f.Placed && phase==f.PosedPhase && pose.Position==f.Point &&
                pose.Post>=0 && pose.Building==f.LastRoom && pose.Post==f.LastPost && !fallen &&
                !pose.Firing && (pose.Throwing || f.ClipName=="Throw"))
            {
                f.Advanced=f.Fired=false;
                performing.Add(f);
                return;
            }
            bool newAction=(pose.Firing || pose.Throwing) && f.ActionUntil!=pose.ActionUntil;
            bool newShot=human && newAction && pose.Firing;
            if (newShot)
            {
                int launch=SeenLaunch(f,pose.ActionUntil,out f.RifleFacing);
                bool needsWitness=f.ActiveIndex>=0 && !RevealEnemies;
                f.UnseenShot=needsWitness && launch<0;
            }
            // Commit through the flash, then return to tracking between rounds.
            if (!pose.Firing || pose.Ducked || pose.Indoors && pose.Post<0 || fallen ||
                pose.Pose is Duty.Carrying or Duty.Assisting or Duty.Working) f.RifleFacing=default;
            bool rifle=f.RifleFacing.sqrMagnitude>.5f;
            f.Releasing=rifle && game.Ticks-(pose.ActionUntil-Person.FireGestureTicks)<Person.BurstInterval;
            Debug.Assert(!f.UnseenShot || !f.Releasing);
            if (newShot && dt==0 && !f.UnseenShot && (f.ActiveIndex>=0 || f.Releasing || pose.Post>=0)) f.Placed=false;
            bool window=PlaceAtPost(f,pose,building,fallen,f.Placed || returning,dt,ref point);
            if (human)
            {
                if (newAction) f.ActionUntil=pose.ActionUntil;
                // Reacquiring the man does not reveal where his last unseen round went.
                f.ActionFacing=pose.Firing && f.UnseenShot ? forward :
                    pose.ActionFacing.sqrMagnitude>.5f ? pose.ActionFacing : f.Releasing ? f.RifleFacing : forward;
                // His last carrying step can end before he starts tending the patient.
                f.Helping=!fallen && (pose.Helping || pose.Pose==Duty.Assisting && f.Act?.Supporting==true);
                ObserveFall(f,pose,fallen,dt,returning);
                React(f,pose,fallen,phase,dt);
                f.Speed=pose.Speed;
                f.StreetLook=pose.StreetLook;
                f.WatchYaw=0;
                if (pose.WatchSeconds>0 && !fallen && !pose.Aiming && !pose.Throwing && !pose.Helping)
                {
                    var chest=Vector3.zero;
                    var head=Vector3.zero;
                    Watch(pose,f.Person,0,ref chest,ref head);
                    f.WatchYaw=(head.y+chest.y)*Mathf.Deg2Rad;
                }
                Converse(f);
                f.QuietSteps=pose.QuietSteps;
                f.Belt=pose.Belt;
                f.EmptyTube=pose.EmptyTube && !pose.Firing && pose.ReloadSpan==0;
                if (f.Pair!=null)
                {
                    if (f.Pair.Observe(f,pose) && f==watchedBody)
                    {
                        sightGlass?.Close();
                        sightGlass=SightGlass.For(f.Magazine.near,f.Act.Gun,f.EyeCup,f.SightRim);
                    }
                }
                else if (pose.TubeLoaded && f.Tube==null)
                    LightTube.Bind(this,f,f.ContactSide==0 ? 1 : PaintSide(f.ContactSide),pose.Shoulder.Air);
                f.Tube?.Observe(f.Person,pose,fallen);
                f.SmokeSeconds=pose.SmokeSeconds;
                float cycle=pose.SmokeSeconds%6;
                f.SmokePull=Stroke(cycle,.38f,1.3f,2.25f,3.11f);
                f.SmokeWeight=!pose.Alert && !pose.Aiming && !f.Hit.Active && !f.Called && !f.GuardAid && f.Speed<.1f ?
                    Mathf.SmoothStep(0,1,Mathf.Min(pose.SmokeSeconds,Section.SmokeDuration*Skirmish.Step-pose.SmokeSeconds)*2) : 0;
                f.WindowBlend=window;
                if (window) f.PortHeight+=height;
                bool opening=window && building.Shell!=null && !building.IsRoof(pose.Post);
                if (window)
                {
                    f.TuckWeight=opening && !pose.Firing ? Mathf.SmoothStep(1,0,Mathf.InverseLerp(.66f,.96f,f.Rise)) : 0;
                    f.SashHalf=opening && building.CanAdapt && building.HasSill(pose.Post) ? building.PortHalfWidth(pose.Post) : 0;
                }
                if (opening)
                {
                    f.TuckNormal=building.Facing(pose.Post).World(0);
                    if (f.SashHalf>0) f.Sash=building.Port(pose.Post).World(0);
                }
                var salvage=default(SalvageWork);
                if (game.Salvage.Jobs.Count>0 || f.WorkOffset!=default)
                {
                    salvage=ApproachWreck(f,pose,fallen,dt);
                    point+=f.WorkOffset;
                    if (f.WorkOffset!=default) height=Sample(f,pose,f.WorkOffset).y;
                }
                bool continuous=returning || f.Placed && (point-f.Point).sqrMagnitude<MaxStepSquared;
                if (pose.Roping)
                {
                    // The rope goes with the hull at the top and stays where it is at the ground.
                    var (top,share)=RopeSway(pose);
                    point+=share*top.Ground();
                    height=pose.Lift+share*top.y;
                    effects.FastRope(pose,f.Opacity,game.Ticks+tickFraction,top);
                }
                else if (!pose.Indoors && !fallen)
                    height=f.Fall.Surface.WalkHeight(game.Map,point.World(height),f.SampleWeight,f.DisplayPoint.y,
                        VerticalTravel(continuous,dt,pose),land.Trenches);
                var stairs=StepsAt(building,point,pose,fallen,ref height);
                f.Fall.Surface.Stairs(stairs,point);
                var take=Orders(f,pose,point,dt,signal);
                if (salvage.Walk!=default && take is "Stand" or "Crouch" or "Work") take="Walk";
                ref readonly var exit=ref f.Exit;
                if (exit.Active)
                {
                    point=exit.Place.Ground();
                    height=exit.Place.y;
                    if (exit.Take!=null) take=exit.Take;
                    else if (exit.OnDeck) take=exit.Sit>=1 ? "Stand" : "Walk";
                }
                var surface=f.Fall.Surface;
                surface.Sample(game.Map,point.World(height),pose.Indoors,pose.Indoors ? 0 : f.SampleWeight,!fallen,
                    room:pose.Indoors ? building : null,storey:f.LastFloor);
                // The lift starts and ends on the same boards or bank as the casualty.
                if (fallen && !pose.Indoors) height=surface.Floor(point.World(height));
                var position=point.World(height);
                f.Advanced=dt>0 || !f.Placed || f.Act==null || f.PosedPhase!=phase ||
                    f.DisplayPoint!=position || f.ClipName!=take || newAction ||
                    pose.Stance==Stance.Prone && !pose.Indoors && f.SampleTilt.w==0;
                f.DisplayPoint=position;
                if (pose.Shouldered || f.InTransfer) f.Load.Sample(f,pose,phase,dt,returning);
                f.ClipName=take;
                if (window && !pose.Aiming) f.ActionFacing=pose.Means==default ? forward : pose.Means;
                f.Operator?.Present(!fallen && !f.Helping && (window || OnAim(f,pose)));
                f.PerformerForRig();
                Perform(f,pose,point,phase,dt,returning,newShot && !f.UnseenShot,fallen,salvage);
            }
            else
            {
                Drive(f,role,pose,phase,dt);
                DrawTracks(f);
            }
            f.Point=pose.Position;
            f.PosedPhase=phase;
            f.Placed=true;
        }

        StepRun StepsAt(Structure room,Vector2 point,in Motion pose,bool fallen,ref float height)
        {
            if (room is not { CanAdapt:true } || pose.Post>=0 || fallen) return default;
            var stairs=new StepRun(game.Map,room,point,pose.Storey);
            if (stairs.Along!=Vector2.zero) height=stairs.Height;
            return stairs;
        }

        readonly List<Figure> performing=new(64);
        readonly Performer.FallenGrid laid=new();

        // Whose picture is missing, for the log.
        (string,Vector2) Named(Figure f) => ($"{f.ModelRole} {f.Person.Key} of side {(f.ContactSide==0 ? game.Viewer : f.ContactSide)}",f.Point);
        static (string,Vector2) Named(in VisibleEnemy seen) => ($"{seen.Role} {seen.Key} of side {seen.Side}",seen.Motion.Position);
        static readonly System.Func<FieldView,int,(string,Vector2)> performer=(v,i) => v.Named(v.performing[i]);

        // The last rounds anybody on screen fired. Men nearby keep low for a while after them.
        readonly (Vector2 at,float when)[] fire=new (Vector2,float)[32];
        int fired;

        float Danger(Vector2 at,float now)
        {
            float worst=0;
            foreach (var (from,when) in fire)
            {
                float age=now-when;
                if (when<=0 || age<0 || age>9) continue;
                worst=Mathf.Max(worst,Mathf.InverseLerp(130,75,(from-at).magnitude)*Mathf.InverseLerp(9,5,age));
            }
            return worst;
        }

        // An order on the squad's radio: its leader takes the call, and men at ease get to their feet.
        void ReceiveCall(Figure f,Group group,int slot,in Motion pose,float dt)
        {
            f.Leads=slot==group.LeaderSlot;
            f.Solo=group.Role is not (Role.Line or Role.Guard) || group.Present<2;
            if (Fallen(pose) || pose.Aboard || pose.Recovered)
            {
                f.Called=false;
                f.Signal=f.Retake=f.Listening=0;
                return;
            }
            f.Retake=Mathf.Max(0,f.Retake-dt);
            f.Signal=Mathf.Max(0,f.Signal-dt);
            var team=game.Sections(game.Viewer)[group.Id];
            if (f.Leads && !f.Solo) SignalStop(f,team,group,slot,pose);
            if (!group.Pending && f.Listening==0) { f.Called=false; return; }
            f.Called=team.AwaitingOrder(group);
            if (f.Called)
            {
                if (f.Listening!=0 && f.Listening!=group.Issued) f.Retake=.22f;
                f.Listening=group.Issued;
                f.Signal=0;
                return;
            }
            if (f.Listening!=0 && f.Listening==group.Issued && team.LastOrder==f.Listening &&
                team.Reply==OrderReply.Acknowledged && !f.Solo)
            {
                f.Signal=.78f;
                f.Leader=team.Leader.Position-pose.Position;
            }
            f.Listening=0;
        }

        // A hand signal fits into a stop the squad already made. It never holds up an order.
        void SignalStop(Figure f,Section team,Group group,int slot,in Motion pose)
        {
            var man=team.People[slot];
            bool waiting=f.Placed && !group.Pending && !man.Walking && !man.Pinned && !pose.Aiming && !pose.Firing &&
                !pose.Throwing && !pose.Ducked && !pose.Diving && pose.Pose is Duty.Waiting or Duty.Holding;
            f.Pinned=man.Pinned;
            if (!waiting || f.Signal<=0 || f.Halt && pose.Alert || f.PointAt!=default && (!group.Contact || pose.Stance!=Stance.Crouch))
            {
                if (f.Halt || f.PointAt!=default) f.Signal=0;
                f.Halt=false;
                f.PointAt=default;
            }
            if (waiting && f.Marching && !pose.Alert && !group.Contact)
                foreach (var mate in team.People)
                    if (mate.Mobile && mate.Walking) { f.Halt=true; f.Signal=.9f; break; }
            f.Marching=pose.Pose==Duty.Moving && (man.Walking || f.Marching);

            // Point only at the first report that reached this side, never at a hidden target.
            if (waiting && group.Contact && !f.Noticed && pose.Stance==Stance.Crouch &&
                group.Reports[slot].News(game.Ticks) is Sighting report && game.OwnDesk.IsContact(report,game.Ticks))
            {
                f.Halt=false;
                f.PointAt=report.Position-pose.Position;
                f.Signal=.9f;
            }
            f.Noticed=group.Contact || pose.Alert && (f.Noticed || pose.Aiming || pose.Firing || man.Walking || man.Pinned);
        }

        // The route crosses the post line. The top board sits to one side
        // of it, and a bag course may stand on different ground to his boots.
        internal Vector3 Crest(in Motion pose,out float radius)
        {
            var edge=pose.ClimbEdge;
            radius=pose.ClimbWidth*.5f;
            var rail=radius<Battlefield.BagHalfWidth ? contactScenery.Near(edge,true,1) : default;
            var top=rail.Closest(edge);
            if (rail.Radius>0 && rail.Radius<Battlefield.BagHalfWidth &&
                (top-edge).sqrMagnitude<=pose.ClimbWidth*pose.ClimbWidth)
            {
                radius=rail.Radius;
                return top.World(rail.Top);
            }
            // WallLayout follows the survey under each bag along a slope.
            return edge.World(game.Map.RootHeight(edge)+pose.ClimbHeight);
        }

        // Hand the man his orders for this frame. His body does the rest.
        static bool OnAim(Figure f,in Motion pose) => !f.Hit.Fallen && pose.ClimbTicks==0 &&
            !pose.Ducked && !pose.Diving && !pose.Throwing && !f.Helping &&
            pose.Pose is not (Duty.Carrying or Duty.Assisting or Duty.Working) &&
            (pose.Aiming || f.WindowBlend && pose.Exposed);

        static void DirectBody(ref Performer.Cue cue,Figure f,in Motion pose,Vector2 aim)
        {
            cue.Evade=pose.Evade;
            cue.Aiming=OnAim(f,pose);
            cue.Exposed=pose.Exposed && !pose.Ducked;
            bool watch=f.WindowBlend && cue.Aiming && !pose.Aiming;
            cue.Watching=watch && pose.Means==default;
            cue.OnReport=watch && !cue.Watching;
            cue.Facing=Turn.Bearing(cue.Evade.Total>0 ? pose.Facing : cue.Aiming ? aim : f.ModelRole==Role.Mortar && (cue.Take=="Work" || f.MortarGrip!=default) ?
                f.ActionFacing : pose.DisplayFacing);
            cue.Ordered=pose.HoldStance;
            cue.Pivot=pose.Pivot;
            cue.PivotAge=pose.PivotAge;
            if (pose.ChangeAge>=0)
                cue.ChangeLeft=Posture.ChangeTicks(pose.FromStance,pose.Stance)-pose.ChangeAge;
            cue.Called=f.Called;
            cue.Alert=pose.Alert || f.Hit.Guard>0;
            cue.Tight=pose.Indoors || pose.Roping;
            cue.Entering=pose.Indoors && (pose.CrossingDoor || pose.Post<0) && cue.Take=="CrouchWalk";
            cue.Prone=pose.Stance==Stance.Prone;
        }

        void Perform(Figure f,in Motion pose,Vector2 point,float phase,float dt,bool returning,bool shot,bool fallen,in SalvageWork salvage)
        {
            ref readonly var exit=ref f.Exit;
            bool fresh=!f.Placed;
            f.Fired=shot;
            if (!f.Advanced)
            {
                performing.Add(f);
                return;
            }
            f.Action.Inhale=f.Act.BreathPhase;
            f.Action.Effort=pose.Effort;
            f.Action.Building=pose.Labour is Labour.Bags or Labour.Wire or Labour.Build;
            f.Action.Soil&=f.ClipName=="Dig";
            f.Action.Audible=!exit.OnDeck && !fresh && dt>0 && f.RejoinOffset==Vector2.zero && (pose.Position-f.Point).sqrMagnitude<MaxStepSquared;
            if (shot) fire[fired++%fire.Length]=(point,phase);
            float startled=Flinch(pose,f.Person);
            if (fresh) f.Velocity=f.Trend=Vector2.zero;
            else if (dt>0)
            {
                var v=(pose.Position-f.Point)/dt+salvage.Walk;
                float k=1-Mathf.Exp(-dt*22);
                var next=Vector2.Lerp(f.Velocity,v,k);
                f.Trend=Vector2.Lerp(f.Trend,(next-f.Velocity)/dt,1-Mathf.Exp(-dt*12));
                f.Velocity=next;
            }
            // The sandbags in front of him, if he is close enough to use them.
            f.Bags=default;
            float edge=0,gap=0;
            Vector2 wall=default;
            bool stops=f.Velocity.sqrMagnitude<.25f || f.Velocity.sqrMagnitude<7 && Vector2.Dot(f.Velocity,f.Trend)<0;
            if (stops && !fallen && !pose.Indoors && pose.ClimbTicks==0)
            {
                var bags=contactScenery.Near(point,true,1);
                var to=bags.Closest(point)-point;
                float away=to.magnitude;
                if (bags.Radius>=Battlefield.BagHalfWidth && away>.01f && away<bags.Radius+.95f &&
                    Vector2.Dot(to,pose.DisplayFacing)>.3f*away)
                    (f.Bags,wall,gap,edge)=(bags,to/away,away-bags.Radius,bags.Top-f.DisplayPoint.y);
            }
            // The nearest grenade he can see, from the end of its flight on.
            Vector2 bomb=default;
            float fuse=9,near=64;
            var grenades=GrenadePoses;
            for (int i=0;i<grenades.Count;i++)
            {
                var g=grenades[i];
                float now=game.Ticks+tickFraction,left=g.Explosion-now;
                var lies=g.At(now);
                float distance=(lies.Ground()-point).sqrMagnitude;
                if (now<g.Lands-2 || left<-30 || distance>=near || Mathf.Abs(lies.y-f.DisplayPoint.y)>2.2f) continue;
                (near,bomb,fuse)=(distance,lies.Ground(),left*Skirmish.Step);
            }
            // He holds on his man. A round goes where it goes, and the barrel leans only a little after it.
            var aim=f.ActionFacing;
            if (f.Releasing && aim.sqrMagnitude>.5f)
            {
                float held=Turn.Bearing(aim);
                aim=Turn.Ahead(held+Mathf.Clamp(Turn.Wrap(Turn.Bearing(f.RifleFacing)-held),-.12f,.12f)).Ground();
            }
            bool unseenShot=pose.Firing && f.UnseenShot;
            Vector3 swing=default;
            if (pose.Roping)
            {
                var (top,share)=RopeSway(pose);
                swing=share*top;
            }
            var cue=new Performer.Cue
            {
                Take=f.ClipName, Point=point, Velocity=f.Velocity, Trend=f.Trend, Floor=f.DisplayPoint.y,
                Climb=pose.Helping && pose.Pickup>=0 ? pose.Pickup : pose.Climb, ClimbTicks=pose.ClimbTicks, ClimbHeight=pose.ClimbHeight,
                Grip=pose.Roping ? pose.RopeAt.World(pose.Lift+Skirmish.TorsoHeight(true,Stance.Stand))+swing :
                    pose.RepairPoint is Vector2 contact ? contact.World(f.Fall.Surface.Floor(contact.World(0))+(pose.Labour==Labour.Bags ? Stacked(contact) : 0)) : default,
                Labour=pose.Labour, Handover=pose.Handover,
                Dt=dt, Clock=phase, Rest=returning ? f.Distant.Rest : 0,
                Effort=pose.Effort, Flinch=startled, Aim=aim.World(pose.Aiming && !unseenShot ? pose.GunSlope : 0),
                Danger=Mathf.Max(startled,Danger(point,phase)), Edge=edge, Gap=gap, Wall=wall, Bomb=bomb, Fuse=fuse,
                Leads=f.Leads, Primed=pose.Primed,
                Means=unseenShot ? default : pose.Means.World(0), Swap=pose.SwapSeconds,
                Push=pose.ImpactDirection.normalized.World(0), Fresh=fresh, Shot=shot,
                Fallen=fallen, Dead=pose.Dead, Hauled=pose.BeingDragged, Cab=pose.Cab>=0,
                // Feet on a rope follow the supplied height, including during the standing fallback.
                Ground=pose.Roping ? null : f.Fall.Surface, Laid=laid,
                Reload=pose.ReloadAge, ReloadSpan=pose.ReloadSpan,
                Throw=pose.Throwing ? (game.Ticks+tickFraction-(pose.ActionUntil-Grenade.Gesture))*Skirmish.Step : -1
            };
            // A man on a rope climbs too, but he holds the rope and no wall.
            if (pose.ClimbTicks>0 && !pose.Roping)
            {
                cue.Grip=Crest(pose,out float radius);
                cue.ClimbWidth=2*radius;
            }
            if (pose.Labour==Labour.Bags && pose.RepairPoint is Vector2 course)
            {
                // The bags lie half a metre to either side of him, a little nearer to the wall.
                var ahead=(course-point).normalized;
                var aside=Vector2.Perpendicular(ahead)*.5f;
                (cue.PileL,cue.PileR)=(Ready(point+ahead*.2f+aside),Ready(point+ahead*.2f-aside));
            }
            DirectBody(ref cue,f,pose,aim);
            if (salvage.Walk!=default && cue.Take=="Walk" && pose.Speed==0) cue.Facing=Turn.Bearing(salvage.Walk);
            else if (!fallen && !cue.Tight && !cue.Aiming && !shot && !pose.Aboard && cue.Take is "Work" or "Crouch" or "Stand")
            {
                if (salvage.Job!=null) salvage.Pose(ref cue);
                if (fieldJobs && f.ContactSide==0 && cue.Job==0 && !cue.Alert && !cue.Ordered && !pose.Firing)
                    FieldHands(f,ref cue);
            }
            cue.Ordered|=f.GuardAid;
            if (dustFront.Wind>0 && !exit.Active && !pose.Aboard && !pose.Transferring && !pose.Firing &&
                !f.WindowBlend && pose.Vigil is Vigil.None or Vigil.Resting &&
                cue.Take is "Stand" or "Walk" or "CrouchWalk" or "Run" or "Crouch")
            {
                float age=dustFront.Age-Vector2.Dot(point,Weather.Wind)/Weather.Speed;
                if (age>0)
                {
                    cue.DustAge=age;
                    cue.Dust=dustFront.Wind;
                    cue.ByWall=cue.Take=="Stand" && !cue.Ordered && (game.Map.Routes.ByWall(point) ||
                        game.Map.StructureAt(point,Performer.Stretch*f.Stature) is { Collapsed:false });
                }
            }
            if (game.Map.Layout.Land.Celsius<0 && !cue.Tight && !pose.Aboard && !exit.Active && !fallen && pose.ClimbTicks==0)
            {
                cue.Cold=pose.Vigil==Vigil.None && pose.Pose is Duty.Waiting or Duty.Holding;
                cue.Snow=cue.Take is "Walk" or "CrouchWalk" or "Limp" or "Carry" &&
                    game.Map.Size.Inside(point) && game.Map.Snow(point) && !game.Map.Sheltered(point);
            }
            if (exit.OnDeck)
            {
                cue.Ground=null;
                cue.Tight=cue.Ordered=true;
                cue.Aiming=cue.Primed=cue.Prone=false;
                cue.Facing=Turn.Bearing(exit.Forward);
                cue.Velocity=exit.Velocity;
                cue.Trend=default;
            }
            if (exit.Take!=null) (cue.Climb,cue.ClimbHeight)=(exit.Climb,exit.Rise);
            if (f.Helping) helpers.Add((f,cue));
            else
            {
                Solve(f,cue);
                if (pose.Roping && f.Cabin!=null && !f.Cabin.SwingOut(f.Act,cue)) f.Cabin=null;
                if (exit.Active) f.Act.StepOff(exit);
            }
            performing.Add(f);
        }

        void FieldHands(Figure f,ref Performer.Cue cue)
        {
            // A replacement's key lies outside the roster's order.
            var man=game.People[game.RosterSlot(f.Person.Key)];
            var team=man.Team;
            if (team.PausedFor!=OrderPause.None || man.InContact(game.Ticks)) return;
            if (cue.Labour==Labour.Repair && man.RepairPoint.HasValue)
            {
                foreach (var repair in game.Engineering.Jobs)
                    if (repair.Vehicle!=null && repair.Unit?.Id==team.Id && repair.Side==game.Viewer)
                    {
                        var job=Performer.Job.Repair;
                        foreach (var other in team.People)
                        {
                            if (other==man) break;
                            if (other.Duty==Duty.Working && other.RepairPoint.HasValue) job=Performer.Job.Brace;
                        }
                        cue.Job=job;
                        cue.Progress=repair.Progress;
                        return;
                    }
                return;
            }
            if (cue.Take=="Work" || man.TravelPending || !man.FreeToWatch(game.Ticks)) return;
            if (team.Claim is { Progress:>0 } claim && SalvageFigure(claim.Hull) is { Placed:true, Vehicle:{ } rig })
            {
                Pair(ref cue,man,claim.At,Performer.Job.Open,Performer.Job.Inspect,
                    claim.Progress/(float)Skirmish.CaptureTicks(claim.Hull.Team.Vehicle));
                if (cue.Job!=0)
                {
                    var plate=SalvageFace(f,rig,out _);
                    if (Performer.AtPlate((plate.Ground()-cue.Point).magnitude,f.Stature)) cue.Grip=plate;
                    else
                    {
                        // A second man can sort fittings on the ground even when the hatch is out of reach.
                        cue.Collect=cue.Job==Performer.Job.Inspect;
                        if (!cue.Collect) cue.Job=Performer.Job.Inspect;
                    }
                }
                return;
            }
            foreach (var net in game.Deployed.All)
                if (net.Kind==FieldOp.Camouflage && net.Side==game.Viewer && net.Builder?.Id==team.Id &&
                    net.Order==team.LastReceived && net.Done>0)
                {
                    Pair(ref cue,man,net.At,Performer.Job.Hoist,Performer.Job.Tension,net.Progress);
                    return;
                }
            foreach (var line in game.Own.Phones)
                if (line.Builder?.Id==team.Id && line.Order==team.LastReceived && line.Elapsed>0)
                {
                    var end=(team.Position-line.Start).sqrMagnitude<(team.Position-line.End).sqrMagnitude ? line.Start : line.End;
                    Pair(ref cue,man,end,Performer.Job.PayOut,Performer.Job.Lay,line.Share);
                    return;
                }
        }

        // The two closest available hands do different work. Nobody walks away from his post for the picture.
        void Pair(ref Performer.Cue cue,Person man,Vector2 target,Performer.Job first,Performer.Job second,float progress)
        {
            int rank=0;
            float distance=(man.Position-target).sqrMagnitude;
            foreach (var other in man.Team.People)
            {
                if (other==man || other.TravelPending || !other.FreeToWatch(game.Ticks) || other.InContact(game.Ticks)) continue;
                float gap=(other.Position-target).sqrMagnitude;
                if (gap<distance || gap==distance && other.Slot<man.Slot) ++rank;
            }
            var toward=target-cue.Point;
            if (rank>=2)
            {
                cue.Ordered=true;
                cue.Facing=Turn.Bearing(-toward);
                cue.Aim=-toward.normalized.World(0);
                return;
            }
            cue.Take="Work";
            cue.Job=rank==0 ? first : second;
            cue.Progress=progress;
            if (toward!=default) cue.Facing=Turn.Bearing(toward);
        }

        void Solve(Figure f,in Performer.Cue cue)
        {
            if (f.SpareTube) f.SpareTube.localPosition=f.SpareHome;
            f.Tube?.Release();
            f.Act.Advance(cue);
            if (cue.Labour==Labour.Feed || f.Act.Passing && f.SpareTube) offering=(f.Act,cue);
            else if (f.Act.Passing) receiving=(f.Act,cue);
            f.Act.Casualty(f,game.Map);
            f.Bearing=f.Act.Facing;
        }

        // Use the same visible emplacement as the tube. A crewman stays at his post
        // and draws his hands back as the round leaves.
        bool AtTube(Figure f,in Motion pose,Vector2 point)
        {
            if (pose.Indoors || pose.Stance==Stance.Prone || pose.Aiming || pose.Firing ||
                pose.Ducked || pose.Throwing || pose.Diving || f.Helping || pose.Speed>.22f ||
                pose.Pose is Duty.Assisting or Duty.Carrying) return false;
            var pieces=RevealEnemies ? game.AllEmplacements : game.Emplacements;
            for (int i=0;i<pieces.Count;i++)
            {
                var piece=pieces[i];
                bool gunner=piece.TubeCarrier==f.Person.Key;
                if (!gunner && piece.PlateCarrier!=f.Person.Key) continue;
                var reach=piece.Position-point;
                if (reach.sqrMagnitude>1.44f) return false;
                f.ActionFacing=reach.normalized;
                if (piece.Laid)
                {
                    float since=(game.Ticks+tickFraction-piece.Fired+Person.FireGestureTicks)*Skirmish.Step;
                    var foot=piece.Base(game.Map);
                    var tube=piece.Muzzle(game.Map);
                    f.MortarGrip=Vector3.Lerp(foot,tube,gunner ? .38f : .66f)-f.ActionFacing.World(0)*.1f;
                    f.MortarWeight=piece.Fired<=0 ? 1 : Mathf.SmoothStep(0,1,since*2);
                }
                return true;
            }
            return false;
        }

        // Who talks with whom, as it is heard. Whoever isn't drawn has no face to look at.
        void Converse(Figure f)
        {
            f.Partner=default;
            if (!f.Placed || f.Act==null || Banter?.Conversation(f.Person.Key) is not { other: >=0 } talk) return;
            int index=game.PersonIndex(talk.other);
            if (index<0) return;
            var p=game.People[index];
            if (p.Team.Side!=game.Viewer) return;
            var other=FriendlyFigure(p.Team.Id,p.Slot);
            if (other is not { Shown:true, Placed:true, CarryHidden:false, Act:not null } || other.Person.Key!=talk.other) return;
            (f.Partner,f.Speaks,f.Line)=(other.Act.At(Takes.Head)-f.Act.At(Takes.Head),talk.speaking,talk.line);
        }

        string Orders(Figure f,in Motion pose,Vector2 point,float dt,bool signal)
        {
            f.MortarGrip=default;
            f.MortarWeight=0;
            if (f.Hit.Fallen) return "Down";
            if (pose.Roping) return "Rope";
            if (pose.ClimbTicks>0) return "Vault";
            var duty=pose.Pose;
            bool moving=pose.Speed>.22f || pose.Stance==Stance.Prone && SlowCrawl(pose,pose.Speed);
            bool trench=!pose.Indoors && f.SampleWeight>1.09f;
            if (f.WindowBlend) return f.Rise>.5f ? f.Standing>.5f ? "Aim" : "KneelAim" : "Crouch";
            if (duty==Duty.Carrying) return pose.Dragging ? "Drag" : "Carry";
            if (pose.Diving) return "Dive";
            if (pose.Throwing) return "Throw";
            bool peeking=Skirmish.Peeking(pose,trench || !pose.Indoors && game.Map.AtBags(point),moving);
            f.Peek=Mathf.MoveTowards(f.Peek,peeking ? 1 : 0,dt*(peeking ? 6 : 4));
            if (moving)
            {
                if (pose.Stance==Stance.Prone) return "Crawl";
                if (pose.Indoors) return "CrouchWalk";
                if (pose.Stance==Stance.Crouch)
                    return duty==Duty.SeekingShelter || pose.Speed>2.2f ? "Scramble" : "CrouchWalk";
                if (pose.Health==Condition.Injured) return "Limp";
                if (duty==Duty.Assisting) return "CrouchWalk";
                if (pose.Speed>1.85f) return f.BareHands ? "Scramble" : pose.Speed>4.1f ? "Sprint" : "Run";
                return trench || pose.Low ? "CrouchWalk" : "Walk";
            }
            if (f.Helping) return "Help";
            if (f.ModelRole==Role.Mortar && AtTube(f,pose,point)) return f.MortarGrip==default ? "Work" : "Crouch";
            if (duty==Duty.Working || pose.Labour==Labour.Feed) return WorkTake(pose,f.Phase);
            if (peeking || f.Peek>.44f && pose.Stance!=Stance.Prone) return "Aim";
            if (pose.Stance==Stance.Prone) return pose.Aiming ? "ProneAim" : "Prone";
            bool low=pose.Low || pose.Stance==Stance.Crouch;
            if (pose.Aiming) return low ? "KneelAim" : "Aim";
            if (low || pose.Indoors || pose.Health==Condition.Exhausted || pose.Vigil==Vigil.Resting ||
                duty is Duty.SeekingShelter or Duty.Resting or Duty.Recovering) return "Crouch";
            return signal && !pose.Alert && !pose.Transferring ? "Signal" : "Stand";
        }

        // Enemies any of our people can see right now, by identity, for the HUD.
        readonly Dictionary<int,int> observed=new(128);
        public ICollection<int> InSight => observed.Keys;

        internal bool ContactPoint(in Sighting report,out Vector2 point,out bool live)
        {
            live=observed.TryGetValue(report.Key,out int index);
            point=live ? visible[index].Motion.Position : report.Position;
            return !live || visible[index].Motion.Health is not (Condition.Dead or Condition.Unable);
        }

        internal bool LivePose(int key,out Motion pose)
        {
            bool live=observed.TryGetValue(key,out int index);
            pose=live ? visible[index].Motion : default;
            return live;
        }

        // Ink can hold the last drawn pose through a blink. Picking still asks for a live observation.
        internal bool ContactMark(in Sighting report,out Vector2 point,out bool live,out bool held)
        {
            held=false;
            if (!ContactPoint(report,out point,out live)) return false;
            if (!live && sightings.TryGetValue(report.Key,out var f) && HeldContact(f) &&
                !f.Down && !f.Elsewhere.HasValue && f.Missing<=ContactHold)
            {
                point=f.Point;
                held=true;
            }
            return true;
        }

        internal int GlassIndices(Structure house,bool upper)
        {
            var b=buildings[house.Id];
            var filter=upper ? b.UpperGlassFilter : b.GlassFilter;
            return filter ? (int)filter.sharedMesh.GetIndexCount(0) : -1;
        }

        // Presentation only. A lost contact leaves a frozen copy at the last
        // displayed location. A short interruption keeps the last pose steady
        // before it fades. This does not refresh a report or a live target.
        internal const float ContactHold=.25f, FadeEnd=1.5f;
        internal static float ContactAlpha(float missing) =>
            1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(ContactHold,FadeEnd,missing));

        // Strength gained per second in sight, and the metres per second that a figure
        // makes up on its true place when sight returns before the last one has gone.
        const float FadeIn=7;
        static float CatchUp(Figure f) => f.Animation ? 6 : 12;

        // Carry a held figure on only over ground it can make up while a lost pose would still
        // hold steady. Farther off, through a wall or facing another way it is a new sighting.
        bool Rejoins(Figure f,in VisibleEnemy enemy)
        {
            ref readonly var pose=ref enemy.Motion;
            if (!f.Placed) return false;
            if (f.Vehicle is { } rig)
            {
                const float turn=40;
                // Never burn a sound hull out in one frame. Only a loss we saw is still under way.
                if (pose.Dead && rig.WreckTick<0 && !game.WitnessedLoss(enemy.Key,pose.DamageTick)) return false;
                if (Vector2.Angle((f.Bearing*Vector3.back).Ground(),pose.Facing)>turn) return false;
                if (rig.Battery==null && rig.Turret && rig.Spec.Gun!=null && !pose.Dead &&
                    Vector2.Angle((f.Bearing*Quaternion.Euler(0,rig.Yaw,0)*Vector3.back).Ground(),pose.TurretFacing)>turn)
                    return false;
            }
            // A carried casualty hangs from the helper, beside its own position.
            var gap=(f.InTransfer ? f.Point : f.DisplayPoint.Ground())-pose.Position;
            float distance=gap.magnitude, reach=CatchUp(f)*ContactHold;
            if (distance<.3f) return true;
            if (f.InTransfer || pose.Shouldered) return distance<reach;
            if (Fallen(pose)) return false;
            if (pose.Building>=0 || f.LastRoom>=0)
                return distance<1 && f.LastRoom==pose.Building && f.LastPost==pose.Post;
            return distance<reach && game.Map.Routes.OpenSegment(pose.Position,pose.Position+gap,Travel.Foot);
        }

        // A fresh report may already be elsewhere while the previous pose fades.
        // Input reads the last display pass, even on the next Unity frame.
        bool Targetable(Figure f) => f.ActiveIndex>=0 && f.SeenPass==wearPass && f.SeenAt>=0 &&
            !f.Down && Displayed(f);

        // Each enemy figure on screen, where it is drawn and how faded, for the
        // marks that pick them out from the grass when the view is wide.
        // Inside a closed house the sign over his window says where he is.
        internal void ShownContacts(List<(Vector3 at,float alpha,int side)> into,HashSet<int> openRoofs=null)
        {
            into.Clear();
            foreach (var f in activeContacts)
                if (f.Shown && f.Placed && Targetable(f) && !Roofed(f,openRoofs)) into.Add((f.Marker,f.Opacity,f.ContactSide));
        }

        bool Roofed(Figure f,HashSet<int> openRoofs) => openRoofs!=null && f.LastRoom>=0 && !openRoofs.Contains(f.LastRoom) &&
            game.Structures[f.LastRoom] is var house && f.Marker.y<house.Foundation+house.Height-.5f;

        // Several Display passes can share a Unity frame, even while a lost contact is still drawn.
        bool CurrentPose(Figure f) => f.SeenAt==Time.frameCount && f.SeenPass==wearPass;

        // The rig is authoritative for presentation only. Never follow a
        // missing contact, even while its last known figure is fading out.
        internal Vector3 LaunchPoint(in Shot shot) => LaunchPoint(shot,ShotRig(shot),out _,sampleTip:false);

        // Freeze departure for flight and sound. The short-lived light still
        // belongs to the moving model, even while the first round is in flight.
        internal Vector3 LaunchPoint(in Shot shot,GunRig rig,out Vector3 tip,bool sampleTip=true)
        {
            tip=shot.Muzzle;
            if (rig!=null)
            {
                tip=rig.Muzzle;
                var muzzle=tip;
                var origin=Departure(shot,rig.LaunchAt(shot.Tick),ref tip);
                if (sampleTip && shot.Weapon==Weapon.MountedGun) FollowRecoil(shot,muzzle,ref tip);
                return origin;
            }
            int id=shot.Shooter,slot=shot.Slot;
            if (id<0 || shot.Tick<0 || !ShowsLaunch(shot)) return tip;
            Figure f;
            if (shot.Side==game.Viewer) f=FriendlyFigure(shot.Shooter,shot.Slot);
            else if (!sightings.TryGetValue(id,out f)) return tip;
            else if (!CurrentPose(f)) return tip=RecordedLaunch(shot,f.Vehicle,f.Departures);
            if (f==null || slot<0) return tip;
            var samples=f.Departures ??= new (int,Vector3)[Shot.RetentionTicks+1];
            ref var saved=ref samples[shot.Tick%samples.Length];
            bool recorded=saved.Stamp==shot.Tick+1;
            bool posed=(sampleTip || !recorded) && FiringPoint(f,out tip);
            if (!posed) tip=recorded ? saved.Point : shot.Muzzle;
            if (!recorded) saved=(shot.Tick+1,tip);
            var barrel=tip;
            var launch=Departure(shot,saved.Point,ref tip);
            if (sampleTip && posed && !shot.Travelling && f.Shown && f.LastRoom<0) FollowRecoil(shot,barrel,ref tip);
            return launch;
        }

        // Distant cover can anchor a tracer. Only move the flash if the barrel is still on this side.
        void FollowRecoil(in Shot shot,Vector3 barrel,ref Vector3 tip)
        {
            if (shot.Anchored && barrel!=tip && Vector3.Dot(shot.Impact-barrel,shot.Impact-shot.Muzzle)>0 &&
                ShotPath.First(game.Map,tip,barrel).Passed) tip=barrel;
        }

        // A witnessed launch survives loss of sight. Never sample the hidden pose.
        internal static Vector3 RecordedLaunch(in Shot shot,VehicleRig vehicle,(int Stamp,Vector3 Point)[] history)
        {
            if (!shot.Seen || !shot.Travelling || shot.Tick<0) return shot.Muzzle;
            Vector3 point;
            if (shot.Vehicle>=0)
            {
                var gun=vehicle?.Station(shot.Mount,shot.TubeIndex);
                if (gun?.HasLaunch(shot.Tick)!=true) return shot.Muzzle;
                point=gun.LaunchAt(shot.Tick);
            }
            else
            {
                if (history==null) return shot.Muzzle;
                var last=history[shot.Tick%history.Length];
                if (last.Stamp!=shot.Tick+1) return shot.Muzzle;
                point=last.Point;
            }
            return Departure(shot,point,ref point);
        }

        internal static Vector3 Departure(in Shot shot,Vector3 posed,ref Vector3 tip)
        {
            if (!shot.Anchored) return posed;
            // Advance along the verified lane only. Re-aiming from a moving
            // barrel can cross the jamb or put the flash beyond a close wall.
            var start=shot.Muzzle;
            if (shot.Weapon==Weapon.Launcher) return tip=start;
            var d=shot.Impact-start;
            float span=Mathf.Max(.0001f,d.sqrMagnitude);
            Vector3 OnPath(Vector3 point)
            {
                float t=Vector3.Dot(point-start,d)/span;
                return t>0 && t<1 ? start+d*t : start;
            }
            tip=OnPath(tip);
            return OnPath(posed);
        }

        bool FiringPoint(Figure f,out Vector3 point)
        {
            if (f.LastRoom>=0 && f.LastPost>=0)
            {
                var room=buildings[f.LastRoom];
                if (room.Data.Nest && room.Body)
                {
                    var muzzle=Profile.IsLauncher(f.WeaponRole) ? room.Data.PortOrigin(f.LastPost) : room.Data.NestMuzzle;
                    point=muzzle.World(room.Body.position.y+room.Data.PortHeight(f.LastPost));
                    return true;
                }
                if (room.Data.Bunker && room.Data.HasPort(f.LastPost))
                {
                    point=room.Data.Port(f.LastPost).World(room.Body.position.y+room.Data.Floor+room.Data.PortHeight(f.LastPost));
                    return true;
                }
            }
            return InfantryMuzzle(f,out point);
        }

        internal VehicleRig HullContact(in Shot shot,Vector3 from,out Vector3 at,out Vector3 normal)
        {
            at=shot.Impact;
            normal=default;
            int id=shot.StruckVehicle;
            if (id<0) return null;
            Figure f;
            if (shot.StruckSide==game.Viewer)
            {
                if (id>=groups.Count || groups[id].Length==0) return null;
                f=groups[id][0];
            }
            else if (!sightings.TryGetValue(id,out f) || !CurrentPose(f)) return null;
            if (!f.Shown || f.Vehicle==null) return null;
            HullSurface(f.Vehicle,shot,from,out at,out normal);
            return f.Vehicle;
        }

        // Whether the hull a shot struck still stands in the picture, be it as a memory of the last second.
        internal bool Displays(VehicleRig rig,in Shot shot)
        {
            int id=shot.StruckVehicle;
            Figure f=null;
            if (shot.StruckSide!=game.Viewer) sightings.TryGetValue(id,out f);
            else if (id>=0 && id<groups.Count && groups[id].Length!=0) f=groups[id][0];
            return f is { Shown:true } && f.Vehicle==rig;
        }

        internal static void HullSurface(VehicleRig rig,in Shot shot,Vector3 from,out Vector3 at,out Vector3 normal)
        {
            // The rig can turn between contact and the next rendered frame.
            at=shot.Impact;
            normal=shot.ImpactNormal;
            if (normal!=Vector3.zero) return;
            if (!shot.Anchored && PlateContact(rig,from,ref at,ref normal)) return;
            var body=rig.Body;
            // The stationary mesh can include aerials well above the deck.
            var local=HullFace(rig.Hull,body.InverseTransformPoint(from),out normal);
            // Excavators have no brake lights. Keep the fallback hit on the undercarriage.
            local.y=Mathf.Min(local.y,rig.TailLight==default ? .98f : rig.TailLight.y);
            normal=body.TransformDirection(normal);
            if (!shot.Anchored) at=body.TransformPoint(local)+normal*.035f;
        }

        // Bounds are authored in bind space. Resolve each moving joint before
        // the clone builds its turret or loader hierarchy.
        static (Bounds Box,int Joint)[] BindPlates(Transform body,string asset,int[] wheels)
        {
            var plates=new List<(Bounds,int)>(8+wheels.Length);
            string prefix=asset+"_Hit";
            var house=body.Find(asset+"_Cab_Glass") ? body.Find(asset+"_Cab") : null;
            foreach (Transform min in body)
            {
                string marker=min.name;
                if (!marker.StartsWith(prefix,System.StringComparison.Ordinal) ||
                    !marker.EndsWith("Min",System.StringComparison.Ordinal)) continue;
                string name=marker.Substring(prefix.Length,marker.Length-prefix.Length-3);
                bool track=name is "TrackL" or "TrackR";
                if (track && wheels.Length>0) continue;
                var max=body.Find(prefix+name+"Max");
                var box=new Bounds(min.localPosition,Vector3.zero);
                box.Encapsulate(max.localPosition);
                var joint=name switch
                {
                    "Cargo"=>body.Find(asset+"_Freight"),
                    // The house of an excavator that turns carries its driver and its engine. On a truck the engine stays, and the
                    // box called Bed is the house.
                    "Cab" or "Engine" or "Bed" when !house || name==(body.Find(prefix+"BedMin") ? "Engine" : "Bed")=>null,
                    "Engine" or "Bed"=>house,
                    _ when track=>body.Find(asset+"_TrackSpec"),
                    "Turret" or "Cab" or "Boom" or "Stick" or "Bucket"=>body.Find(asset+"_"+name),
                    _=>null
                };
                // TrackSpec stores dimensions until the rig makes it the running gear origin.
                // Packing cases between seats changes their drawn width, never the cargo hit volume.
                if (joint && !track && name!="Cargo") box.center-=joint.localPosition;
                plates.Add((box,joint ? joint.GetSiblingIndex() : -1));
            }
            // A scar and a click must agree on the same wheel, including the gaps between axles.
            foreach (int index in wheels)
                plates.Add((body.GetChild(index).GetComponent<MeshFilter>().sharedMesh.bounds,index));
            return plates.ToArray();
        }

        // Prefer the first incoming face. A grazing hit on the broader
        // simulation hull may miss every plate, so keep its nearest edge.
        internal static Transform PlateContact(VehicleRig rig,Vector3 from,ref Vector3 at,ref Vector3 normal,bool stopAtHull=false)
        {
            var travel=at-from;
            // A burst tyre has non-uniform scale. Preserve the same ray parameter on every plate.
            (Vector3 origin,Vector3 direction) Approach(Transform frame) =>
                (frame.InverseTransformPoint(from),frame.InverseTransformVector(travel));
            var body=Approach(rig.Body);
            Transform part=null;
            // A tool already has a contact at the chassis (ray parameter 1). Only a direct hit closer than that can replace it.
            float gap=stopAtHull ? 0 : float.PositiveInfinity, first=stopAtHull ? 1 : float.PositiveInfinity;
            foreach (var (box,partTransform) in rig.Plates)
            {
                var frame=rig.PlateFrame(partTransform);
                if (!frame) continue;
                var ray=frame==rig.Body ? body : Approach(frame);
                var min=box.min;
                var max=box.max;
                for (int axis=0;axis<3;axis++)
                {
                    float d=ray.direction[axis];
                    if (Mathf.Abs(d)<.00001f) continue;
                    float face=d>0 ? min[axis] : max[axis];
                    float distance=(face-ray.origin[axis])/d;
                    if (distance<0) continue;
                    var hit=ray.origin+ray.direction*distance;
                    hit[axis]=face;
                    var point=Vector3.Max(min,Vector3.Min(hit,max));
                    float miss=frame.TransformVector(point-hit).sqrMagnitude;
                    if (miss>gap || miss==gap && distance>=first) continue;
                    gap=miss;
                    first=distance;
                    part=frame;
                    at=frame.TransformPoint(point);
                    var outward=Vector3.zero;
                    outward[axis]=-Mathf.Sign(d);
                    normal=frame.TransformDirection(outward);
                }
            }
            return part;
        }

        // Intersect the approach with the fixed chassis in model space. Use
        // the deck height even on a slope or with the suspension compressed.
        internal static Vector3 HullFace(Bounds hull,Vector3 from,out Vector3 normal)
        {
            var d=from-hull.center;
            float x=d.x/Mathf.Max(.01f,hull.extents.x);
            float z=d.z/Mathf.Max(.01f,hull.extents.z);
            float distance=Mathf.Max(Mathf.Abs(x),Mathf.Abs(z));
            if (distance<.001f)
            {
                normal=Vector3.up;
                return hull.center+normal*hull.extents.y;
            }
            normal=Mathf.Abs(x)>Mathf.Abs(z) ? Vector3.right*Mathf.Sign(x) : Vector3.forward*Mathf.Sign(z);
            d/=distance;
            d.y=Mathf.Clamp(d.y,-.15f*hull.extents.y,.38f*hull.extents.y);
            return hull.center+d;
        }

        // Both reticles stay centred even when the pointer touches an extremity.
        internal bool TargetBounds(int key,out Transform body,out Bounds bounds)
        {
            body=null;
            bounds=default;
            if (!sightings.TryGetValue(key,out var f) || !f.Shown || !Targetable(f)) return false;
            body=f.Body;
            bounds=TargetBounds(f);
            return true;
        }

        static Bounds TargetBounds(Figure f)
        {
            if (f.Vehicle!=null) return f.Vehicle.Hull;
            float level=f.Placed && f.Act!=null ? f.Act.Depth : f.Distant.Level;
            float prone=Mathf.InverseLerp(KneeDepth,1,level);
            float height=Mathf.Lerp(Mathf.Lerp(1.8f,1.23f,level/KneeDepth),.55f,prone);
            float front=Mathf.Lerp(.37f,Skirmish.ProneFront,prone);
            float rear=Mathf.Lerp(.37f,Skirmish.ProneRear,prone);
            var box=new Bounds();
            box.SetMinMax(new Vector3(-.37f,0,-front),new Vector3(.37f,height,rear));
            return box;
        }

        // Compare all faces in metres along the camera ray, including models
        // that are compressed across the ground but retain their full height.
        static Ray LocalRay(Ray ray,Transform frame,out float scale)
        {
            var local=frame.worldToLocalMatrix;
            var direction=local.MultiplyVector(ray.direction);
            scale=direction.magnitude;
            return new Ray(local.MultiplyPoint3x4(ray.origin),direction);
        }

        static float GapSquared(Ray ray,Vector3 point) => Vector3.Cross(point-ray.origin,ray.direction).sqrMagnitude;

        static bool NearRay(Figure f,Ray ray,float margin=0)
        {
            float reach=(f.Vehicle==null ? 2.6f : 10)+margin;
            return GapSquared(ray,f.DisplayPoint)<=reach*reach;
        }

        static float VehicleDepth(VehicleRig rig,Ray ray,Camera lens,Vector2 screen,out Vector3 nearest)
        {
            float depth=float.PositiveInfinity,gap=float.PositiveInfinity;
            Vector3 near=default;
            void Face(Transform frame,Bounds box)
            {
                var local=LocalRay(ray,frame,out float scale);
                if (box.IntersectRay(local,out float hit)) depth=Mathf.Min(depth,hit/scale);
                if (depth<float.PositiveInfinity) return;
                var point=frame.TransformPoint(box.center);
                float d=((Vector2)lens.WorldToScreenPoint(point)-screen).sqrMagnitude;
                if (d<gap) { gap=d; near=point; }
            }
            void Part(Transform frame)
            {
                if (frame && frame.gameObject.activeSelf && frame.TryGetComponent<MeshFilter>(out var filter))
                    Face(frame,filter.sharedMesh.bounds);
            }
            foreach (var (box,part) in rig.Plates)
            {
                var frame=rig.PlateFrame(part);
                if (frame) Face(frame,box);
            }
            Part(rig.Cradle);
            Part(rig.Emitter);
            Part(rig.Canopy);
            Part(rig.Gate);
            Part(rig.LeftDoor);
            Part(rig.RightDoor);
            Part(rig.LeftLid);
            Part(rig.RightLid);
            nearest=near;
            return depth;
        }

        // A capsule is a line of spheres. Find the first sphere face along
        // the ray, clamping its centre to the two joints for rounded ends.
        static float CapsuleDepth(Ray ray,Vector3 a,Vector3 b,float radius)
        {
            var axis=b-a;
            var offset=a-ray.origin;
            var side=Vector3.Cross(offset,ray.direction);
            var span=Vector3.Cross(axis,ray.direction);
            float along=Vector3.Dot(axis,ray.direction);
            float t=along<0 ? 1 : 0;
            if (span.sqrMagnitude>1e-8f)
            {
                float mid=-Vector3.Dot(side,span)/span.sqrMagnitude;
                float chord=radius*radius-(side+span*mid).sqrMagnitude;
                if (chord<0) return float.PositiveInfinity;
                t=Mathf.Clamp01(mid-along*Mathf.Sqrt(chord/(span.sqrMagnitude*axis.sqrMagnitude)));
            }
            float gap=radius*radius-(side+span*t).sqrMagnitude;
            return gap<0 ? float.PositiveInfinity : Vector3.Dot(offset,ray.direction)+along*t-Mathf.Sqrt(gap);
        }

        float FigureDepth(Figure f,Ray ray,Camera lens,Vector2 screen,out Vector3 nearest)
        {
            if (f.Shown && f.Vehicle!=null) return VehicleDepth(f.Vehicle,ray,lens,screen,out nearest);
            nearest=f.DisplayPoint;
            var body=f.Act;
            if (f.Shown && body==null) return float.PositiveInfinity;
            float depth=float.PositiveInfinity,gap=float.PositiveInfinity;
            Vector3 near=default;
            void Segment(Vector3 a,Vector3 b,float radius)
            {
                depth=Mathf.Min(depth,CapsuleDepth(ray,a,b,radius*f.Stature));
                if (depth<float.PositiveInfinity) return;
                // Find the closest point on the projected bone, then undo perspective
                // before casting through it again to check cover.
                var start=lens.WorldToScreenPoint(a);
                var end=lens.WorldToScreenPoint(b);
                if (start.z<=0 || end.z<=0) return;
                Vector2 line=end-start,offset=screen-(Vector2)start;
                float t=line.sqrMagnitude>0 ? Mathf.Clamp01(Vector2.Dot(offset,line)/line.sqrMagnitude) : 0;
                float d=(offset-line*t).sqrMagnitude;
                if (d>=gap) return;
                gap=d;
                near=Vector3.Lerp(a,b,lens.orthographic ? t : t*start.z/Mathf.Lerp(end.z,start.z,t));
            }
            if (!f.Shown)
            {
                Segment(f.OverviewHip-f.OverviewAxis,f.OverviewHip+f.OverviewAxis,.21f);
                nearest=near;
                return depth;
            }
            void Side(int leg,int arm)
            {
                Segment(body.At(leg),body.At(leg+1),.115f);
                Segment(body.At(leg+1),body.At(leg+2),.093f);
                Segment(body.At(leg+2),body.At(leg+3),.09f);
                Segment(body.At(arm),body.At(arm+1),.09f);
                Segment(body.At(arm+1),body.Palm(arm+2),.077f);
            }
            Segment(body.At(Takes.Hips),body.At(Takes.Chest),.215f);
            Segment(body.At(Takes.ArmL),body.At(Takes.ArmR),.12f);
            Segment(body.At(Takes.Neck),body.Bone(Takes.Head).TransformPoint(Vector3.up*.135f),.145f);
            if (f.Person.Load!=FieldLoad.NoPack)
                Segment(body.At(Takes.Chest),body.Bone(Takes.Chest).TransformPoint(Vector3.forward*.21f),.175f);
            Side(Takes.LegL,Takes.ArmL);
            Side(Takes.LegR,Takes.ArmR);
            if (InfantryMuzzle(f,out var muzzle)) Segment(f.Tube is { Held:true } tube ? tube.Rear : body.Gun.position,muzzle,.046f);
            nearest=near;
            return depth;
        }

        (Structure house,Site site,float depth) SceneryAt(Ray ray,Vector3 end)
        {
            var map=game.Map;
            var house=FieldGame.StructureUnder(map,ray,end,out float depth);
            // Keep the roof's hover area stable while it fades. Only the
            // remaining wall and floor should hide people in the cutaway.
            if (house is { CanAdapt:true } && house.Id<buildings.Count && buildings[house.Id] is { Open:>.5f } b)
            {
                float top=map.Natural(house.Center)+house.Floor;
                if (house.City!=null) top+=b.ViewLevel*house.Pitch+CutSill;
                else if (b.Inspecting) top+=CutSill+(b.Stripped>.5f ? 0 : Structure.Upstairs);
                else top+=b.Cut>.5f ? Structure.Upstairs : house.Overhead;
                float start=(top-ray.origin.y)/ray.direction.y;
                if (start>depth)
                {
                    depth=float.PositiveInfinity;
                    if (top>end.y)
                    {
                        var lower=ShotPath.Pick(map,ray.GetPoint(start),end);
                        if (lower.Blocked) depth=Vector3.Dot(lower.Point-ray.origin,ray.direction);
                    }
                }
            }

            Site site=null;
            float limit=Vector3.Dot(end-ray.origin,ray.direction);
            for (int i=0;i<game.Armies.Count;i++)
            {
                var owner=game.Armies[i];
                var bodies=siteBodies[i];
                if (bodies==null) continue;
                for (int j=0;j<bodies.Count;j++)
                {
                    var s=owner.Sites[j];
                    bool station=s.Plan.Ring;
                    if (station ? s.Gone : !bodies[j] || !ShowsSite(s)) continue;
                    float reach=s.Plan.Pad ? Landing.Reach : 14;
                    if (GapSquared(ray,s.Position.World(map.Natural(s.Position)))>reach*reach) continue;
                    if (s.Host==null)
                    {
                        var shape=map.ServiceCover(s,owner.Faction);
                        var surface=new ShotPath { Time=1 };
                        bool hit=surface.Trace(shape,ray.origin,end);
                        if (s.Plan.Pad) hit|=surface.Trace(map.ReportedBay(s,looks[s].Broken),ray.origin,end);
                        if (hit && surface.Time*limit<depth)
                        {
                            depth=surface.Time*limit;
                            house=null;
                            site=owner==game.Own && !s.Lost ? s : null;
                        }
                        continue;
                    }
                    var body=station ? buildings[s.Host.Id].Body : bodies[j];
                    if (!body) continue;
                    var local=LocalRay(ray,body,out float scale);
                    foreach (var box in SiteSurfaces(s,owner.Faction))
                    {
                        if (!box.IntersectRay(local,out float hit) || hit/scale>=depth || hit/scale>limit) continue;
                        depth=hit/scale;
                        house=s.Host;
                        site=owner==game.Own && !s.Lost ? s : null;
                    }
                }
            }
            // The open centre of a nest or trench ring belongs to the post.
            if (house==null && site==null && float.IsPositiveInfinity(depth))
                foreach (var s in map.ShotCandidates(end.Ground(),end.Ground()))
                    if (s.Holdable && (s.Collapsed && s.Contains(end.Ground()) ||
                        s.OpenWork && (s.Center-end.Ground()).sqrMagnitude<=s.Half.x*s.Half.x))
                    { house=s; break; }
            return (house,site,depth);
        }

        bool Displayed(Figure f) => !f.CarryHidden && f.Opacity>0 &&
            (f.Shown && f.Placed || f.Distant.NextPass==wearPass+1);

        static Vector3 BodyCenter(Figure f) =>
            f.Shown ? f.Body.TransformPoint(TargetBounds(f).center) : f.OverviewHip;

        internal (Group group,int member,int? enemy,Structure house,Site site,Structure cutaway,Group behind) Pick(FieldGame play,Vector2 screen,
            bool actors=true,bool assist=true)
        {
            var lens=play.Rig.Lens;
            if (!lens.pixelRect.Contains(screen)) return default;
            // Stop just above the surveyed surface, even inside a shell hole.
            var end=play.Rig.PointerPoint(screen,out var ray)-ray.direction*.005f;
            var (house,site,depth)=SceneryAt(ray,end);
            if (!actors) return (null,-1,null,house,site,null,null);
            float scale=play.Display.Scale;
            float groundDepth=Vector3.Dot(end-ray.origin,ray.direction);
            float bestGap=float.PositiveInfinity;
            Vector2 snap=default;
            Structure room=house;
            Group unit=null;
            int member=-1;
            int? enemy=null;
            // Whose outline shows through the wall at the pointer, inside the house or behind it.
            Group behind=null;
            int shown=-1;
            float outline=float.PositiveInfinity;
            for (int i=0;i<groups.Count;i++)
            {
                var g=game.OwnGroups[i];
                bool selectable=play.Display.CanMark(g);
                for (int m=0;m<g.Reports.Length;m++)
                {
                    var f=groups[i][m];
                    if (selectable && g.Reports[m].OnField || f.Vehicle is { WreckTick:>=0 }) Test(f,g,m);
                }
            }
            for (int i=0;i<visible.Count;i++)
            {
                if (game.Relative(visible[i].Side)>0) continue;
                int key=visible[i].Key;
                if (sightings.TryGetValue(key,out var f) && (f.Down || Targetable(f))) Test(f,null,i);
            }
            // A near miss never competes with a direct hit. Cast again at the
            // closest visible joint so cover and foreground units still win.
            if (float.IsPositiveInfinity(depth) && bestGap<float.PositiveInfinity)
            {
                var tap=Pick(play,snap,assist:false);
                if (tap.group!=null || tap.enemy!=null) return tap;
            }
            return (unit,unit==null ? shown : member,enemy,house,site,room,unit==null && enemy==null ? behind : null);

            void Test(Figure f,Group group,int index)
            {
                if (!Displayed(f)) return;
                float tolerance=scale*(group==null ? 9 : 12);
                float radius=tolerance*play.Rig.SpanAt(f.DisplayPoint)/lens.pixelHeight;
                if (!NearRay(f,ray,radius)) return;
                float hit=FigureDepth(f,ray,lens,screen,out var near);
                bool blocked=f.Down || f.Vehicle is { WreckTick:>=0 };
                if (!blocked && group!=null && room!=null && (f.Outline>0 || group.Reports[index].Building==room.Id))
                {
                    float off=hit<float.PositiveInfinity ? 0 : ((Vector2)lens.WorldToScreenPoint(near)-screen).sqrMagnitude;
                    if (off<=tolerance*tolerance && off<outline) (behind,shown,outline)=(group,index,off);
                }
                if (hit<depth && hit<groundDepth)
                {
                    depth=hit;
                    house=f.LastRoom==room?.Id ? room : null;
                    site=null;
                    unit=blocked ? null : group;
                    member=unit==null ? -1 : index;
                    enemy=group==null && !blocked ? index : null;
                }
                else if (assist && !blocked && house==null && float.IsPositiveInfinity(depth) && float.IsPositiveInfinity(hit))
                {
                    var pos=lens.WorldToScreenPoint(near);
                    float gap=((Vector2)pos-screen).sqrMagnitude;
                    if (pos.z<=0 || gap>=bestGap || gap>tolerance*tolerance) return;
                    if (!play.Display.Exposed(pos)) return;
                    bestGap=gap;
                    snap=pos;
                }
            }
        }

        internal bool InBox(FieldGame play,Group group,int member,Rect rect)
        {
            var f=groups[group.Id][member];
            if (!Displayed(f)) return false;
            var lens=play.Rig.Lens;
            var point=BodyCenter(f);
            for (int i=0;i<2;i++)
            {
                var p=lens.WorldToScreenPoint(point);
                p.x=Mathf.Clamp(p.x,rect.xMin,rect.xMax);
                p.y=Mathf.Clamp(p.y,rect.yMin,rect.yMax);
                if (!play.Display.Exposed(p)) return false;
                var ray=play.Rig.ScreenRay(p);
                if (!NearRay(f,ray)) return false;
                float hit=FigureDepth(f,ray,lens,p,out point);
                if (hit<float.PositiveInfinity) return hit<SceneryAt(ray,ray.GetPoint(hit)).depth;
            }
            return false;
        }

        internal float DisplayedAlpha(int key,out Vector3 point)
        {
            point=default;
            if (!sightings.TryGetValue(key,out var f) || !f.Shown) return 0;
            point=f.DisplayPoint;
            return f.Opacity;
        }

        void Opacity(Figure f,float alpha,bool repaint=false)
        {
            if (!repaint && Mathf.Abs(alpha-f.Opacity)<.001f && (alpha<1 || f.Opacity==1)) return;
            PaintWear(f,alpha);
            f.Opacity=alpha;
            if (f.Vehicle!=null) f.Vehicle.Shown=alpha;
            foreach (var man in f.Crew) Opacity(man.Figure,alpha*man.Presence,repaint);
            foreach (var man in f.Riders)
                if (man!=null) Opacity(man.Figure,alpha*man.Presence,repaint);
            if (f.Leaving!=null)
                foreach (var leaver in f.Leaving) Opacity(leaver.Man,alpha,repaint);
        }

        void HideContact(Figure f)
        {
            if (f.ActiveIndex<0) return;
            int last=activeContacts.Count-1;
            var moved=activeContacts[last];
            activeContacts[f.ActiveIndex]=moved;
            moved.ActiveIndex=f.ActiveIndex;
            activeContacts.RemoveAt(last);
            f.ActiveIndex=-1;
            Show(f,false);
            f.Placed=false;
            f.Missing=0;
            f.RejoinOffset=Vector2.zero;
        }

        void RetireContact(int key)
        {
            if (!sightings.Remove(key,out var f)) return;
            HideContact(f);
            DestroyFigure(f);
        }

        static void DestroyFigure(Figure f)
        {
            if (!f.Body) return;
            DropLeavers(f);
            f.Tube?.Clear();
            if (Application.isPlaying) Object.Destroy(f.Body.gameObject);
            else Object.DestroyImmediate(f.Body.gameObject);
        }

        // Enemy bodies stay where they fell for 100 s, or until 50 newer ones
        // are in sight, then fade over 10 s: never popped out in view. Our
        // own dead stay until medics bring them in.
        const float BodySeconds=100, BodyFade=10;

        // Nobody learns from the picture that a wreck out of his sight is being cleared away.
        float HullAlpha(int key,in Motion pose,float now) =>
            pose.Dead && game.Salvage.Remains(key,now) is var left && left<1 && game.Observed(game.Viewer,pose.Position) ? left : 1;
        const int Bodies=50;
        readonly Dictionary<int,(float from,float until)> bodyFade=new();
        readonly List<int> bodyTicks=new(64);
        readonly List<int> retired=new();
        int bodyCheck=-1;

        // Age out only observed losses and confirmed surrenders. A unit going
        // out of sight says nothing about what has happened to it since.
        void BodyCap(float now,bool changed)
        {
            if (!changed && game.Ticks<bodyCheck) return;
            bodyCheck=game.Ticks+Production.TicksPerSecond;
            foreach (var (key,f) in sightings)
                if (game.OwnDesk.Surrendered(key) ||
                    f.Died is int died && BodyAlpha(key,died,now)<=0)
                    retired.Add(key);
            foreach (int key in retired) RetireContact(key);
            retired.Clear();

            // Only early fades need a record after their rig has gone.
            foreach (var (key,fade) in bodyFade)
                if (now>=fade.until) retired.Add(key);
            foreach (int key in retired) bodyFade.Remove(key);
            retired.Clear();

            bodyTicks.Clear();
            foreach (var e in visible)
                if (e.Motion.Dead && e.Stats.Human) bodyTicks.Add(e.Motion.InjuryTick);
            if (bodyTicks.Count<=Bodies) return;
            bodyTicks.Sort();
            int cutoff=bodyTicks[bodyTicks.Count-Bodies];
            foreach (var e in visible)
            {
                if (!e.Motion.Dead || !e.Stats.Human || e.Motion.InjuryTick>=cutoff) continue;
                float natural=e.Motion.InjuryTick+BodySeconds/Skirmish.Step;
                if (now<natural) bodyFade.TryAdd(e.Key,(now,natural+BodyFade/Skirmish.Step));
            }
        }

        // 1 while a body lies, down to 0 as it fades.
        float BodyAlpha(int key,int died,float now)
        {
            float from=bodyFade.TryGetValue(key,out var fade) ? fade.from : died+BodySeconds/Skirmish.Step;
            return 1-Mathf.Clamp01((now-from)*Skirmish.Step/BodyFade);
        }

        internal int DrawnBodies(out float oldest)
        {
            oldest=0;
            int count=0;
            foreach (var f in activeContacts)
            {
                if (f.Vehicle!=null || !f.Down || !f.Shown || f.Opacity<=.01f) continue;
                ++count;
                if (f.Died is int died) oldest=Mathf.Max(oldest,(game.Ticks-died)*Skirmish.Step);
            }
            return count;
        }

        bool revealEnemies,airLastFrame;
        internal bool AirFeed { get; private set; }
        // The scout team whose drone the player looks through, or -1. That picture is the side's own, from another eye.
        internal int LensDrone { get; private set; }=-1;
        internal bool Thermal => thermalGain>0;
        internal Town.Observation Observe(Town town) => RevealEnemies ? town.Live : town.Watched(game.Viewer,game.Ticks);
        bool lowView;
        internal bool RevealEnemies { get => (revealEnemies || AtCamp || game.Own.Beaten) && !AirFeed && !lowView; set => revealEnemies=value; }
        internal bool ShowsLaunch(in Shot shot) => (shot.Seen || RevealEnemies) &&
            (!AirFeed || shot.Side==game.Viewer || InSight.Contains(shot.Shooter));
        internal bool ShowsBlast(Vector3 point) => RevealEnemies ||
            (AirFeed ? game.AirSeesPoint(point) : game.SeenBlast(point,game.Viewer));
        // From the air there is only what the aircraft covers, even of what men on the ground have reported.
        internal bool InPicture(Vector3 point) => !AirFeed || game.AirSeesPoint(point);
        internal IReadOnlyList<Grenade> GrenadePoses => RevealEnemies ? game.AllGrenades : game.Grenades;
        internal IReadOnlyList<Shot> ShotPoses => RevealEnemies ? game.AllShots : game.Shots;
        internal static bool ShowsSite(Site site,int viewer,bool revealEnemies) =>
            !site.Gone && (revealEnemies || site.SeenBy(viewer));
        internal bool ShowsSite(Site site) => ShowsSite(site,game.Viewer,RevealEnemies);
        internal bool RivalSiteTaken(Force enemy,int index) => RevealEnemies ? enemy.Sites[index].Lost : game.ReportedTaken(enemy,index);
        internal float SiteCapture(Site site) => site.Side==game.Viewer || RevealEnemies ? site.Capture : 0;
        internal IReadOnlyList<VisibleEnemy> EnemyPoses => visible;
        bool revealedLastFrame;
        int contactViewer;
        float contactTick;
        readonly Dictionary<int,int> revealedHelpers=new();

        // Only the player gets this picture. Never add a witness, a radio report
        // or a remembered wreck just because the player switched off fog.
        void RevealField(float fraction,Dictionary<int,Sighting> picture)
        {
            visible.Clear();
            revealedHelpers.Clear();
            fraction=Mathf.Clamp01(fraction);
            var armies=game.Armies;
            for (int i=0;i<armies.Count;i++)
            {
                var force=armies[i];
                if (force==game.Own) continue;
                foreach (var team in game.Teams(force.Side))
                {
                    if (team.Isolated || team.Safe) continue;
                    foreach (var p in team.People)
                    {
                        if (p.Aboard || p.Recovered || p.Cleared) continue;
                        var enemy=new VisibleEnemy(p,fraction,game.Ticks);
                        if (Deserted && (team.Stats.Human || !enemy.Motion.Dead)) continue;
                        visible.Add(enemy);
                        if (p.Helper is { } helper) revealedHelpers.Add(p.Key,helper.Key);
                        if (p.Mobile && game.Relative(force.Side)<0)
                            picture[p.Key]=new Sighting(p.Key,game.Ticks,"Live view",enemy.Motion.Position,enemy.Motion.Facing,team.Stats,enemy.Motion.Post,enemy.Motion.FlightHeight);
                    }
                }
            }
        }

        // A paused view can change its roster without advancing Unity's frame or the fade clock.
        bool HeldContact(Figure f) => f.ActiveIndex>=0 && f.SeenPass!=wearPass;
        readonly List<Figure> glimpses=new();
        bool Sampled(int key)
        {
            for (int i=0;i<visible.Count;i++) if (visible[i].Key==key) return true;
            return false;
        }

        void Contacts(in FigureFrame frame,float fraction,float phase,float dt,Dictionary<int,Sighting> picture)
        {
            bool changed=RevealEnemies!=revealedLastFrame || airLastFrame!=AirFeed || contactViewer!=game.Viewer;
            contactViewer=game.Viewer;
            airLastFrame=AirFeed;
            revealedLastFrame=RevealEnemies;
            if (AirFeed) game.AirContacts(fraction,visible);
            else if (RevealEnemies) RevealField(fraction,picture);
            else game.VisibleEnemies(fraction,visible);
            float now=game.Ticks+fraction;
            BodyCap(now,changed);
            float elapsed=Mathf.Max(0,now-contactTick)*Skirmish.Step;
            contactTick=now;
            // An arrival finishes even if the player pauses on it.
            float step=FadeIn*Mathf.Max(elapsed,Time.deltaTime);
            int live=visible.Count;
            observed.Clear();
            for (int i=0;i<live;i++) observed[visible[i].Key]=i;
            // Remember only the final observed pose. Never add remembered
            // hulls to InSight, radar, targeting or the live audio contacts.
            if (AirFeed) game.AirWrecks(visible);
            else if (!RevealEnemies)
                foreach (var wreck in game.WitnessedWrecks)
                    if (wreck.Side!=game.Viewer && !InSight.Contains(wreck.Key)) visible.Add(wreck);
            // Sight can return elsewhere and go again before the older figure has faded.
            // Place that glimpse where it was, then hold and fade it like any other.
            if (!changed && !AirFeed && !lowView && !RevealEnemies)
                foreach (var f in glimpses)
                    if (f.Elsewhere is { } last && sightings.ContainsKey(last.Key) && !Sampled(last.Key)) visible.Add(last);
            glimpses.Clear();
            // Prepare a reported contact between camera moves. This spreads
            // the first overview's model setup across frames. Anyone actually
            // in view always gets their rig immediately.
            rigPrepared=false;
            int frameNumber=Time.frameCount;
            Frame.Each((v:this,frame,changed,live,now,step,frameNumber,phase,dt),visible.Count,static (x,i) =>
            {
                var (v,frame,changed,live,now,step,frameNumber,phase,dt)=x;
                var (game,sightings)=(v.game,v.sightings);
                var enemy=v.visible[i];
                bool human=enemy.Stats.Human;
                bool dead=human && enemy.Motion.Dead;
                float body=dead ? v.BodyAlpha(enemy.Key,enemy.Motion.InjuryTick,now) : human ? 1 : v.HullAlpha(enemy.Key,enemy.Motion,now);
                if (body<=0)
                {
                    v.RetireContact(enemy.Key);
                    return;
                }
                if (enemy.Motion.Building>=0)
                {
                    var b=v.buildings[enemy.Motion.Building];
                    b.Entry?.Pass(enemy.Motion);
                    int opened=b.Opened;
                    b.OpenWindow(enemy.Motion.Post,v.wallVertices,v.paneIndices);
                    if (opened!=b.Opened) v.buildings.Schedule(b);
                }
                var point=enemy.Motion.Position;
                if (!human && i<live) v.ClearCamp(point,enemy.Motion.Facing,Routes.WreckSize(enemy.Stats,enemy.Vehicle));
                sightings.TryGetValue(enemy.Key,out var f);
                // Footprints and wounds follow direct sight, even before a
                // person's first camera visit. Only bind the rig when needed.
                if (human && f==null) sightings.Add(enemy.Key,f=Register(enemy.Stats,enemy.Key,enemy.Motion.Kit));
                if (dead) f.Died=enemy.Motion.InjuryTick;
                var coordinate=v.Sample(f,enemy.Motion);
                bool draw=frame.Contains(coordinate,enemy.Role) && !v.CutAway(enemy.Motion);
                if (f?.Renderers==null && (draw || !v.rigPrepared && !enemy.Motion.Dead))
                {
                    int paint=v.ArmyPaint(game.EquipmentFaction(enemy.Key),game.EquipmentSide(enemy.Key));
                    if (f==null)
                    {
                        // First its place, then the hull, or one that can't be built would be built anew in every frame.
                        sightings.Add(enemy.Key,f=Register(enemy.Stats,enemy.Key,enemy.Motion.Kit));
                        v.BindModel(f,enemy.Stats,paint);
                        if (!enemy.Motion.Dead) v.Enlist(f,game.EquipmentSide(enemy.Key)==enemy.Side ? paint : v.PaintSide(enemy.Side),enemy.Key);
                    }
                    else v.BindModel(f,enemy.Stats,paint,enemy.Role,enemy.Slot);
                    if (!draw) Show(f,false);
                    v.rigPrepared=true;
                }
                v.ContactWear(f,enemy);
                if (f!=null && f.Vehicle==null && (enemy.Motion.InjuryTick>=0 || f.Wound.Active))
                    v.ObserveWound(f,enemy.Motion,draw);
                if (!changed && f is { ActiveIndex:>=0, Missing:>0 } &&
                    (f.Elsewhere.HasValue || !draw || !v.Rejoins(f,enemy)))
                {
                    f.Elsewhere=enemy;
                    v.Sample(f,f.Point); // Its feet are still on the old ground.
                    return;
                }
                if (!draw)
                {
                    if (!human && (i<live || v.AirFeed) && enemy.Motion.Wear>0 && !enemy.Motion.Recovered && !v.CutAway(enemy.Motion))
                        v.FireOutside(enemy.Vehicle,enemy.Role,enemy.Key,enemy.Motion,coordinate,phase,false);
                    if (f!=null)
                    {
                        v.HideContact(f);
                        f.Elsewhere=null;
                    }
                    return;
                }
                bool entering=f.ActiveIndex<0;
                if (entering)
                {
                    f.ActiveIndex=v.activeContacts.Count;
                    v.activeContacts.Add(f);
                }
                bool wrecked=enemy.Motion.Dead && f.Vehicle!=null;
                f.ContactSide=enemy.Side;
                f.Down=enemy.Motion.Dead || enemy.Motion.Health==Condition.Unable;
                if (wrecked && f.Vehicle.WreckTick<0)
                    f.Vehicle.DiscoveredWreck=!game.WitnessedLoss(enemy.Key,enemy.Motion.DamageTick);
                Show(f,true);
                v.through.Mark(f,coordinate,enemy.Side,enemy.Motion);
                // A held pose cannot tell us about a set-down or a change of window out of sight.
                bool changedPost=f.LastPost!=enemy.Motion.Post || f.LastPost>=0 && f.LastRoom!=enemy.Motion.Building;
                if ((f.InTransfer || enemy.Motion.Shouldered || changedPost) && f.SeenPass!=v.wearPass-1 &&
                    (f.Point!=point || phase>f.PosedPhase+dt)) f.Placed=false;
                if (changed && f.Missing>0) f.Placed=false; // The whole picture changed. Start from the live pose.
                if (changed || !f.Placed) f.RejoinOffset=Vector2.zero;
                else if (f.Missing>0)
                {
                    if (f.Animation && Fallen(enemy.Motion)) f.Placed=false;
                    if (f.Placed && !enemy.Motion.Indoors && f.LastRoom<0) f.RejoinOffset=f.DisplayPoint.Ground()-point;
                }
                // Come up from nothing on a new sighting. One the camera has only now turned to is already there.
                float shown=!entering ? f.Opacity : f.Elsewhere.HasValue || f.Wear.Fresh ? 0 : 1;
                f.Elsewhere=null;
                v.Opacity(f,changed || v.AirFeed || v.RevealEnemies ? body : Mathf.Min(body,Mathf.MoveTowards(shown,1,step)));
                // A held contact keeps its last recoil only until sight returns.
                if (f.Missing>0) f.Act?.EndRecoil();
                f.Missing=0;
                f.SeenAt=i<live ? frameNumber : -1;
                f.SeenPass=v.wearPass;
                f.Vehicle?.Observe(enemy.Motion,enemy.Motion.Dead || i>=live ? null : game.People[enemy.Key],now,false);
                v.Animate(f,enemy.Motion,coordinate.y,phase,dt,false);
                if (NeedsHelp(f,enemy.Motion)) v.contactPatients.Add((f,i));
            },static (x,i) => Named(x.v.visible[i]),static (x,i) =>
            {
                if (!x.v.sightings.TryGetValue(x.v.visible[i].Key,out var f)) return;
                x.v.HideContact(f);
                Show(f,false);
            });
            Frame.Each((v:this,last:activeContacts.Count-1,frame,changed,now,elapsed,step),activeContacts.Count,static (x,k) =>
            {
                var (v,last,frame,changed,now,elapsed,step)=x;
                var game=v.game;
                var f=v.activeContacts[last-k];
                if (!v.HeldContact(f)) return;
                // Changing the setting must also remove hidden models while paused.
                // An empty hull stays in the picture until somebody sees that it is gone.
                if (changed || v.AirFeed || v.lowView || v.RevealEnemies || f.Vehicle!=null && f.Down ||
                    f.Vehicle==null && game.OwnDesk.Surrendered(f.Person.Key)) { v.HideContact(f); return; }
                f.SmokeSeconds=f.SmokeWeight=0;
                f.Missing+=elapsed;
                bool elsewhere=f.Elsewhere.HasValue;
                if (f.Missing>=FadeEnd || elsewhere && f.Opacity<=step || f.LastRoom>=0 && v.buildings[f.LastRoom].Data.FellSince(game.Ticks-Mathf.CeilToInt(f.Missing/Skirmish.Step)) ||
                    v.CutAway(f.LastRoom,f.LastFloor))
                {
                    v.HideContact(f);
                    if (elsewhere) v.glimpses.Add(f);
                    return;
                }
                float alpha=elsewhere ? f.Opacity-step : ContactAlpha(f.Missing);
                if (f.Died is int died) alpha=Mathf.Min(alpha,v.BodyAlpha(f.Person.Key,died,now));
                // A glimpse shorter than the arrival still reaches full strength while it holds.
                v.Opacity(f,Mathf.Min(alpha,f.Opacity+step));
                v.through.Keep(f);
                if (f.Vehicle!=null)
                {
                    v.DrawTracks(f);
                    v.effects.KeepBurning(f.ModelRole,f.DisplayPoint,f.Vehicle.ChassisRotation,f.Phase,f.Missing,f.Vehicle);
                    if (f.Vehicle.Rotor!=null) v.effects.RotorDisc(f.Vehicle.Rotor,f.Opacity);
                    else v.footing.Add(game.Map,f.Vehicle,f.Opacity);
                }
                if (!f.Animation || f.CarryHidden || !frame.Contains(f.DisplayPoint,f.ModelRole)) return;
                // No new orders, contacts or shots while a sighting fades.
                f.Advanced=f.Fired=false;
                if (f.Act!=null) v.performing.Add(f);
            },static (x,k) => x.v.Named(x.v.activeContacts[x.last-k]),static (x,k) => x.v.HideContact(x.v.activeContacts[x.last-k]));
        }

        readonly List<Transform>[] siteBodies=new List<Transform>[4];
        // Our buildings as they stand, the other side's
        // once one of our people has seen them. SiteLook.cs shows what being overrun does to one.
        void Bases(Force f,List<Transform> bodies)
        {
            while (bodies.Count < f.Sites.Count) bodies.Add(null);
            Frame.Each((v:this,f,bodies),f.Sites.Count,
                static (x,i) => x.v.DrawSite(x.f,x.bodies,i),static (x,i) => Frame.Of(x.f.Sites[i]));
        }

        // Lamps and stove mouths follow the displayed buildings.
        // An unseen construction must not give away its position.
        internal readonly List<Vector3> Stoves=new();
        readonly Dictionary<(Site site,int index),Transform> stoveMouths=new();
        internal static Transform Flue(Transform body,int index) => body.Find($"{body.name}_Flue{index}");
        bool lampsChanged=true, stovesChanged;
        // A lamp and the window it shines through, if any. The texel rows are read by LampLight in ReflectedSky.hlsl.
        struct Lamp
        {
            public int House; // or -1
            public Vector3 At;
            public float Ground, Candela, Reach;
            public Vector2 Glass; // level way from the lamp to the middle of its window, zero for a lamp in the open
            public float Rise, On; // from the lamp up to that middle, and the daylight in lux at which it is switched on
            public float Asleep; // the lamp burns while a larger share of the households is awake
            public float Stop; // metres from the lamp to the wall that ends its light, or far away
            public Vector2 Half; // width and height of the window
        }
        const int LampCell=4, LampSlots=8, LampLimit=8192; // metres, two texels, rows
        readonly Texture2D lampRows, lampCells;
        readonly List<Lamp> lampSources=new();
        readonly Dictionary<int,(int first,int count)> windowsOf=new(); // a house's lamps among them
        bool lampsSwitched;

        static bool HasLamp(Site site) => site.Plan.Base && site.Host==null;

        void SiteChanged(Site site,Transform body=null)
        {
            // Bind only the newly displayed model. A hidden site loses its flues.
            if (body)
            {
                for (int i=0;Flue(body,i) is Transform mouth;i++) stoveMouths.Add((site,i),mouth);
            }
            else
            {
                int i=0;
                while (stoveMouths.Remove((site,i))) ++i;
            }
            stovesChanged=true;
            if (HasLamp(site)) lampsChanged=true;
        }

        // A generator keeps the lamps round each flag burning. One goes out for good when its post is cleared away.
        List<Vale.Prop> streetLamps;
        int clearedPosts;
        void PowerLamps()
        {
            var map=game.Map;
            if (streetLamps==null)
            {
                streetLamps=new();
                foreach (var prop in map.Layout.props)
                    if (Lights.Powered(map.Layout,prop)) streetLamps.Add(prop);
            }
            for (;clearedPosts<map.Cleared.Count;clearedPosts++)
            {
                var gone=map.Cleared[clearedPosts].prop;
                if (gone.variety=="StreetLamp" && streetLamps.RemoveAll(post => post.Point==gone.Point)>0) lampsChanged=true;
            }
        }

        void RefreshFixtures()
        {
            if (lampsChanged)
            {
                lampSources.Clear();
                windowsOf.Clear();
                foreach (var post in streetLamps)
                {
                    var head=Lights.Head(post);
                    Hang(head.World(game.Map.Natural(head)+Lights.Mast*post.size),Lights.Street);
                }
                foreach (var b in buildings)
                    if (b.LitWindows) Windows(b);
            }
            if (stovesChanged) Stoves.Clear();
            for (int i=0;i<game.Armies.Count;i++)
                if (siteBodies[i]!=null) Tents(game.Armies[i],siteBodies[i]);
            if (lampsChanged) ShareLamps();
            else if (lampsSwitched) lampRows.Apply(false,false);
            lampsChanged=stovesChanged=lampsSwitched=false;

            void Tents(Force force,List<Transform> bodies)
            {
                for (int i=0;i<force.Sites.Count;i++)
                {
                    var site=force.Sites[i];
                    var body=bodies[i];
                    if (!body || looks[site].Dark) continue;
                    if (stovesChanged)
                    {
                        for (int j=0;stoveMouths.TryGetValue((site,j),out var mouth);j++)
                        {
                            Debug.Assert(mouth && mouth.parent==body);
                            Stoves.Add(mouth.position);
                        }
                    }
                    if (lampsChanged && HasLamp(site))
                        for (int s=-1;s<2;s+=2) Hang(body.TransformPoint(Lights.PorchAt(s)),Lights.Porch);
                }
            }
        }

        // A bare bulb of 100 watts gives 1340 lumens, so 107 candela to every side, and a pane lets four fifths through.
        // It hangs 2.4 m above the ground and 1.5 m behind the opening. By eye its light is gone 5 m in front of it.
        const float Bulb=107, Pane=.8f, Hung=2.4f, Behind=1.5f, Gone=5;
        internal bool Lamplit(Structure house) => windowsOf.TryGetValue(house.Id,out var own) && own.count>0 &&
            lampRows.GetPixelData<Vector4>(0)[4*(own.first+1)].y>Out;

        // An evening's fighting darkens and lights houses every second, a few of thousands. Their lamps keep their places on the
        // ground and only sink out of sight.
        const float Out=-1e4f;
        void Switch(Building b)
        {
            if (!windowsOf.TryGetValue(b.Data.Id,out var own))
            {
                lampsChanged|=b.LitWindows;
                return;
            }
            var rows=lampRows.GetPixelData<Vector4>(0);
            for (int i=own.first;i<own.first+own.count;i++)
            {
                var at=lampSources[i].At;
                rows[4*(i+1)]=new Vector4(at.x,b.LitWindows && !b.Hushed ? at.y : Out,at.z,lampSources[i].Candela);
            }
            lampsSwitched=true;
        }

        void Hang(Vector3 at,float candela)
        {
            float ground=game.Map.Natural(at.Ground());
            lampSources.Add(new Lamp { House=-1, At=at, Ground=ground, Candela=candela, Reach=Laws.LampReach(candela,at.y-ground) });
        }

        void Shine(int house,Vector3 opening,Vector3 outward,Vector2 half,float on,float asleep,float clear=Gone)
        {
            var at=opening-Behind*outward;
            float ground=game.Map.Natural(opening.Ground());
            at.y=ground+Hung;
            lampSources.Add(new Lamp { House=house, At=at, Ground=ground, Candela=Pane*Bulb, Reach=Behind+Gone,
                Glass=Behind*outward.Ground(), Rise=opening.y-at.y, Half=half, On=on, Asleep=asleep,
                Stop=clear<Gone ? Behind+clear+.05f : 2*(Behind+Gone) });
        }

        // A house's own evening, from where it stands: 10 bits for the hour its people go to bed, and for either floor 2 for
        // the room with the lamp and 7 for when it is switched on and whether the curtains are drawn. RoomLight in
        // Glazing.shader reads the same bits.
        static uint Evening(Building b)
        {
            float seed=Mathf.Repeat(Vector2.Dot(b.Data.Center,new Vector2(.239f,.387f)),1);
            uint bits=(uint)(1024*seed);
            for (int storey=0;storey<2;storey++)
            {
                uint room=(uint)(4*Mathf.Repeat(7.31f*seed+.618034f*storey,1)), luck=(uint)(128*Mathf.Repeat(5.77f*seed+.618034f*storey,1));
                bits|=(room|luck<<2)<<(10+9*storey);
            }
            return bits;
        }

        // The first is switched on at sunset, the last at 33 lux.
        static float SwitchedOn(float luck) => 800*Mathf.Pow(.041f,Mathf.Repeat(2*luck,1));

        // Somebody is at home and awake, it is dark enough and nobody has frightened them.
        static bool LampOn(Building b,bool upper)
        {
            if (!b.LitWindows || b.Hushed) return false;
            uint evening=Evening(b);
            float asleep=((evening&1023)+.5f)/1024, luck=((evening>>(upper ? 21 : 12)&127)+.5f)/128;
            return Landscape.Lux<=SwitchedOn(luck) && asleep<Shader.GetGlobalFloat("_Awake");
        }

        static void Light(Building b)
        {
            uint lamps=b.Hushed ? 0 : Lamps|Evening(b);
            b.Distant?.Lights(lamps,b.Data.Tower);
            if (b.Glass is MeshRenderer panes) panes.SetShaderUserValue(lamps);
            if (b.UpperGlass is MeshRenderer upstairs) upstairs.SetShaderUserValue(lamps);
            if (b.Data.Tower && b.TornRoof.Count==0 && b.Roof is MeshRenderer flats) flats.SetShaderUserValue(lamps);
        }

        // Where the player sees shots fly or land and shells burst, people put out the light, and one house after another dares to light it
        // again. Both numbers are set by eye: 40 metres, and two minutes to two and a half.
        const float Fright=40;
        int hushTick;
        readonly List<Building> frightened=new();
        void Hush()
        {
            // Once a second is enough, and the light map is drawn again at most that often.
            int now=game.Ticks, since=hushTick;
            if (now-since<Production.TicksPerSecond) return;
            hushTick=now;
            if (Landscape.DaylightFactor==1) return;
            var shots=ShotPoses;
            for (int i=shots.Count-1;i>=0;i--)
            {
                var shot=shots[i];
                if (shot.Tick<since) continue;
                var from=shot.Muzzle.Ground();
                var to=shot.Impact.Ground();
                Frighten(to);
                if (shot.Seen) Frighten(from);
            }
            foreach (var shell in RevealEnemies ? game.AllShells : game.Shells)
            {
                if (!shell.Burst || shell.Explosion<=since || shell.Explosion>now) continue;
                Frighten(shell.Landing.Ground());
            }
            for (int i=frightened.Count-1;i>=0;i--)
            {
                var b=frightened[i];
                bool hushed=now<b.HushedUntil;
                if (!hushed) frightened.RemoveAt(i);
                if (hushed==b.Hushed) continue;
                b.Hushed=hushed;
                if (b.Data.City==null) buildings.Schedule(b);
                Light(b);
                if (b.Data.City!=null) city.Hush(b.Data.Id,hushed);
                Switch(b);
            }

            void Frighten(Vector2 at)
            {
                foreach (var b in buildings.Round(at,Fright))
                {
                    if ((b.Data.Center-at).sqrMagnitude>=Fright*Fright) continue;
                    if (now>=b.HushedUntil && !b.Hushed) frightened.Add(b);
                    b.HushedUntil=now+Production.TicksPerSecond*(120+b.Data.Id*7%31);
                }
            }
        }

        // The ground floor's windows with a lamp behind them and no curtain.
        // Light from upstairs would only reach the ground beyond those 5 m. Where a soldier looks out the sash is gone
        // from the mesh and the lamp is out.
        void Windows(Building b)
        {
            int first=lampSources.Count;
            if (b.Data.City==null) Curtainless(b);
            else if (city.Lamps(b.Data.Id) is { } own)
                foreach (var pane in own) Shine(b.Data.Id,pane.At,pane.Outward,pane.Half,SwitchedOn(pane.Luck),pane.Asleep,pane.Clear);
            windowsOf[b.Data.Id]=(first,lampSources.Count-first);
        }

        void Curtainless(Building b)
        {
            var frame=b.Glass.transform;
            uint evening=Evening(b), lit=evening>>10&3;
            float asleep=((evening&1023)+.5f)/1024, luck=((evening>>12&127)+.5f)/128;
            if (luck>=.5f) return; // drawn curtains
            foreach (var (at,outward,half) in Glazed(b))
            {
                bool side=outward.x!=0;
                uint room=(at.x>(side ? 0 : .45f) ? 1u : 0)+(at.z>(side ? .45f : 0) ? 2u : 0);
                if (at.y<3.2f && room==lit)
                    Shine(b.Data.Id,frame.TransformPoint(at),frame.TransformDirection(outward),half,SwitchedOn(luck),asleep);
            }
        }

        // The panes in a house's glass, joined to windows: the middle, the way out and half the width and height, in the
        // house's own frame. Houses of one model share them until a soldier opens a window.
        readonly Dictionary<Mesh,List<(Vector3 at,Vector3 outward,Vector2 half)>> glazed=new();
        readonly List<Vector2> paneSwatches=new();
        List<(Vector3 at,Vector3 outward,Vector2 half)> Glazed(Building b)
        {
            var mesh=b.GlassFilter.sharedMesh;
            if (glazed.TryGetValue(mesh,out var windows)) return windows;
            windows=new();
            if (mesh!=b.LowerPanes) glazed.Add(mesh,windows);
            if (!mesh.isReadable) return windows;
            // The glass swatch of either sheet of house paint (Art/district.py).
            var (columns,lines,column,line)=UsesBazaar(b.Data) ? (8,4,1,1) : (6,5,3,1);
            var found=new List<(bool side,bool far,Rect face,float depth)>();
            mesh.GetVertices(wallVertices);
            mesh.GetUVs(0,paneSwatches);
            mesh.GetTriangles(paneIndices,0);
            for (int i=0;i<paneIndices.Count;i+=3)
            {
                int j=paneIndices[i], k=paneIndices[i+1], l=paneIndices[i+2];
                var swatch=(paneSwatches[j]+paneSwatches[k]+paneSwatches[l])/3;
                if ((int)(swatch.x*columns)!=column || (int)((1-swatch.y)*lines)!=line) continue;
                Vector3 p=wallVertices[j], q=wallVertices[k], w=wallVertices[l], n=Vector3.Cross(q-p,w-p);
                bool side=Mathf.Abs(n.x)>Mathf.Abs(n.z);
                float depth=side ? p.x : p.z;
                // Skip the inner face, the edges and roof lights.
                if ((side ? n.x : n.z)*depth<=0 || Mathf.Abs(n.y)>.1f*n.magnitude) continue;
                Vector2 Flat(Vector3 v) => new(side ? v.z : v.x,v.y);
                Vector2 a=Flat(p), c=Flat(q), d=Flat(w), low=Vector2.Min(a,Vector2.Min(c,d)), high=Vector2.Max(a,Vector2.Max(c,d));
                // Panes a hand's breadth apart belong to one window.
                var near=Vector2.one*.12f;
                for (int m=found.Count-1;m>=0;m--)
                {
                    var (s,far,face,_)=found[m];
                    if (s!=side || far!=depth>0 || !new Rect(low-near,high-low+2*near).Overlaps(face)) continue;
                    low=Vector2.Min(low,face.min);
                    high=Vector2.Max(high,face.max);
                    found.RemoveAt(m);
                }
                found.Add((side,depth>0,new Rect(low,high-low),depth));
            }
            foreach (var (side,far,face,depth) in found)
            {
                if (Mathf.Min(face.width,face.height)<.2f) continue;
                var outward=(far ? 1 : -1)*(side ? Vector3.right : Vector3.forward);
                windows.Add((side ? new Vector3(depth,face.center.y,face.center.x) : new Vector3(face.center.x,face.center.y,depth),
                    outward,face.size*.5f));
            }
            return windows;
        }

        static ushort LampBits(int row) => (ushort)(row+1023);

        // Every cell of 4 m names the eight lamps that light its middle most. Between two rows of long houses up to eight reach one.
        void ShareLamps()
        {
            var rows=lampRows.GetPixelData<Vector4>(0);
            var cells=lampCells.GetPixelData<ushort>(0);
            cells.AsSpan().Clear();
            // A number that no half holds past 2048, so its bits are the number (LampsNear in ReflectedSky.hlsl).
            int columns=lampCells.width*4/LampSlots;
            if (lampSources.Count>=LampLimit) throw new System.InvalidOperationException($"{lampSources.Count} lamps are lit");
            for (int i=0;i<lampSources.Count;i++)
            {
                var lamp=lampSources[i];
                int row=i+1; // 0 is no lamp
                rows[4*row]=new Vector4(lamp.At.x,lamp.At.y,lamp.At.z,lamp.Candela);
                rows[4*row+1]=new Vector4(lamp.Glass.x,lamp.Glass.y,lamp.Ground,lamp.Reach*lamp.Reach);
                rows[4*row+2]=new Vector4(lamp.Rise,lamp.Half.x,lamp.Half.y,lamp.On);
                rows[4*row+3]=new Vector4(lamp.Asleep,lamp.Stop,0,0);
                var at=lamp.At.Ground();
                int x0=Mathf.Max(0,Mathf.FloorToInt((at.x-lamp.Reach)/LampCell)), x1=Mathf.Min(columns-1,Mathf.FloorToInt((at.x+lamp.Reach)/LampCell));
                int y0=Mathf.Max(0,Mathf.FloorToInt((at.y-lamp.Reach)/LampCell)), y1=Mathf.Min(lampCells.height-1,Mathf.FloorToInt((at.y+lamp.Reach)/LampCell));
                for (int y=y0;y<=y1;y++)
                    for (int x=x0;x<=x1;x++)
                    {
                        var middle=LampCell*new Vector2(x+.5f,y+.5f);
                        // A window lights nothing behind its wall.
                        if (Vector2.Dot(middle-at-lamp.Glass,lamp.Glass)<-.71f*LampCell*lamp.Glass.magnitude) continue;
                        int first=LampSlots*(y*columns+x), slot=first;
                        while (slot<first+LampSlots && cells[slot]!=0) ++slot;
                        if (slot==first+LampSlots)
                        {
                            slot=first;
                            for (int k=first+1;k<first+LampSlots;k++)
                                if (Lux(cells[k])<Lux(cells[slot])) slot=k;
                            if (Lux(cells[slot])>=Lux(LampBits(row))) continue;
                        }
                        cells[slot]=LampBits(row);

                        float Lux(ushort entry)
                        {
                            var other=lampSources[entry-LampBits(1)];
                            return Laws.LampLight(other.Candela,other.At.y-other.Ground,(middle-other.At.Ground()).sqrMagnitude);
                        }
                    }
            }
            foreach (var b in frightened) if (b.Hushed) Switch(b);
            lampRows.Apply(false,false);
            lampCells.Apply(false,false);
            Shader.SetGlobalTexture("_LampRows",lampRows);
            Shader.SetGlobalTexture("_LampCells",lampCells);
        }

        // Every lit window reaches the ground a metre and a half in front of it.
        void CheckLamps()
        {
            int windows=0;
            var cells=lampCells.GetPixelData<ushort>(0);
            for (int i=0;i<lampSources.Count;i++)
            {
                var lamp=lampSources[i];
                if (lamp.House<0) continue;
                ++windows;
                var at=lamp.At.Ground()+2*lamp.Glass;
                int cell=4*(int)(at.y/LampCell)*lampCells.width+LampSlots*(int)(at.x/LampCell);
                if (System.MemoryExtensions.IndexOf(cells.AsSpan().Slice(cell,LampSlots),LampBits(i+1))<0)
                    throw new System.InvalidOperationException($"The window at {at} of house {lamp.House} doesn't light the ground before it");
            }
            if (windows==0) throw new System.InvalidOperationException("No window lights the ground");
        }

        Project Begin(Assignment work)
        {
            var project = new Project();
            if (work.Line)
            {
                project.Legs=new List<WallLayout>();
                return project;
            }
            var house=work.Building;
            if (!work.Plan.Placeable || work.Hardening)
            {
                var repair=project.Body=new GameObject(work.Hardening ? "Roof works" : "Shoring").transform;
                repair.SetParent(root,false);
                repair.SetPositionAndRotation(house.Center.World(game.Map.Natural(house.Center)),Quaternion.Euler(0,house.Yaw,0));
                project.Main=SiteCourses.Assemble(kit,repair,null,house,upgrade:work.Hardening);
                return project;
            }
            var at=work.Conversion ? Footprint.ToWorld(new Vector2(0,-.72f),house.Doorway,house.Yaw) : work.Start;
            string model=work.Conversion ? work.Plan.Model+"Sign" : work.Plan.Model;
            var faction=game.Of(work.Side).Faction;
            var body=project.Body=Place(model,at,PaintSide(work.Side),work.Yaw,out var parts);
            if (work.Plan.Ring)
            {
                project.PostArcs=body.childCount;
                project.Main=SiteCourses.Station(kit,body,faction,animate:true);
            }
            else
            {
                if (work.Plan.Gun) Backfill(body,work.Plan);
                project.Main=SiteCourses.Assemble(kit,body,parts,faction:faction);
            }
            return project;
        }

        // Each course follows the amount of work completed.
        void Advance(Assignment work,Project project,float dt)
        {
            float progress=work.Progress;
            if (work.Line)
            {
                GrowWall(work,project,dt);
                return;
            }
            if (work.Plan.Ring && progress!=project.Shown)
            {
                int Arcs(float share) => Mathf.CeilToInt(project.PostArcs*Mathf.Clamp01(share*1.7f));
                int shown=Arcs(progress);
                // Initialise every arc once, then only visit those gaining or losing a course.
                int before=project.Shown<0 ? 0 : Arcs(project.Shown);
                int end=project.Shown<0 ? project.PostArcs : Mathf.Max(before,shown);
                for (int i=Mathf.Min(before,shown);i<end;i++)
                {
                    var part=project.Body.GetChild(i);
                    var arc=part.gameObject;
                    if (arc.activeSelf==(i<shown)) continue;
                    arc.SetActive(i<shown);
                    if (i<shown && project.Shown>=0) SeatCourse(part,.38f,dt);
                }
            }
            project.Shown=progress;
            float stage=work.Plan.Ring ? progress*StationReady : progress;
            if (project.Main.Show(stage,dt,this) is Vector3 local)
                CourseLanded(work,project.Body.TransformPoint(local),false);
        }

        // Ghost runs before the marks. Both read the same resolved segment verdicts.
        internal bool LegValid(int leg,bool valid) => valid || leg>0 && leg<=validSegments.Count && validSegments[leg-1];

        public void Ghost(Blueprint plan,Vector2 at,List<Vector2> path,float yaw,bool valid)
        {
            if (plan!=null) CampWork(plan,at,yaw,path,preview:true);
            validSegments.Clear();
            LineObstructions.Clear();
            if (!valid && plan is { Line:true } && path is { Count:>1 } && game.BuildError(plan.Type)==null &&
                game.InspectLine(plan.Type,path,validSegments,LineObstructions)==null)
                validSegments.Clear(); // An order-wide refusal still blocks the entire line.

            void PlacePreview(Preview preview,Vector3 position,Quaternion turn,bool activate,bool allowed)
            {
                var point=position.Ground();
                if (activate) preview.Body.gameObject.SetActive(true);
                // Only an outpost seats its children on the excavated surface.
                bool post=plan.Ring;
                var placement=(position,turn,post ? game.Map.Cuts.Count : 0);
                bool changed=activate || !preview.Placement.Equals(placement);
                if (changed)
                {
                    preview.Body.SetPositionAndRotation(position,turn);
                    if (post) SeatPost(preview.Body);
                }
                if (preview.Fill && (changed || preview.Valid!=allowed))
                {
                    Toggle(preview.Fill,allowed && preview.Earth.Build(game.Map,plan,preview.Body));
                }
                preview.Placement=placement;
                if (preview.Valid!=allowed)
                {
                    preview.Valid=allowed;
                    PlanTint(allowed);
                    foreach (var r in preview.Parts) r.SetPropertyBlock(ghostTint);
                    if (preview.Fill) preview.Fill.SetPropertyBlock(ghostTint);
                }
                Debug.Assert(!activate || preview.Body.position.Ground()==point &&
                    preview.Body.forward==turn*Vector3.forward && preview.Valid==allowed);
            }

            bool show=plan!=null && plan.Type!=Works.Trench;
            if (ghost != null && (!show || plan.Line || ghost.Model != plan.Model))
            {
                if (ghost.Model=="Helipad") bayGhost.Body.gameObject.SetActive(false);
                ghost.Body.gameObject.SetActive(false);
                ghost = null;
            }
            if (show && plan.Line && path is { Count:>1 })
            {
                DrawPlan(plan.Type,path,valid);
                return;
            }
            plannedLegs=0;
            if (!show || plan.Line) return;
            bool entering=ghost==null;
            if (entering && !ghosts.TryGetValue(plan.Model,out ghost))
            {
                ghost = Translucent(plan.Model);
                if (!plan.Ring)
                {
                    ghost.Earth=new Embankment();
                    var earth=PreviewMaterial(Trenches.Earth);
                    earth.SetTexture(WearMap,Texture2D.whiteTexture); // Its colour is in the mesh. The map's own picture would be laid over it.
                    ghost.Fill=AttachMesh(ghost.Body,ghost.Earth.Mesh,earth);
                    ghost.Fill.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                foreach (var r in ghost.Parts) if (Stage(r.name)) r.enabled = false;
                ghosts.Add(plan.Model,ghost);
            }
            // A refused drop into a trench has no foundation. Follow the visible
            // boards there. A legal rear connection still seats on the level bed.
            float height=game.Map.PadHeight(plan,at,yaw);
            if (!valid && !plan.Ring && game.Map.NearExcavation(at,1))
                height=Trenches.TryTread(at,out float top) ? top : FieldMarks.CutSurface(game.Map,at);
            var turn=Quaternion.Euler(0,yaw,0);
            PlacePreview(ghost,at.World(height),turn,entering,valid);
            if (plan.Pad)
            {
                bayGhost??=Translucent(Blueprint.PadBay.Model);
                var bay=Landing.Bay(at,yaw);
                PlacePreview(bayGhost,bay.World(game.Map.PadHeight(Blueprint.PadBay,bay,yaw)),turn,entering,valid);
            }
            Debug.Assert(ghost.Body.gameObject.activeSelf && ghost.Body.position.Ground()==at);
        }

        readonly Dictionary<Material,Material> previewMaterials=new();
        static readonly int previewTint=Shader.PropertyToID("_Tint"), previewValid=Shader.PropertyToID("_Valid");

        Material PreviewMaterial(Material source)
        {
            if (previewMaterials.TryGetValue(source,out var paint)) return paint;
            paint=new Material(Resources.Load<Shader>("Field/Preview"));
            paint.CopyMatchingPropertiesFromMaterial(source);
            paint.renderQueue=-1;
            paint.enableInstancing=false;
            Debug.Assert(paint.renderQueue<=(int)UnityEngine.Rendering.RenderQueue.GeometryLast &&
                (!source.HasProperty(WearMap) || paint.GetTexture(WearMap)==source.GetTexture(WearMap)));
            previewMaterials.Add(source,paint);
            return paint;
        }

        // Vehicle arrivals still use the fleet's translucent silhouette.
        void Tint(Preview preview,bool valid)
        {
            if (preview.Valid == valid) return;
            preview.Valid=valid;
            ghostTint.Clear();
            ghostTint.SetColor(WearColor,valid ? new Color(.32f,.99f,.72f,.51f) : new Color(1,.29f,.19f,.51f));
            ghostTint.SetTexture(WearMap,Texture2D.whiteTexture);
            ghostTint.SetTexture(WearNormal,Texture2D.normalTexture);
            foreach (var r in preview.Parts) r.SetPropertyBlock(ghostTint);
        }

        // Whatever isn't built yet has one look, in the colour of its outline.
        void PlanTint(bool valid)
        {
            Color tint=valid ? FieldHud.friendlyMark : new Color(1,.36f,.22f);
            tint.a=valid ? .5f : .64f;
            ghostTint.Clear();
            ghostTint.SetColor(previewTint,tint);
            ghostTint.SetFloat(previewValid,valid ? 1 : 0);
        }

        internal bool GhostBounds(out Bounds bounds)
        {
            bounds=default;
            if (ghost==null) return false;
            bounds=new Bounds(ghost.Body.position,Vector3.zero);
            foreach (var part in ghost.Parts)
                if (part.enabled) bounds.Encapsulate(part.bounds);
            if (ghost.Fill && ghost.Fill.enabled) bounds.Encapsulate(ghost.Fill.bounds);
            return true;
        }

        Preview Translucent(string model,bool scenery=true)
        {
            var t=Make(model,1,out var parts,scenery:scenery);
            float pitch=BatteryRig.TravelPitch(model);
            if (pitch!=0)
            {
                var cradle=t.Find(model+"_Cradle");
                foreach (var part in parts)
                    if (part.name.StartsWith(model+"_Emitter",System.StringComparison.Ordinal) ||
                        part.name.StartsWith(model+"_Tube",System.StringComparison.Ordinal) ||
                        part.name==model+"_Cradle_Detail") part.transform.SetParent(cradle,true);
                cradle.localRotation=Quaternion.Euler(pitch,0,0);
            }
            if (model=="Outpost")
            {
                var station=SiteCourses.Station(kit,t,game.Own.Faction);
                station.Show(StationReady);
                postPreview=station.Mesh;
                parts=t.GetComponentsInChildren<Renderer>();
            }
            foreach (var r in parts)
            {
                var slots = r.sharedMaterials;
                for (int i=0;i<slots.Length;i++)
                    slots[i]=scenery ? PreviewMaterial(slots[i] ? slots[i] : WorksPaint) : faded;
                r.sharedMaterials = slots;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return new Preview { Model=model, Body=t, Parts=parts };
        }

        // Both skin levels share these joints. Resolve them only on the first close view.
        internal static Vector3 GripPoint(Transform prop,Transform wrist) =>
            prop.InverseTransformPoint(wrist.TransformPoint(Vector3.up*.072f));

        // State belongs to the figure, not the shared animation assets. Keep the
        // original fall clock even when another injury changes Unable to Dead.
        internal struct Reaction
        {
            public bool Fallen, FaceDown, FromProne, Low, FatalHead, Dead, Carried, Asleep, Dressed;
            public Takes.Care Stage;
            public bool Pending;
            public int FallTick;
            public LostLimb Loss;
            public Laws.Wound Site;
            public float Age, Duration, Progress, Contact, Side, Surge, Guard, Brace, Breath, Twitch, Shock, Nod, Pull, Aid;
            public bool Knocked, HeadWound, Tended;
            public Vector3 Start, Away;
            public float Travel, Overrun, Lift, Spin, GuardSide;
            public bool Active => Fallen || Contact>0 || Guard>0 || Shock!=0 || Nod!=0;

            int aidTick;
            float aidFrom,aidTo;

            // Sample between ticks like the body. A stage reset is a new stroke, never a rewind.
            public void Treatment(float progress,Condition health,int tick,float fraction)
            {
                Stage=health==Condition.Injured && (Stage==Takes.Care.Finishing || progress<aidTo) ? Takes.Care.Finishing :
                    health==Condition.Unable && Site==Laws.Wound.Junction ? Takes.Care.Packing : Takes.Care.Dressing;
                if (tick!=aidTick || progress!=aidTo)
                {
                    int elapsed=tick-aidTick;
                    aidFrom=elapsed>0 && progress>aidTo ? progress-(progress-aidTo)/elapsed : progress;
                    aidTo=progress;
                    aidTick=tick;
                }
                Aid=Mathf.Lerp(aidFrom,aidTo,fraction);
            }

            public void Launch(Figure f,in Motion pose,bool prone)
            {
                var blast=pose.Blast;
                Start=f.DisplayPoint;
                // A fatal hit can use the full cleared lane. A survivor
                // settles at the point where aid or the next step begins.
                Travel=pose.Dead && blast.Travel>0 ? blast.Push : blast.Travel;
                Overrun=Travel-blast.Travel;
                float force=Mathf.Clamp01(blast.Push*(.98f+.09f*f.Person.Drive));
                // Keep a stopped body on its side of the obstacle. A survivor
                // needs time to make contact before the dive timer releases.
                Lift=Mathf.Min(Knocked ? 1.86f : 3.56f,force*(blast.Travel>0 ? 4.1f : 2.45f));
                Spin=(Side<0 ? -1 : 1)*force*(56+22*Mathf.Abs(Side));
                float drop=prone ? .06f : Low ? .46f : .78f;
                Duration=(Lift+Mathf.Sqrt(Lift*Lift+19.62f*drop))/9.81f;
            }

            public Vector3 Drift(float t) => Away*(Travel*t*(1.4f-.4f*t));
            public float Roll(float t) => Spin*(Envelope(t,.61f,.9f)-.16f*Envelope(t-.84f,.09f,.16f));
        }

        static float Envelope(float age,float peak,float end) =>
            Mathf.SmoothStep(0,1,age/peak)*(1-Mathf.SmoothStep(0,1,(age-peak)/(end-peak)));

        // Choose the landing once, even when only the overview mesh is visible.
        void ObserveFall(Figure f,in Motion pose,bool fallen,float dt,bool returning)
        {
            ref var h=ref f.Hit;
            if (!fallen)
            {
                // On release the prone clip puts the head at the other end of the mesh.
                if (returning && h.Fallen && !h.FaceDown && f.Distant.Level>KneeDepth && pose.Stance==Stance.Prone)
                    f.Bearing*=Quaternion.AngleAxis(180,Vector3.up);
                h.Fallen=false;
                h.Pending=false;
                if (pose.Health!=Condition.Injured || h.Contact!=0) return;
            }
            bool blast=pose.Blast.Push>0;
            if (!h.Fallen || h.Knocked && (blast ? pose.Blast.Tick!=h.FallTick : pose.InjuryTick>=h.FallTick))
            {
                if (fallen && !f.Placed && !returning) Heading(f,pose.Facing,dt,true);
                var push=Quaternion.Inverse(f.Bearing)*pose.ImpactDirection.normalized.World(0);
                h.Side=Mathf.Clamp(push.x*.85f+(f.Phase<.5f ? -.25f : .25f),-1,1);
                h.Surge=-push.z;
                if (!fallen) return;

                if (f.Placed) f.Act?.LeaveSights();
                bool prone=f.Placed && f.Act!=null ? f.Act.Lying : pose.Stance==Stance.Prone;
                h.Low=f.Placed && f.Act!=null ? f.Act.Depth>.19f : pose.Stance==Stance.Crouch;
                if (blast && !f.Placed && returning)
                {
                    prone=f.Distant.Level>.72f;
                    h.Low=f.Distant.Level>.19f;
                }
                h.FromProne=prone;
                h.Away=pose.ImpactDirection.normalized.World(0);
                h.FatalHead=pose.Dead && pose.HeadImpact;
                h.Loss=pose.Dead ? pose.LimbLoss : LostLimb.None;
                float momentum=f.Placed ? Mathf.Min(.8f,f.Speed*.23f) : 0;
                h.FaceDown=prone || h.Surge+(f.ClipName=="Drag" ? -momentum : momentum)>.58f;
                h.Duration=prone ? .24f : (h.FatalHead ? .405f : pose.Dead ? .46f : .53f)
                    * (h.Low ? .81f : 1)*(.96f+.08f*f.Phase);
                h.FallTick=blast ? pose.Blast.Tick : pose.InjuryTick<0 ? game.Ticks : pose.InjuryTick;
                h.Knocked=blast && pose.Diving;
                if (blast && (f.Placed || returning)) h.Launch(f,pose,prone);
                else h.Lift=h.Spin=h.Overrun=0;
                h.Asleep=false;
                h.Dressed=false;
                h.Age=h.Progress=0;
                h.Contact=prone ? 1 : 0;
                h.Fallen=true;
                h.Pending=true;
            }
            // Both clips put the head at the helper's hands, on opposite ends of the rig.
            if (pose.Pose==Duty.Evacuated)
                Heading(f,h.FaceDown ? pose.Facing : -pose.Facing,dt,true,returning);
        }

        void React(Figure f,in Motion pose,bool fallen,float phase,float dt)
        {
            ref var h=ref f.Hit;
            bool carried=pose.Pose==Duty.Evacuated;
            // Panning away and back during a pause must not advance a fall.
            // A genuinely new sighting has no pose history to interpolate.
            if (!f.Placed && fallen && !h.Pending && !carried && f.Fall.Observed &&
                (f.Point-pose.Position).sqrMagnitude<.01f &&
                (game.Ticks-h.FallTick+tickFraction)*Skirmish.Step-h.Age<.06f)
            {
                f.Placed=true;
                // Off screen his height came from the coarser ground. That hair must not solve his arms again.
                f.DisplayPoint=f.Act?.Goal ?? f.DisplayPoint;
            }
            h.Carried=carried;
            if (carried) h.Lift=h.Spin=h.Overrun=0;
            h.Dead=pose.Dead;
            h.Site=pose.WoundSite;
            h.Treatment(pose.Aid,pose.Health,game.Ticks,tickFraction);
            h.Pull=pose.BeingDragged ? pose.Pickup : 0;
            var cab=f.Fall.Surface;
            if (!carried) cab.Cab(default,default);
            else if (pose.Cab>=0 && !cab.InCab) FindDoor(cab,pose);
            bool injured=pose.Health==Condition.Injured && !fallen;
            float age=pose.InjuryTick<0 ? 10 : Mathf.Max(0,(game.Ticks-pose.InjuryTick+tickFraction)*Skirmish.Step);
            if (h.Pending || injured && h.GuardSide==0)
            {
                h.GuardSide=Mathf.Sign(pose.ImpactDirection==Vector2.zero ? f.Person.Bias : -h.Side);
                h.HeadWound=pose.HeadImpact;
            }
            else if (!injured && !fallen && h.Guard==0) h.GuardSide=0;
            h.Pending=false;
            if (!fallen) h.Contact=f.Placed ? Mathf.MoveTowards(h.Contact,0,dt/.74f) : 0;
            if (fallen)
            {
                float elapsed=(game.Ticks-h.FallTick+tickFraction)*Skirmish.Step;
                if (dt>0 || !f.Placed) h.Age=Mathf.Max(h.Age,Mathf.Max(elapsed,dt));
                h.Asleep|=carried || !f.Placed || h.Age>=FallDynamics.Sleep;
                h.Progress=h.Asleep ? 1 : Mathf.Clamp01(h.Age/h.Duration);
                h.Contact=Mathf.Max(h.Contact,Mathf.SmoothStep(0,1,h.Progress));
            }
            bool recent=!carried && (injured || fallen && h.Progress<1 && pose.InjuryTick==h.FallTick);
            h.Shock=recent ? Envelope(age,.065f,.29f)-.22f*Envelope(age-.13f,.13f,.33f) : 0;
            h.Nod=recent ? (pose.HeadImpact ? 16 : 6)*Envelope(age,.048f,.18f) : 0;
            h.Breath=h.Twitch=0;
            if (pose.Unconscious)
            {
                h.Guard=h.Brace=0;
                h.Tended=false;
                return;
            }
            float guard=GuardWound(pose) && !h.Tended ? 1 : 0;
            h.Guard=!f.Placed ? guard : Mathf.MoveTowards(h.Guard,guard,dt*(fallen ? 7 : 3.8f));
            // A prone patient can still support a little weight on one elbow.
            // Ease that support away on expiry without changing the base clip.
            float brace=fallen && !pose.Dead && !carried && !h.Tended ?
                h.Lift>0 ? Mathf.SmoothStep(0,1,(h.Progress-.84f)/.16f) : h.FromProne ? h.Progress : h.Contact : 0;
            h.Tended=false;
            h.Brace=f.Placed ? Mathf.MoveTowards(h.Brace,brace,dt*3) : brace;
            if (injured || fallen && !pose.Dead && !carried && h.Contact>.75f)
            {
                float cycle=phase*(.31f+.09f*f.Phase)+f.Phase;
                float strength=injured ? h.Guard : (h.Contact-.75f)*4;
                h.Breath=strength*Envelope(Mathf.Repeat(cycle,1),.33f,.94f);
                h.Twitch=strength*Envelope(Mathf.Repeat(cycle+f.Phase*3,3),.12f,.48f);
            }
        }

        // He lets his breath go from the top of his chest's swing to the bottom, most of it in the first half.
        void Breathes(Figure f)
        {
            float before=f.Action.Inhale, now=f.Act.BreathPhase;
            f.Action.Inhale=now;
            for (int i=0;i<FieldEffects.Puffs;i++)
            {
                float at=Mathf.PI*(.6f+.13f*i);
                if (!f.Hit.Dead && before<at && now>=at) effects.Breathes(f.Act.Bone(Takes.Head),f.Velocity,f.Action.Effort,game.Ticks+tickFraction,i);
            }
        }

        internal void SmokeBreaks(FieldEffects fx,Vector3 toward,float pixel)
        {
            foreach (var f in performing)
            {
                if (f.SmokeWeight<=0 || !f.Shown || !f.Body) continue;
                var head=f.Act.Bone(Takes.Head);
                fx.Cigarette(head.TransformPoint(new Vector3(0,.012f,-.108f)),f.Act.Palm(Takes.HandL),
                    f.Bearing*Vector3.back,toward,pixel,f.SmokeSeconds,f.SmokePull,f.SmokeWeight);
            }
        }

        void WritePoses()
        {
            // Snapshot the finished poses together. Everyone steps over the same bodies next frame, in either draw order.
            laid.Clear();
            Frame.Each(this,performing.Count,static (v,i) =>
            {
                var f=v.performing[i];
                if (!f.Body || !f.Shown || f.CarryHidden) return;
                f.Act.Write();
                if (f.Hit.Fallen && !f.Hit.Carried && !f.InTransfer && f.Act.At(Takes.Hips).y-f.DisplayPoint.y<.45f)
                    v.laid.Add(f.Act);
                f.Act.WriteKit(v);
                if (f.Tool.kind is Performer.Kit.Cord or Performer.Kit.PhoneWire) LayEnds(f);
                f.Tube?.Write(v,f,f.Hit.Fallen);
                bool held=v.HeldContact(f);
                if (f.Hit.Fallen || f.Hit.Contact>0)
                {
                    if (!held) v.BodyContact(f);
                    if (!f.Fall.Surface.InCab) f.Fall.Shade(f,v.effects,v.groundBlend*f.Opacity*(f.Hit.Fallen ? 1 : f.Hit.Contact)*Mathf.Clamp01(1-f.Transfer/.28f));
                }
                else v.ShadeSupport(f);
                if (!held) v.OnContact(f);
                v.Breathes(f);
            },performer);
        }

        internal void FinishPoses()
        {
            if (!posePending) return;
            posePending=false;
            long lateStart=pendingFrame ? Timings.Cpu : 0;
            if (pendingFrame) pendingFrame.Reached(Stretch.Engine);
            WritePoses();
            Frame.Part(this,static v => v.DrawLosses());
            var owner=pendingFrame;
            pendingFrame=null;
            bool current=owner && owner.View==this;
            if (current) Frame.Part(owner,static game => game.RenderDepartures());
            Frame.Part(this,static v => v.effects.DrawContacts(v.displayed,v.game.Ticks+v.tickFraction));
            Frame.Part(this,static v => v.Foley?.Flush());
            if (current) owner.FinishFrame(lateStart);
        }

        public void Dispose()
        {
            DisposeYards();
            if (posePass)
            {
                posePass.View=null;
                Object.Destroy(posePass);
            }
            buildings.Dispose();
            townShadows.Dispose();
            city?.Dispose();
            through.Dispose();
            construction.Dispose();
            Strike();
            if (winterClothes!=null)
                foreach (var cloth in winterClothes.Values) Object.Destroy(cloth);
            if (postPreview) Object.Destroy(postPreview);
            if (towCable) Object.Destroy(towCable);
            ClearEw();
            ClearTemporary();
            if (riverCourses) Object.Destroy(riverCourses);
            if (riverNoise) Object.Destroy(riverNoise);
            if (netCord.grip) Object.Destroy(netCord.grip);
            if (netCord.end) Object.Destroy(netCord.end);
            if (phoneCord.grip) Object.Destroy(phoneCord.grip);
            if (phoneCord.end) Object.Destroy(phoneCord.end);
            if (riverMesh) Object.Destroy(riverMesh);
            if (riverPaint) Object.Destroy(riverPaint);
            wires?.Clear();
            ClearPhone();
            ClearEquipment();
            wallKit?.Dispose();
            foreach (var roof in commandRoofs.Values) Object.Destroy(roof);
            decks.Dispose();
            foreach (var look in looks.Values)
            {
                look.Spill?.Dispose();
                look.Scars.Dispose();
            }
            wrecking?.Dispose();
            foreach (var loss in vehicleLosses.Values) loss.Dispose();
            foreach (var mesh in foundations.Values) Object.Destroy(mesh);
            foreach (var paint in previewMaterials.Values) Object.Destroy(paint);
            foreach (var veil in veils.Values) Object.Destroy(veil);
            foreach (var paint in thinned.Values) Object.Destroy(paint);
            foreach (var paint in owned.Values) Object.Destroy(paint);
            foreach (var paint in apartments) if (paint) Object.Destroy(paint);
            footing.Dispose();
            foreach (var piece in casualtyParts.Values) Object.Destroy(piece);
            foreach (var (near,far) in cabs.Values) { Object.Destroy(near); Object.Destroy(far); }
            ClearDoors();
            ClearDistrict();
            if (Shader.GetGlobalTexture("_LampCells")==lampCells)
                Shader.SetGlobalTexture("_LampCells",Texture2D.blackTexture);
            Object.Destroy(lampCells);
            Object.Destroy(lampRows);
            foreach (var mesh in buildings.LowWalls.Values) Object.Destroy(mesh);
            effects.Dispose();
            sight.Dispose();
            land.Dispose();
        }
    }
}
