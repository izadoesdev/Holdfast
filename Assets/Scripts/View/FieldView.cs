using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One callback for the whole field, after Legacy Animation has sampled the rigs.
    internal sealed class FieldPosePass : MonoBehaviour
    {
        internal FieldView View;
        void LateUpdate() => View?.FitFeet();
    }

    // The local scene uses direct sight. The command map and status panels
    // continue to use delivered reports, even when a contact leaves sight.
    public sealed partial class FieldView
    {
        readonly Transform root;
        readonly Skirmish game;
        readonly Landscape land;
        readonly GroundSight sight;
        readonly FieldEffects effects;
        internal FieldEffects Effects => effects;
        readonly Footing footing;
        internal int EffectSprites => effects.Sprites;
        internal void CheckGround()
        {
            land.CheckGround();
            CheckLampSpill();
        }
        internal int FractureMeshes
        {
            get
            {
                int count=0;
                foreach (var b in buildings) count+=b.Broken.Count;
                return count;
            }
        }
        // How hard this frame's blasts should jolt the view, 0 to 1.
        public float Jolt => effects.Jolt;
        // Wrecks burning now, for the crackle of their fires.
        public IReadOnlyList<Vector3> Burning => effects.Burning;
        FieldPosePass posePass;
        FieldGame pendingFrame;
        bool posePending;
        readonly List<Figure> grounded = new List<Figure>(32);
        readonly List<Figure> gesturing = new List<Figure>(32);
        readonly Dictionary<AnimationClip,Reach> reaches = new Dictionary<AnimationClip,Reach>();
        readonly List<Transform> joints = new List<Transform>(48);
        float groundBlend, contactBlend, gestureBlend;
        float tickFraction;
        internal void SetDetail(float range,float foliage,int particles)
        {
            land.DrawDistance=range;
            land.Foliage=foliage;
            effects.Particles=particles;
        }
        readonly Dictionary<string,GameObject> library = new Dictionary<string,GameObject>();
        readonly Dictionary<string,(Mesh near,Mesh far)> uniforms = new();
        readonly Material friendly, rival, neutral, distantPaint;
        readonly Dictionary<(Material,int),Material> painted = new Dictionary<(Material,int),Material>();
        readonly Mesh distantPerson,distantPack;
        Matrix4x4[] distantPoses = new Matrix4x4[256];
        int humanCount;
        readonly List<Figure[]> groups = new List<Figure[]>();
        readonly Dictionary<int,Figure> sightings = new Dictionary<int,Figure>();
        readonly List<Figure> activeContacts = new List<Figure>();
        readonly List<VisibleEnemy> visible = new List<VisibleEnemy>();
        readonly Dictionary<Assignment,Project> construction = new Dictionary<Assignment,Project>();
        readonly List<Assignment> finished = new List<Assignment>();
        readonly Dictionary<SupplyRun,Figure> freight = new Dictionary<SupplyRun,Figure>();
        Figure inbound;
        readonly Figure[] rivalDeliveries=new Figure[4];
        internal bool RivalDeliveryShown => rivalDeliveries[MatchRules.IndexOf(game.Foe.Side)]?.Shown==true;
        readonly List<Building> buildings = new List<Building>();
        // All instances of one house model share the same inspection meshes.
        readonly Dictionary<Mesh,Mesh> lowWalls = new();
        readonly MaterialPropertyBlock exposedRoom = new();
        readonly MaterialPropertyBlock[] apartments={new(),new(),new(),new()};
        readonly List<Transform> lines = new List<Transform>();
        readonly Material faded;
        readonly MaterialPropertyBlock fade = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock ghostTint = new MaterialPropertyBlock();
        sealed class Preview
        {
            public string Model;
            public Transform Body;
            public Renderer Fill;
            public Renderer[] Parts;
            public bool? Valid;
            public bool Locked;
            public float Settle, Fade;
            public Color From, Paint;
            public (Vector3 at,Quaternion turn,float stretch,int cuts) Placement;
        }
        readonly Dictionary<string,Preview> ghosts = new Dictionary<string,Preview>();
        readonly Dictionary<string,List<Preview>> ghostLines=new();
        List<Preview> ghostLine;
        Preview ghost;
        readonly List<bool> validSegments=new(64);
        internal readonly List<(int leg,Vector2 point)> LineObstructions=new(64);
        Mesh postPreview;
        int activePieces;
        readonly List<List<Transform>> fences=new();
        int removedFences;

        // Levels of detail by zoom. Close-up meshes (<Model>_Detail, and the fine
        // soldier skin) sit on their own layers and the lens draws a layer only
        // inside its range, so zoomed out the field costs what the base meshes cost.
        const int DetailLayer = 8, NearLayer = 9, FarLayer = 10, RunningLayer = 11;
        const float DetailSize = 32, PersonSize = 24, OverviewSize = 45, ReturnMargin = .5f;
        readonly ZoomLevels levels=new();
        Vector3 detailForward => levels.DetailForward;

        internal sealed class ZoomLevels
        {
            (Camera lens,bool air,bool survey) view;
            Vector3 position,forward;
            float tick,size,heldSize;
            public bool Detail => heldSize<DetailSize;
            public Vector3 DetailForward => Detail ? forward : Vector3.zero;

            // Fine poses fade to zero before either skin can take over.
            // Use the real size so reversing the zoom never changes a held pose.
            public float FineBlend(float range) => Mathf.InverseLerp(PersonSize-ReturnMargin,PersonSize-range,size);

            // Exchange whole squads over the last metre before overview.
            // Their order stays fixed through pans, replacements and replays.
            public bool Overview(int group) => OverviewAt(MotionPhase(group));
            public bool OverviewAt(float phase) => OverviewSize-heldSize<=phase;

            public void Apply(Camera camera,float now,bool air,bool survey)
            {
                var next=(camera,air,survey);
                var lens=camera.transform;
                var at=lens.position;
                var direction=lens.forward;
                float radius=camera.orthographicSize;
                // The same lens can jump across the map or cut to a replay shot.
                bool continuous=view==next && now>=tick && (position-at).sqrMagnitude<radius*radius &&
                    Vector3.Dot(forward,direction)>.9f && Mathf.Abs(size-radius)<radius*.25f;
                view=next;
                tick=now;
                position=at;
                forward=direction;
                size=radius;

                // One held size gives every cutoff the same return margin.
                // Zooming out crosses the original thresholds immediately.
                heldSize=continuous ? Mathf.Clamp(heldSize,size,size+ReturnMargin) : size;
                int previous=camera.cullingMask;
                int mask=previous & ~(1<<DetailLayer | 1<<NearLayer | 1<<FarLayer | 1<<RunningLayer);
                mask |= 1<<(Detail ? DetailLayer : RunningLayer);
                mask |= 1<<(heldSize<PersonSize ? NearLayer : FarLayer);
                if (previous!=mask) camera.cullingMask=mask;
            }
        }

        // Each job owns its temporary geometry. Compound sites have two builds
        // under the same footprint; laid line sections can stay on completion.
        sealed class Project
        {
            public Transform Body;
            public ConstructionKit.Build Main;
            public List<Transform> Segments;
            public int HandedOver, PostArcs, LastPass;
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
                if (Segments!=null)
                    foreach (var segment in Segments) Remove(segment);
            }
        }

        // One enterable building: its shell, roof, sandbags, timber and damage
        // are separate meshes from the same Blender model, switched by state. A
        // farmhouse or mill repeats them for its upper storey (`_Upper_` parts), which
        // is cut away while the player looks at the ground floor. Rooms (partitions,
        // stairs, furniture) come in three furnishings; each building keeps one, and
        // draws it only with the roof lifted or the camera close.
        sealed partial class Building
        {
            public Structure Data;
            public bool OpenNest;
            public Transform Body, Ruin;
            public TowerFall Falling;
            public ConstructionKit.Build Station;
            public EntryDoor Entry;
            public Renderer RoofStairs;
            public readonly List<Renderer> Shells = new List<Renderer>();
            public Renderer Shell, ShellDamaged, Roof, RoofDamaged, Sandbags, Bunker, Rubble, Glass, Rooms;
            public Renderer Whole, Ground, UpperShell, UpperDamaged, UpperSandbags, UpperBunker, UpperGlass, UpperDetail, Loft;
            public MeshFilter GlassFilter, UpperGlassFilter;
            MeshFilter rubbleFilter;
            public MeshFilter RubbleFilter => rubbleFilter??=Rubble.GetComponent<MeshFilter>();
            public Bounds RoomBounds;
            public WindowSky Sky;
            public int LightVersion=-1, LightSurvey;
            public CutFloor LowerFloor, UpperFloor;
            public readonly List<(Renderer part, Material paint)> Storey = new List<(Renderer,Material)>();
            public Material Paint;
            public float Open, Cut;
            public bool Inspecting, Lowered, LitWindows;
            public int ViewLevel, FloorLock=-1;
            public readonly List<(Renderer part,MeshFilter filter,Mesh original,Mesh low,bool upper)> Sections=new();
            public readonly List<Renderer> Trim=new();
            public bool Faded, Near;
            public int Shown = -1, Upstairs, Downstairs, OnRoof;
            public Renderer StandingRoof => !Data.RoofRemains ? null :
                Data.Damaged && RoofDamaged ? RoofDamaged : Roof;
            public Renderer StandingLower => Data.Damaged && ShellDamaged ? ShellDamaged : Data.TwoStorey ? Ground : Whole;
            public Renderer StandingUpper => Data.Damaged && UpperDamaged ? UpperDamaged : UpperShell;
            const int FractureSteps=32;
            public int Fracture;
            public WallSurface LowerWall,UpperWall;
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

            public void Inspect(bool active)
            {
                bool lower=active && (!Data.TwoStorey || Cut>.5f);
                if (active==Inspecting && Lowered==lower) return;
                Inspecting=active;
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
            public void Settle(bool detailed,ConstructionKit kit,Battlefield map)
            {
                if (Data.Collapsed) LowerWall=UpperWall=null;
                int level=Data.Collapsed ? 0 : Mathf.FloorToInt((1-Data.Integrity)*FractureSteps);
                if (level==Fracture && (level==0 || damageStage==Data.Stage)) return;
                // At map scale use the authored stages. Repair and collapse
                // still release any close-up copies while the camera is away.
                if (!detailed && level>0 || !Structure.Enterable(Data.Model)) return;

                long t=Timings.Now;
                Fracture=level;
                if (level==0) Clear();
                else
                {
                    var hit=BreakAtWall(Data,out var outward);
                    if (damageStage!=Data.Stage && Rubble)
                    {
                        var filter=RubbleFilter;
                        if (!Broken.TryGetValue(filter,out var spill))
                        {
                            spill=(filter.sharedMesh,new Mesh { name="Fallen masonry" },null,null);
                            Broken.Add(filter,spill);
                            filter.sharedMesh=spill.copy;
                        }
                        kit.Spill(spill.copy,spill.original,Body,Data,hit,outward,map);
                    }
                    damageStage=Data.Stage;
                    if (!Data.CanAdapt) Bend(Whole,hit);
                    else if (!Data.HasTerrace)
                    {
                        if (!Data.Tower) Bend(StandingRoof,hit);
                        if (Data.Damaged) Bend(Data.TwoStorey ? UpperDamaged : ShellDamaged,hit);
                    }
                }
                Timings.Lap(Timings.Part.Fracturing,t);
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
                float head=Data.CanAdapt ? Data.Floor+(Data.TwoStorey ? Structure.Upstairs : 0)+Data.DoorHeight : .18f;
                float reach=Mathf.Max(Data.Half.x,Data.Half.y);
                float progress=(float)Fracture/FractureSteps;
                for (int i=0;i<part.source.Length;i++)
                {
                    var v=transform.MultiplyPoint3x4(part.source[i]);
                    if (v.y<=head) { part.buffer[i]=part.source[i]; continue; }
                    float x=v.x-hit.x,z=v.z-hit.y;
                    float dist=Mathf.Sqrt(x*x+z*z)/reach;
                    float fall=Mathf.SmoothStep(0,1,progress-dist*.62f+.07f*Mathf.Sin(3*x+4*z));
                    float drop=(v.y-head)*fall;
                    v.y-=drop;
                    v.x+=drop*.12f*Mathf.Sin(z);
                    v.z+=drop*.11f*Mathf.Cos(x);
                    part.buffer[i]=inverse.MultiplyPoint3x4(v);
                }
                part.copy.vertices=part.buffer;
                part.copy.RecalculateBounds();
                if (renderer==StandingLower || renderer==StandingUpper) ++WallRevision;
            }

            public void Clear()
            {
                ClearFractures();
                LowerWall=UpperWall=null;
                foreach (var pair in Broken)
                {
                    if (pair.Key && pair.Key.sharedMesh==pair.Value.copy) pair.Key.sharedMesh=pair.Value.original;
                    Object.Destroy(pair.Value.copy);
                }
                Broken.Clear();
                damageStage=0;
            }
        }

        sealed class WallSurface
        {
            Mesh source;
            Matrix4x4 world;
            int revision;
            readonly List<Vector3> vertices=new();

            public List<Vector3> Points(Mesh mesh,Matrix4x4 matrix,int shape)
            {
                if (source==mesh && revision==shape && world.Equals(matrix)) return vertices;
                mesh.GetVertices(vertices);
                for (int i=0;i<vertices.Count;i++) vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
                source=mesh;
                world=matrix;
                revision=shape;
                return vertices;
            }
        }

        sealed class Figure
        {
            public Transform Body;
            public VehicleRig Vehicle;
            public WearPart[] Panels;
            public Animation Animation;
            public AnimationState Clip, Low, High, Lift;
            public PoseBlend Blend;
            public UpperBody Upper;
            public int ActionUntil;
            public bool UnseenShot, Releasing;
            public Vector2 ActionFacing, RifleFacing;
            public float ReachWeight, Pulse, Kick, Flat, Depth;
            public float SmokeSeconds, SmokePull, SmokeWeight;
            public Reaction Hit;
            public FallDynamics Fall;
            public LiveContact Contact;
            public ActionBeat Action;
            public Carriage MotionDetail;
            public bool RaisedPort => WindowBlend && PortLift>.001f;
            public bool Gesturing => ReachWeight>0 || RaisedPort || TuckWeight>0 || Hit.Active || MotionDetail.Detail>0 || Helping || Carry!=null;
            public Individual Person;
            public Footwork Feet;
            public DistantMotion Distant;
            public bool Shouldered, Helping, CarryHidden;
            public AnimationState Carry;
            public Evacuation Load;
            public float Transfer;
            public bool InTransfer => Shouldered || Transfer>0;
            public Vector3? CarryMarker => InTransfer && Placed && !CarryHidden ? Load.Marker(this) : null;
            public Vector3 Marker => CarryMarker ?? DisplayPoint;
            public string ClipName;
            public int ActiveIndex=-1, SampleCuts=-1;
            public Vector2 SamplePoint;
            public float SampleWeight, SampleNatural, SampleHeight;
            public bool OnBank => Contact.Detail>0 && LastRoom<0 && SampleWeight>.13f;
            public Quaternion GroundTilt;
            public float GroundHeight;
            public Quaternion Bearing = Quaternion.identity;
            public Renderer[] Renderers;
            public bool Shown;
            public Role ModelRole;
            public Vector3 OverviewMuzzle, OverviewHip, OverviewAxis;
            public (int Stamp,Vector3 Point)[] Departures;
            public int OverviewFrame=-1;
            // An enemy figure that is dead or down: no ring, and a body fades.
            public bool Down;
            public int? Died;
            public float Phase, Speed, LastPrint;
            public bool QuietSteps;
            public float Stature=1;
            public Leg Left, Right;
            public float VaultUntil, Peek;
            public int SeenAt, SeenPass;
            public bool Placed, WindowBlend;
            public float PosedPhase=float.NegativeInfinity;
            public bool Striding, Plant;
            public Quaternion Lean = Quaternion.identity;
            public string PendingPose;
            public float PoseSince, Pace;
            public float Rise, RiseVelocity, HoldUntil, Standing, PortLift, TuckWeight;
            public Vector3 MountSide,TuckNormal;
            public int LastRoom=-1, LastPost=-1;
            public float LastFloor, LastDeck, Missing, Opacity=1;
            public FieldWear Wear;
            public float Heat;
            public SnowPath Prints;
            public WoundTrace Wound;
            public Material[] Original;
            public Vector2 Point;
            public Vector2 RejoinOffset;
            public Vector3 DisplayPoint;
        }

        public FieldView(Skirmish game, Transform parent)
        {
            this.game = game;
            root = parent;
            friendly = Resources.Load<Material>("Field/Company");
            rival = Resources.Load<Material>("Field/Opposition");
            neutral = Resources.Load<Material>("Field/Unclaimed");
            var far=Resources.Load<GameObject>("Field/Models/DistantPerson");
            foreach (var part in far.GetComponentsInChildren<MeshFilter>())
                if (part.name.EndsWith("_Pack")) distantPack=part.sharedMesh;
                else distantPerson=part.sharedMesh;
            distantPaint=Team(far.GetComponentInChildren<MeshRenderer>().sharedMaterial,1);
            var district = new GameObject("Amber Vale").transform;
            district.SetParent(parent,false);
            game.Map.ViewedCraters=game.ObservedCraters;
            land = new Landscape(game.Map,district,friendly);
            sight = new GroundSight(game.Map);
            effects = new FieldEffects(game.Map,root,land);
            footing = new Footing(root,game.Map.Size);
            lamps=new Texture2D(game.Map.Width,game.Map.Height,TextureFormat.RG16,false,true);
            faded = Resources.Load<Material>("Field/Faded");
            exposedRoom.SetColor("_BaseColor",new Color(.48f,.43f,.39f,1));
            // The tower above each podium has its own render and brick finish.
            apartments[0].SetColor("_BaseColor",new Color(1.34f,1.23f,1.04f));
            apartments[1].SetColor("_BaseColor",new Color(.77f,.96f,1.18f));
            apartments[2].SetColor("_BaseColor",new Color(1.17f,.86f,.74f));
            apartments[3].SetColor("_BaseColor",new Color(.86f,1.06f,.97f));
        }

        internal Landscape.SurveyMeshes DetachSurvey() => new(land);

        internal IEnumerable<string> Build(Landscape.SurveyMeshes survey)
        {
            foreach (var step in land.Build(survey))
            {
                // Use existing loading frames to start the opening survey.
                if (!sight.Settled) sight.Update(game,-1,false,false,Time.unscaledDeltaTime);
                yield return step;
            }
            yield return "Raising buildings";
            foreach (var (model,at,yaw,side) in game.Map.FixedWorks)
                Finished(model,at,yaw,PaintSide(side));
            var clock=System.Diagnostics.Stopwatch.StartNew();
            foreach (var structure in game.Structures)
            {
                buildings.Add(Raise(structure));
                if (clock.ElapsedMilliseconds>=9)
                {
                    yield return "Raising buildings";
                    clock.Restart();
                }
            }
            contactScenery.Sync(game.Map);
            yield return "Preparing units";
            // Warm the active factions for the current roster. Replays bind retired
            // roles on demand through the same prefab and uniform caches.
            clock.Restart();
            foreach (var profile in Profile.Orders)
            {
                foreach (var force in game.Armies)
                {
                    if (!force.Offers(profile)) continue;
                    if (!profile.Human)
                    {
                        Chassis(profile.ModelFor(force.Faction));
                        if (Profile.Battery(profile.Family)) kit.Armament(profile);
                    }
                    else
                    {
                        foreach (var skin in Prefab(profile.ModelFor(force.Faction)).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                            Individual.Prepare(skin.sharedMesh);
                        if (!profile.SwapsUniform(force.Faction)) continue;
                        var outfit=Uniform(profile.SkinFor(force.Faction));
                        Individual.Prepare(outfit.near);
                        Individual.Prepare(outfit.far);
                    }
                }
                if (clock.ElapsedMilliseconds<9) continue;
                yield return "Preparing units";
                clock.Restart();
            }
            inbound=Create(Profile.Roster[(int)Role.Hauler],1,0);
            Show(inbound,false);
            inbound.Vehicle.Lift=new FreightLift(this,inbound.Vehicle,1);
            SyncGroups();
            posePass=root.gameObject.AddComponent<FieldPosePass>();
            posePass.View=this;
        }

        // Existing materials distinguish friend (+1), neutral (0) and enemy (-1).
        // In larger matches keep the enemy army in the negative material key.
        int PaintSide(int side) => side==0 || side==game.Viewer || game.Rules.TeamCount==2
            ? game.Relative(side) : -2-MatchRules.IndexOf(side);
        Faction PaintFaction(int side) => side<-1 ? game.Armies[-2-side].Faction :
            (side>0 ? game.Own : game.Foe).Faction;

        Transform Make(string name,int side) => Make(name,side,out _);

        // Built works are drawn squeezed across the ground to their compact
        // footprint (Blueprint.Scale); heights stay true to the soldiers.
        Transform Make(string name,int side,out Renderer[] parts,bool scenery=false)
        {
            var t = Model(name,side,out parts);
            if (scenery)
                foreach (var part in parts)
                    if (part is MeshRenderer mesh) mesh.SetShaderUserValue(Scenery);
            float k = Blueprint.ModelScale(name);
            if (k != 1) t.localScale = new Vector3(k,1,k);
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
                piece.localScale=new Vector3(1,.53f,.9f);
            }
            return post;
        }

        internal sealed partial class ConstructionKit
        {
            // One atlas mesh for both the build and the finished station.
            // The last four courses are store stacks, drawn down from the top.
            internal const float StationReady=.8f;
            // As with other finished structures the shell is public. Its service
            // colours follow reports, and only the owner can see the supply stacks.
            internal static (float progress,int paint) StationState(Site post,int viewer,bool revealEnemies,CommandPost desk)
            {
                if (post.Host.Collapsed) return (.18f,0);
                if (!ShowsSite(post,viewer,revealEnemies) ||
                    (post.Side==viewer || revealEnemies ? post.Lost : desk.OccupiedAt(post.Position)<0))
                    return (StationReady,0);
                if (post.Side!=viewer) return (StationReady,-1);
                int stacks=Mathf.Clamp(Mathf.CeilToInt(4f*post.Stock/Mathf.Max(1,post.Goal)),0,4);
                return (StationReady+stacks*.05f,1);
            }

            internal Build Station(Transform body,Faction faction=Faction.Frontier,bool animate=false)
            {
                const int ready=(int)(100*StationReady);
                bool rigid=faction==Faction.Union;
                var frame=rigid ? Tile.Alloy : Tile.Log;
                ResetParts();
                void Box(int step,Tile tile,float x,float y,float z,float w,float h,float d) =>
                    Block(step,tile,x,y,z,w,h,d,101);
                void Rail(int step,Tile tile,Vector3 a,Vector3 b,float h,float d) => Beam(step,tile,a,b,h,d,101);

                // Short timber skids sink into the island. Leave the front
                // centre of the deck clear where the trench steps meet it.
                for (int i=-1;i<=1;i++) Box(5,Tile.Log,i*1.05f,-.44f,0,.15f,1.12f,2.18f);
                for (int i=0;i<11;i++)
                    Box(8+i, i%3==1 ? Tile.Wood : Tile.Plank,0,.16f,(i-5)*.2f,2.68f,.08f,.192f);

                // A folding desk, chart and field set, with a tucked-in stool.
                for (int s=-1;s<=1;s+=2)
                {
                    Box(23,Tile.Wood,s*.78f,.53f,.59f,.08f,.68f,.49f);
                    for (int e=-1;e<=1;e+=2)
                        Box(30+e+s,frame,s*1.18f,1.11f,.35f+e*.62f,.085f,1.87f,.085f);
                    Box(35,rigid ? Tile.Steel : Tile.Wood,s*1.18f,2.04f,.35f,.09f,.09f,1.46f);
                }
                Box(24,Tile.Plank,0,.9f,.59f,1.82f,.08f,.61f);
                Block(25,Tile.Cream,new Vector3(.25f,.95f,.55f),new Vector3(.63f,.018f,.41f),Quaternion.Euler(0,-8,0),101);
                Box(26,Tile.Web,-.56f,1.08f,.65f,.4f,.28f,.31f);
                Box(26,Tile.Panel,-.56f,1.08f,.49f,.35f,.21f,.03f);
                Box(26,Tile.Steel,-.68f,1.48f,.73f,.018f,.58f,.018f);
                Box(27,Tile.Wood,-.19f,.4f,.02f,.29f,.4f,.26f);
                Box(27,Tile.Bag,-.19f,.63f,.02f,.39f,.09f,.34f);

                if (rigid)
                {
                    // Both roof halves and the fascia fit between the side rails.
                    const float panelWidth=1.34f;
                    for (int s=-1;s<=1;s+=2)
                    {
                        Box(37,Tile.Steel,0,2.09f,.35f+s*.62f,2.6f,.13f,.13f);
                        Box(43+s,Tile.Roof,s*panelWidth*.5f,2.22f,.35f,panelWidth,.13f,1.67f);
                        Box(51,Tile.Alloy,s*(panelWidth+.04f),2.18f,.35f,.08f,.24f,1.67f);
                    }
                    Bars(0,2.285f,-.485f,2*panelWidth,1.42f,55,101);
                    // A braced header across the two uprights instead of a flag.
                    for (int s=-1;s<=1;s+=2)
                    {
                        Box(62,Tile.Alloy,s*1.18f,2.99f,-.27f,.11f,1.68f,.11f);
                        Rail(68,Tile.Steel,new(s*1.18f,3.01f,-.27f),new(s*.58f,3.67f,-.27f),.105f,.1f);
                        Box(ready,Tile.Cream,s*.21f,3.72f,-.27f,.17f,.36f,.25f);
                    }
                    Box(74,Tile.Team,0,3.72f,-.27f,2.66f,.34f,.22f);
                }
                else
                {
                    // Narrow pitched fly, open on all sides. The centre ridge and
                    // two slightly different slopes give the canvas a hanging fold.
                    for (int e=-1;e<=1;e+=2)
                    for (int s=-1;s<=1;s+=2)
                        Rail(37,Tile.Wood,new(s*1.18f,2.05f,.35f+e*.62f),new(0,2.49f,.35f+e*.62f),.07f,.08f);
                    Box(39,Tile.Log,0,2.49f,.35f,.08f,.07f,1.65f);
                    for (int s=-1;s<=1;s+=2)
                    {
                        var fold=new Vector3(.62f*s,2.28f,.35f);
                        var edge=new Vector3(1.39f*s,2.05f,.35f);
                        Rail(43+s,Tile.Canvas,new(0,2.55f,.35f),fold,.055f,1.61f);
                        Rail(48+s,Tile.Canvas,fold,edge,.055f,1.61f);
                        Rail(51+s,Tile.Team,fold+Vector3.up*.035f,edge+Vector3.up*.035f,.024f,.26f);
                        Box(53,Tile.Tarp,edge.x,1.99f,.35f,.065f,.135f,1.62f);
                        Rail(55,Tile.Web,edge,new(s*1.81f,-.75f,.96f),.02f,.02f);
                    }
                    Box(56,Tile.Team,0,2.566f,.35f,.135f,.06f,1.63f);

                    Box(64,Tile.Steel,-1.21f,2.04f,-.78f,.065f,3.68f,.065f);
                    Box(72,Tile.Alloy,-1.21f,3.94f,-.78f,.11f,.12f,.11f);
                    Pennant(-1.21f,3.54f,-.78f,1,ready,101);
                }

                // Run the chests lengthwise between the landing and the mast.
                for (int i=0;i<4;i++)
                {
                    int step=ready+5*(i+1);
                    const float z=-.7f, strapWidth=.54f;
                    const float offset=Trenchworks.LandingHalfWidth+.04f+strapWidth*.5f;
                    float x=(i%2==0 ? 1 : -1)*offset, y=.36f+i/2*.34f;
                    Box(step,Tile.Crate,x,y,z,.5f,.31f,.69f);
                    Box(step,Tile.Web,x,y+.16f,z,.53f,.04f,.72f);
                    for (int s=-1;s<=1;s+=2)
                        Box(step,Tile.Hazard,x,y+.015f,z+s*.23f,strapWidth,.34f,.044f);
                }
                CacheSurfaces((Works.Outpost,faction,false),ready);
                return new Build(this,body,null,animate);
            }

            // The station and conversion signs use their final construction courses.
            readonly Dictionary<(Works,Faction,bool),Bounds[]> surfaces=new();

            void CacheSurfaces((Works,Faction,bool) key,int step)
            {
                if (surfaces.ContainsKey(key)) return;
                var boxes=new List<Bounds>();
                for (int i=0;i<courses.Count;i++)
                {
                    if (courses[i].on>step || courses[i].off<=step) continue;
                    int start=i*Vertices;
                    var box=new Bounds(points[start],Vector3.zero);
                    for (int j=1;j<Vertices;j++) box.Encapsulate(points[start+j]);
                    boxes.Add(box);
                }
                surfaces.Add(key,boxes.ToArray());
            }

            internal Bounds[] Surfaces(Site site,Faction faction)
            {
                bool sign=site.Host!=null && site.Type!=Works.Outpost;
                var key=(site.Type,faction,sign);
                if (surfaces.TryGetValue(key,out var boxes)) return boxes;
                ResetParts();
                Layout(sign ? site.Plan.Model+"Sign" : site.Plan.Model,faction);
                CacheSurfaces(key,Clad-1);
                return surfaces[key];
            }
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

        GameObject Prefab(string name)
        {
            if (!library.TryGetValue(name,out var model))
            {
                // A blueprint whose model hasn't been made yet borrows the construction frame.
                model = Resources.Load<GameObject>("Field/Models/"+name) ?? Resources.Load<GameObject>("Field/Models/Frame");
                library.Add(name,model);
            }
            return model;
        }

        Transform Model(string name,int side,out Renderer[] parts)
        {
            // Keep the same compound footprint for placement, construction and completed sites.
            if (name=="Outpost")
            {
                var post=Outpost(root,part=>Model(part,side,out _));
                parts=post.GetComponentsInChildren<Renderer>();
                return post;
            }
            var faction=PaintFaction(side);
            bool free=side!=0 && faction==Faction.FreeTowns;
            var model=side==0 ? name : Blueprint.ModelFor(name,faction);
            var t=Object.Instantiate(Prefab(model),root,false).transform;
            t.name=name;
            if (name=="Command" && side!=0 && !free) CoverCommand(t,faction);
            parts=t.GetComponentsInChildren<Renderer>();
            foreach (var renderer in parts)
            {
                // Window glass is close-up detail too: from afar a pane and the dark room behind look alike.
                var part=renderer.name;
                if (part.EndsWith("_Detail") || part.EndsWith("_Glass")) renderer.gameObject.layer = DetailLayer;
                else if (part.EndsWith("_Running_LOD1")) renderer.gameObject.layer = RunningLayer;
                else if (renderer is SkinnedMeshRenderer) renderer.gameObject.layer = part.EndsWith("_LOD1") ? FarLayer : NearLayer;
                if (side>0 && faction==Faction.Union) continue;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; ++i) slots[i] = Team(slots[i],side);
                renderer.sharedMaterials = slots;
            }
            return t;
        }

        // Model paint follows the faction even when the LAN viewer is on Thorn.
        // The generic field kit retains its friendly, opposing and neutral colours.
        Material Team(Material paint,int side)
        {
            if (!paint) return paint;
            if (paint == friendly) return side < 0 ? rival : side>0 ? friendly : neutral;
            if (!painted.TryGetValue((paint,side),out var result))
            {
                string suffix=side==0 ? "_Neutral" : PaintFaction(side) switch
                {
                    Faction.FreeTowns => "_Free",
                    Faction.Frontier => "_Rival",
                    Faction.China => "_China",
                    _ => null
                };
                result = suffix==null ? paint : Resources.Load<Material>("Field/Materials/"+paint.name+suffix);
                if (!result) result = paint;
                painted.Add((paint,side),result);
            }
            return result;
        }

        // The works and fleet share an atlas. FieldWear uses the low 30 bits.
        const uint Scenery=1u<<30;
        Transform Place(string name,Vector2 at,int side,float angle) => Place(name,at,side,angle,out _);

        Transform Place(string name,Vector2 at,int side,float angle,out Renderer[] parts)
        {
            var item = Make(name,side,out parts,scenery:true);
            item.SetPositionAndRotation(at.World(game.Map.Natural(at)),Quaternion.Euler(0,angle,0));
            if (name=="Outpost") SeatPost(item);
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

        // Swap the two weighted meshes before applying personal kit. Sharing
        // the animated rig also keeps the same pose when a unit changes LOD.
        (Mesh near,Mesh far) RivalUniform(Profile unit) => Uniform(unit.RivalModel);

        (Mesh near,Mesh far) Uniform(string name)
        {
            if (!uniforms.TryGetValue(name,out var pair))
                uniforms.Add(name,pair=LoadUniform(name));
            return pair;
        }

        internal static (Mesh near,Mesh far) LoadUniform(string name)
        {
            var prefab=Resources.Load<GameObject>("Field/Models/"+name);
            Mesh near=null,far=null;
            foreach (var skin in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skin.name.EndsWith("_LOD1")) far=skin.sharedMesh;
                else near=skin.sharedMesh;
            return (near,far);
        }

        static Figure Register(Profile unit,int key,PersonalKit kit)
        {
            var f=new Figure { ModelRole=unit.Family, Phase=MotionPhase(key) };
            if (unit.Human)
            {
                f.Departures=new (int,Vector3)[Shot.RetentionTicks+1];
                Dress(f,key,kit);
            }
            return f;
        }

        Figure Create(Profile unit,int side,int key,PersonalKit kit=default)
        {
            var f=Register(unit,key,kit);
            BindModel(f,unit,side);
            return f;
        }

        void BindModel(Figure f,Profile unit,int side)
        {
            var faction=PaintFaction(side);
            string model=unit.ModelFor(faction);
            var body=Make(model,side,out var parts);
            f.Body=body;
            f.Renderers=parts;
            f.Shown=true;
            if (unit.Human) f.Animation=body.GetComponentInChildren<Animation>();
            if (f.Animation)
            {
                if (unit.SwapsUniform(faction))
                {
                    var outfit=Uniform(unit.SkinFor(faction));
                    foreach (var part in parts)
                        if (part is SkinnedMeshRenderer skin)
                            skin.sharedMesh=part.gameObject.layer==FarLayer ? outfit.far : outfit.near;
                }
                f.Animation.playAutomatically = false;
                // Show already disables hidden and overview rigs. Renderer-based
                // sampling can run on camera visibility after the late pose pass,
                // overwriting the hands and feet or skipping intermediate frames.
                f.Animation.cullingType = AnimationCullingType.AlwaysAnimate;
                f.Animation.Stop();
                f.Blend=new PoseBlend();
                f.Fall=new FallDynamics();
                if (unit.Family==Role.Drone) EquipOperator(f,faction);
                // The field uses spatial AA and no motion blur. Keep one skinned vertex buffer.
                foreach (var part in f.Renderers)
                    if (part is SkinnedMeshRenderer rig) rig.skinnedMotionVectors=false;
                FitUniform(f,default);
            }
            else
            {
                var battery=Profile.Battery(unit.Family) ? new BatteryRig(body,unit,faction,kit,ref f.Renderers) : null;
                f.Vehicle = new VehicleRig(body,unit.Model,model,Chassis(model),side,battery);
                // The gun and its donor chassis have different renderer lists.
                f.Panels = Panels(battery==null ? model : unit.Name,f);
            }
        }

        void BindMember(Figure f,Group group,int slot,int livery)
        {
            BindModel(f,group.Stats.Member(slot),group.Party<0 ? livery : 0);
            f.Body.name=$"{group.Call} {slot+1}";
        }

        internal void SyncGroups(int livery=1,bool displaying=false)
        {
            while (groups.Count < game.OwnGroups.Count)
            {
                Group g = game.OwnGroups[groups.Count];
                var figures = new Figure[g.Party >= 0 ? 3 : g.Stats.Members];
                groups.Add(figures);
                if (g.Stats.Human) humanCount+=figures.Length;
                for (int i=0; i<figures.Length; ++i)
                {
                    int key=g.Stats.Human && g.HasReports ? g.Reports[i].Key : g.Id*13+i;
                    var f=figures[i]=Register(g.Stats.Member(i),key,g.HasReports ? g.Reports[i].Kit : default);
                    // The loading pass and explicit replay liveries build up front.
                    // Vehicles need their axle spacing even offscreen for snow and wear.
                    if (displaying && g.Stats.Human) continue;
                    BindMember(f,g,i,livery);
                    if (!displaying) Show(f,false);
                }
            }
            // Reserve on roster growth, not during the first overview frame.
            if (humanCount>distantPoses.Length) distantPoses=new Matrix4x4[Mathf.NextPowerOfTwo(humanCount)];
        }

        public Vector3 Anchor(Group g)
        {
            int leader=g.Ready ? g.LeaderSlot : 0;
            var pos = g.Party < 0 ? Member(g,leader) : g.Position.World(game.Map.Elevation(g.Position));
            return pos + Vector3.up*1.05f;
        }

        public Vector3 Member(Group group,int member) => groups[group.Id][member].Marker;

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
            Role.Tank => 4.5f, Role.IFV => 3.6f,
            Role.Mole => 3.9f, Role.Hauler => 4.3f,
            Role.Warden or Role.AFV or Role.Ambulance => 3.3f, _ => .67f
        };

        Building Raise(Structure data)
        {
            if (data.Model=="Outpost")
            {
                var post=new GameObject(data.Name).transform;
                post.SetParent(root,false);
                post.SetPositionAndRotation(data.Center.World(game.Map.Natural(data.Center)),Quaternion.Euler(0,data.Yaw,0));
                SeatPost(post);
                var station=kit.Station(post,game.Of(data.BuiltBy).Faction);
                int side=PaintSide(data.BuiltBy);
                station.Panels.sharedMaterial=Team(kit.Paint,side);
                return new Building { Data=data,Body=post,Station=station,Shown=side };
            }
            // The two search sites keep their unclaimed paint.
            var body = Place(data.Model,data.Center,data.Id < 2 ? 0 : 1,data.Yaw,out var parts);
            var b = new Building { Data = data, Body = body, OpenNest=data.Model=="MGNest" };
            if (data.HasFixedGun)
            {
                var plan=Blueprint.Of(data.Model=="MGNest" ? Works.MGNest : Works.Bunker);
                if (Backfill(body,plan) is Renderer fill)
                    b.Shells.Add(fill);
            }
            char furnishing = data.Plan!=null ? '0' : (char)('0'+(data.Id*7+data.Id/3)%3);
            // Pick a matched intact/damaged pair once. Alternate roofs never
            // enter the shell list, so cuts and collapse can't resurrect them.
            int style=data.Model is "Farm" or "Mill" or "Barn" ? (data.Id/2+2)%3 : -1;
            foreach (var r in parts)
            {
                string name = r.name;
                bool upper = name.Contains("_Upper");
                if (style>=0 && (name.EndsWith("_Roof") || name.EndsWith("_RoofDamaged") || name.EndsWith("_Facade")) &&
                    (name.Contains("_Style1_") ? 1 : name.Contains("_Style2_") ? 2 : 0)!=style)
                    r.gameObject.SetActive(false);
                else if (Stage(name)) r.enabled = false;
                else if (name.Contains("_Rooms"))
                {
                    r.enabled = false;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (name[name.Length-1] != furnishing) r.gameObject.SetActive(false);
                    else if (upper) b.Loft = r;
                    else b.Rooms = r;
                    if (upper) b.Storey.Add((r,r.sharedMaterial));
                }
                else if (upper)
                {
                    b.Storey.Add((r,r.sharedMaterial));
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
                else
                {
                    b.Shell = r;
                    b.Shells.Add(r);
                    if (name == data.Model) b.Whole = r;
                }
            }
            b.Paint = b.Shell ? b.Shell.sharedMaterial : friendly;
            b.GlassFilter=PrepareGlass(b.Glass);
            b.UpperGlassFilter=PrepareGlass(b.UpperGlass);
            if (data.CanAdapt)
            {
                DressDistrict(b);
                b.Entry=FitDoor(b);
                // The two-storey combined shell is only used with the roof on.
                PrepareCut(b,data.TwoStorey ? b.Ground : b.Whole,false);
                PrepareCut(b,b.ShellDamaged,false);
                if (data.Model!="Hangar") PrepareCut(b,b.Rooms,false,true);
                PrepareCut(b,b.UpperShell,true);
                PrepareCut(b,b.UpperDamaged,true);
                PrepareCut(b,b.Loft,true,true);
                foreach (var r in b.Shells)
                    if (r!=b.Whole) b.Trim.Add(r);
            }
            return b;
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
        internal float WallSupport(int id,Vector3 from,Vector3 to,out Vector3 at,out Vector3 normal)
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
            return WallClearance(id,at,normal);
        }

        readonly List<Vector3> wallVertices=new();
        // Bend changes positions only. Instances and their deformed copies
        // keep the original single-submesh triangle order from PrepareCut.
        readonly Dictionary<Mesh,int[]> wallTopology=new();
        readonly HashSet<(Vector2,Vector2)> wallEdges=new();

        // Project only exterior triangles into the impact plane. Opposing edges
        // cancel so a diagonal inside a plaster panel cannot split the mark.
        internal float WallClearance(int id,Vector3 at,Vector3 normal)
        {
            var b=buildings[id];
            var s=b.Data;
            if (s.Collapsed) return 0;
            // Check both shells at the seam. The deck height and the mesh
            // split need not coincide, particularly after deformation.
            var ground=b.StandingLower;
            var upper=b.StandingUpper;
            var right=Vector3.Cross(Vector3.up,normal);
            foreach (var (renderer,filter,original,_,upstairs) in b.Sections)
            {
                if (renderer!=ground && renderer!=upper) continue;
                var mesh=b.Broken.TryGetValue(filter,out var part) ? part.copy : original;
                var cache=upstairs ? (b.UpperWall??=new()) : (b.LowerWall??=new());
                var points=cache.Points(mesh,filter.transform.localToWorldMatrix,b.WallRevision);
                wallVertices.Clear();
                int onPlane=0;
                foreach (var point in points)
                {
                    var d=point-at;
                    // Retain the index and use z as the on-plane flag for every incident triangle.
                    if (Mathf.Abs(Vector3.Dot(d,normal))>.002f) wallVertices.Add(default);
                    else
                    {
                        wallVertices.Add(new Vector3(Vector3.Dot(d,right),d.y,1));
                        ++onPlane;
                    }
                }
                if (onPlane<3) continue;
                var wallIndices=wallTopology.TryGetValue(mesh,out var cut) ? cut : wallTopology[original];
                wallEdges.Clear();
                bool supported=false;
                for (int i=0;i<wallIndices.Length;i+=3)
                {
                    var p=wallVertices[wallIndices[i]];
                    var q=wallVertices[wallIndices[i+1]];
                    var r=wallVertices[wallIndices[i+2]];
                    if (p.z==0 || q.z==0 || r.z==0) continue;
                    float a=Cross(p,q), c=Cross(q,r), d=Cross(r,p);
                    if (Mathf.Abs(a+c+d)<1e-7f) continue;
                    supported|=(a>=0 && c>=0 && d>=0) || (a<=0 && c<=0 && d<=0);
                    Edge(p,q); Edge(q,r); Edge(r,p);
                }
                if (!supported) continue;
                float nearest=float.MaxValue;
                foreach (var (p,q) in wallEdges)
                {
                    var line=q-p;
                    float t=Mathf.Clamp01(-Vector2.Dot(p,line)/line.sqrMagnitude);
                    nearest=Mathf.Min(nearest,(p+line*t).sqrMagnitude);
                }
                return Mathf.Max(0,Mathf.Sqrt(nearest)-.002f);
            }
            return 0;

            static float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;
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
            int shape=b.Data.Collapsed ? -1 : b.WallRevision+(b.Data.Damaged ? 1 : 0);
            return (shape,b.Inspecting || b.Cut>.02f);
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
            if (!lowWalls.TryGetValue(mesh,out var low))
            {
                var local=b.Body.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                low=CutInterior(mesh,local,b.Data.Model,upper,room,shell);
                low.UploadMeshData(true);
                lowWalls.Add(mesh,low);
            }
            b.Sections.Add((renderer,filter,mesh,low,upper));
        }

        const float CutSill=.58f;
        internal static Mesh CutInterior(Mesh mesh,Matrix4x4 local,string model,bool upper,bool room,int[] shell=null)
        {
            float top=Structure.FloorFor(model)+(upper ? Structure.Upstairs : 0)+(room ? 1.05f : CutSill);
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
            low.vertices=vertices;
            low.SetTriangles(kept,0,count,0);
            return low;
        }

        static void Toggle(Renderer r,bool on)
        {
            if (r && r.enabled != on) r.enabled = on;
        }

        // Drop the authored upper structure onto the failing podium. Only
        // the view moves. The simulation has already evacuated the building.
        sealed class TowerFall
        {
            readonly float start;
            readonly Vector3 pivot, offset, axis;
            readonly Quaternion rotation;
            public TowerFall(Building b,float now)
            {
                start=now;
                var s=b.Data;
                pivot=s.Center.World(s.Foundation+s.Plan.top);
                var toward=(s.LastStrike?.Ground() ?? s.BreakOrigin)-s.Center;
                axis=Vector3.Cross(Vector3.up,toward.sqrMagnitude>.01f ? toward.normalized.World(0) : b.Body.forward);
                offset=b.RoofDamaged.transform.position-pivot;
                rotation=b.RoofDamaged.transform.rotation;
            }

            public void Draw(Building b,float now)
            {
                float seconds=Mathf.Max(0,(now-start)*Skirmish.Step);
                float drop=.5f*9.81f*seconds*seconds;
                // The two lower storeys fail in sequence under the descending floors.
                Toggle(b.ShellDamaged,drop<2.4f);
                Toggle(b.UpperDamaged,drop<b.Data.Plan.top-.6f);
                bool falling=drop<b.Data.Height+2;
                Toggle(b.RoofDamaged,falling);
                if (!falling) { b.Falling=null; return; }
                var tilt=Quaternion.AngleAxis(5*Mathf.Clamp01(drop/b.Data.Height),axis);
                b.RoofDamaged.transform.SetPositionAndRotation(
                    pivot+tilt*offset-Vector3.up*drop,tilt*rotation);
            }
        }

        Transform PlaceRuin(Building b)
        {
            var s=b.Data;
            if (s.Tower && b.Rubble) return TowerRuin(b);
            if ((s.Plan?.lot ?? s.Model)!="Hangar" || !b.Rubble)
            {
                var ruin=Place("Ruin",s.Center,1,s.Yaw);
                if (!Structure.Enterable(s.Model)) ruin.localScale=new Vector3(1,.5f,1)*Mathf.Clamp(s.Radius/3.2f,.4f,1);
                return ruin;
            }

            // The hall's rubble renderer already follows its footing. Share one settled mesh per shell.
            var filter=b.RubbleFilter;
            var key=(filter.sharedMesh,0);
            if (!districtMeshes.TryGetValue(key,out var mesh))
            {
                var h=s.Half;
                var wall=WallFinish(s);
                var random=new System.Random(61);
                float Range(float a,float z) => Mathf.Lerp(a,z,(float)random.NextDouble());
                kit.StartDistrict();
                kit.Box(Finish.Crete,0,-.2f,0,2*h.x,.8f,2*h.y);
                // Three broken courses above the slab reach the 1.1 m cover in ShotPath.Trace.
                for (int x=-1;x<=1;x+=2)
                for (int z=-1;z<=1;z+=2)
                {
                    float width=h.x*Range(.26f,.94f), depth=(h.y-.36f)*Range(.26f,.94f);
                    int courses=x==z ? 3 : x<0 ? 1 : 2;
                    for (int row=0;row<courses;row++)
                    {
                        float y=.35f+.3f*row;
                        if (width>.3f) kit.Box(wall,x*(h.x-width*.5f),y,z*(h.y-.18f),width,.3f,.36f);
                        if (depth>.3f) kit.Box(wall,x*(h.x-.18f),y,z*(h.y-.36f-depth*.5f),.36f,.3f,depth);
                        width-=Range(.42f,1.6f);
                        depth-=Range(.42f,1.6f);
                    }
                }
                for (int i=0;i<12*h.x*h.y;i++)
                {
                    bool beam=i%15==0;
                    float w=beam ? Range(1.6f,3.6f) : Range(.2f,1.02f);
                    var tile=beam ? (i%2==0 ? Finish.Plank : Finish.Bark) :
                        w<.47f ? Finish.Clay : i%3==0 ? wall : Finish.Crete;
                    float height=beam ? .17f : w*Range(.2f,.59f), d=beam ? .2f : w*Range(.49f,1.05f);
                    float margin=.5f*Mathf.Sqrt(w*w+height*height+d*d);
                    kit.Box(tile,Range(margin-h.x,h.x-margin),beam ? .2f+w*.09f : .2f+height*.3f,
                        Range(margin-h.y,h.y-margin),w,height,d,Quaternion.Euler(Range(-25,25),Range(0,360),beam ? 10 : Range(-22,22)));
                }
                mesh=kit.EndDistrict("Fallen hall");
                districtMeshes.Add(key,mesh);
            }
            filter.sharedMesh=mesh;
            b.Rubble.enabled=true;
            return b.Rubble.transform;
        }

        // Physical state is public: anyone can see sandbags or a broken roof.
        // Roofs fade for the buildings the player is looking into.
        void Buildings(Camera camera,float dt,HashSet<int> open,bool survey,bool near)
        {
            const int Cleared=int.MinValue;
            bool daylightReady=false;
            long t = Timings.Now;
            while (buildings.Count < game.Structures.Count) buildings.Add(Raise(game.Structures[buildings.Count]));
            Timings.Lap(Timings.Part.Raising,t);
            for (int i=0;i<buildings.Count;i++)
            {
                var b=buildings[i];
                var s = b.Data;
                if (s.Cleared)
                {
                    if (b.Shown==Cleared) continue;
                    b.Shown=Cleared;
                    if (b.LitWindows) { b.LitWindows=false; lampsChanged=true; }
                    if (b.Body.gameObject.activeSelf) b.Body.gameObject.SetActive(false);
                    if (b.Ruin && b.Ruin.gameObject.activeSelf) b.Ruin.gameObject.SetActive(false);
                    continue;
                }
                if (b.OpenNest && s.Model=="Bunker")
                {
                    b.Clear();
                    b.Body.gameObject.SetActive(false);
                    Object.Destroy(b.Body.gameObject);
                    buildings[i]=b=Raise(s);
                }
                if (b.Station!=null)
                {
                    var (progress,paint)=ConstructionKit.StationState(s.Service,game.Viewer,RevealEnemies,game.OwnDesk);
                    if (paint<0) paint=PaintSide(s.Service.Side);
                    if (b.Shown!=paint)
                    {
                        b.Station.Panels.sharedMaterial=Team(kit.Paint,paint);
                        b.Shown=paint;
                    }
                    b.Station.Show(progress);
                    continue;
                }
                b.Settle(near,kit,game.Map);
                b.Fractures(this);
                int state = s.Collapsed ? 99 : s.Stage*10 + s.Fortification;
                bool changed=state!=b.Shown;
                if (changed)
                {
                    // Only a change in intact, unfortified glass changes the light
                    // map. The other fracture stages and camera cuts do not.
                    bool lit=b.Glass && !s.Damaged && s.Fortification==0;
                    if (lit!=b.LitWindows) lampsChanged=true;
                    b.LitWindows=lit;
                    b.Shown = state;
                    bool broken = s.Damaged && !s.Collapsed;
                    foreach (var shell in b.Shells) Toggle(shell,!s.Collapsed && !(broken && b.ShellDamaged));
                    Toggle(b.ShellDamaged,broken);
                    Toggle(b.Rubble,!s.Collapsed && s.Stage>=1);
                    Toggle(b.Sandbags,!s.Collapsed && s.Fortification >= 1);
                    Toggle(b.Bunker,!s.Collapsed && s.Fortification >= 2);
                    // Sandbagging a window takes its glass out.
                    Toggle(b.Glass,b.LitWindows);
                    if (s.Collapsed && !b.Ruin)
                    {
                        effects.Collapse(s,game.Ticks);
                        b.Ruin=PlaceRuin(b);
                        if (s.Tower && b.RoofDamaged && b.Open<.98f)
                        {
                            FadePart(b.RoofDamaged,b.Paint,0,apartments[s.Id%apartments.Length]);
                            b.Falling=new TowerFall(b,game.Ticks+tickFraction);
                        }
                    }
                }
                bool opened=!s.Collapsed && open.Contains(s.Id);
                if (!opened || b.FloorLock==2 && !s.RoofAccess) b.FloorLock=-1;
                b.ViewLevel=opened && s.TwoStorey ? FloorLevel(survey ? null : camera,b) : s.RoofAccess ? 2 : 1;
                bool lifted=opened && b.ViewLevel!=2;
                float goal=b.ViewLevel==0 ? 1 : 0;
                bool inspecting=lifted && near && s.CanAdapt;
                b.Upstairs=b.Downstairs=b.OnRoof=0;
                if (changed || b.Inspecting!=inspecting || b.Open!=(lifted ? 1 : 0) || b.Cut!=goal)
                {
                    var roof=b.StandingRoof;
                    b.Open = Mathf.MoveTowards(b.Open,lifted ? 1 : 0,dt*5.5f);
                    b.Cut = Mathf.MoveTowards(b.Cut,goal,dt*5.5f);
                    b.Inspect(inspecting);
                    Storeys(b,near);
                    Toggle(b.Roof,b.Roof == roof && b.Open < .98f);
                    Toggle(b.RoofDamaged,b.RoofDamaged == roof && b.Open < .98f);
                    if (roof) FadePart(roof,b.Paint,b.Open,s.Tower ? apartments[s.Id%apartments.Length] : null);
                }
                else if (near!=b.Near && !s.Collapsed && b.Open<=.01f)
                {
                    // A closed roof and its exterior don't change at the detail boundary.
                    if (near && b.LightVersion<0) Storeys(b,true);
                    else Interior(b,near,true);
                }
                b.Near=near;
                b.Falling?.Draw(b,game.Ticks+tickFraction);
                if (s.CanAdapt && !s.Collapsed && (near || b.Open>.01f))
                {
                    if (!daylightReady) { RoomDaylight(camera); daylightReady=true; }
                    LightRooms(b,camera);
                }
            }
        }

        void FadePart(Renderer part,Material paint,float amount,MaterialPropertyBlock tint=null)
        {
            bool fading=amount>.02f;
            var material=fading ? faded : paint;
            if (part.sharedMaterial!=material) part.sharedMaterial=material;
            if (fading)
            {
                var color=tint?.GetColor("_BaseColor") ?? Color.white;
                color.a=1-amount;
                fade.SetColor("_BaseColor",color);
                FadeMaps(fade,paint);
                part.SetPropertyBlock(fade);
            }
            else if (tint!=null || part.HasPropertyBlock()) part.SetPropertyBlock(tint);
        }

        static void Interior(Building b,bool inside,bool upper)
        {
            Toggle(b.Rooms,inside);
            if (b.Storey.Count==0) return;
            Toggle(b.Loft,upper && inside);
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
            if (b.Rooms) b.Rooms.SetPropertyBlock(broken ? exposedRoom : null);
            if (b.ShellDamaged && broken) b.ShellDamaged.SetPropertyBlock(exposedRoom);
            if (s.CanAdapt)
            {
                foreach (var trim in b.Trim) Toggle(trim,!b.Lowered && !s.Collapsed && !(broken && b.ShellDamaged));
                Toggle(b.Glass,!b.Lowered && b.LitWindows);
                Toggle(b.Sandbags,!b.Lowered && !s.Collapsed && s.Fortification>=1);
                Toggle(b.Bunker,!b.Lowered && !s.Collapsed && s.Fortification>=2);
            }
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
            foreach (var (part,paint) in b.Storey)
            {
                if (!part.enabled || !split && !b.Faded && part!=b.Loft && part!=b.RoofStairs && part!=b.UpperDamaged) continue;
                var tint=part==b.UpperDamaged || part==b.Loft && broken ? exposedRoom : null;
                FadePart(part,paint,b.Cut,tint);
            }
            b.Faded = split;
        }

        internal void SwitchFloor(Structure house)
        {
            if (house.Id>=buildings.Count) return;
            var b=buildings[house.Id];
            b.FloorLock=(b.ViewLevel+1)%(house.RoofAccess ? 3 : 2);
        }

        internal bool LookingDownstairs(Structure house) =>
            house.Id<buildings.Count && buildings[house.Id].ViewLevel==0;

        internal bool LookingAtRoof(Structure house) =>
            house.Id<buildings.Count && buildings[house.Id].ViewLevel==2;

        int FloorLevel(Camera camera,Building b)
        {
            if (b.FloorLock>=0) return b.FloorLock;
            var s = b.Data;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (camera && mouse != null)
            {
                var cursor = mouse.position.ReadValue();
                float best = 26*26, floor = game.Map.Natural(s.Center)+s.Floor;
                int hovered = -1;
                for (int i = 0; i < s.Holders.Length; ++i)
                {
                    if (!s.Available(i)) continue;
                    var at = camera.WorldToScreenPoint(s.Window(i).World(floor+s.Storey(i)+1.2f));
                    float d = ((Vector2)at-cursor).sqrMagnitude;
                    if (at.z > 0 && d < best) { best = d; hovered = i; }
                }
                if (hovered>=0) return s.Level(hovered);
            }
            if (s.RoofAccess && b.OnRoof>0) return 2;
            return b.Downstairs>=b.Upstairs ? 0 : 1;
        }

        // Upstairs people of a building whose upper storey is cut away are not drawn.
        bool CutAway(in Motion pose) => CutAway(pose.Building,pose.Storey);

        bool CutAway(int room,float storey)
        {
            if (storey<=1.2f || room<0 || room>=buildings.Count) return false;
            var b=buildings[room];
            return b.Cut>.5f || storey>Structure.Upstairs+1.2f && b.Open>.5f;
        }

        // In the orthographic field lens the viewport margins are constant for the whole pass.
        readonly struct FigureFrame
        {
            readonly Matrix4x4 eye;
            readonly float width,height;
            readonly Vector3 infantry;

            public FigureFrame(Camera camera)
            {
                eye=camera.worldToCameraMatrix;
                height=camera.orthographicSize;
                width=height*camera.aspect;
                infantry=Limits(width,height,1.8f);
            }

            // Heads, prone legs and booms can remain visible after the root leaves the close view.
            static Vector3 Limits(float width,float height,float extent) => new(
                width+Mathf.Max(.32f*width,extent),
                -height-Mathf.Max(.8f*height,extent),
                height+Mathf.Max(.5f*height,extent));

            public bool Contains(Vector3 at,Role role)
            {
                var limits=Profile.Roster[(int)role].Human ? infantry : Limits(width,height,
                    role==Role.Katyusha ? 8.6f : role==Role.Sokol ? 8 :
                    role is Role.Mole or Role.Branik ? 7.4f : 5.5f);
                float x=eye.m00*at.x+eye.m01*at.y+eye.m02*at.z+eye.m03;
                if (Mathf.Abs(x)>=limits.x) return false;
                float y=eye.m10*at.x+eye.m11*at.y+eye.m12*at.z+eye.m13;
                return y>limits.y && y<limits.z;
            }
        }

        static bool InFrame(Camera camera,Vector3 at,Role role) => new FigureFrame(camera).Contains(at,role);

        void Count(in Motion pose)
        {
            if (pose.Building < 0 || pose.Building >= buildings.Count) return;
            var b=buildings[pose.Building];
            b.Entry?.Pass(pose);
            b.OpenWindow(pose.Post,wallVertices,paneIndices);
            if (pose.Storey>Structure.Upstairs+1.2f) ++b.OnRoof;
            else if (pose.Storey>1.2f) ++b.Upstairs;
            else ++b.Downstairs;
        }

        public void Display(Camera camera,float dt,float phase,float fraction,Dictionary<int,Sighting> picture,HashSet<int> open,FieldGame owner=null)
        {
            tickFraction=fraction;
            AirFeed=owner!=null && owner.InAir;
            // Compensate for the moving light in broad steps. Repaint only
            // when a visible rig actually crosses a step or changes mode.
            thermalGain=AirFeed && owner.Infrared ?
                Mathf.Clamp(Mathf.Round(8/Mathf.Max(.4f,RenderSettings.sun.intensity)),2,18) : 0;
            footing.Begin();
            assistance.Clear();
            contactPatients.Clear();
            ++wearPass;
            wearWeather=(effects,phase);
            foreach (var f in gesturing) f.Upper.Restore();
            gesturing.Clear();
            foreach (var f in grounded)
            {
                f.Fall.Restore();
                f.Left.Restore();
                f.Right.Restore();
            }
            grounded.Clear();
            long t=Timings.Now;
            bool survey=AirFeed || owner?.Display?.SupplyOpen==true;
            levels.Apply(camera,game.Ticks+fraction,AirFeed,survey);
            groundBlend=levels.FineBlend(7);
            gestureBlend=Mathf.SmoothStep(0,1,levels.FineBlend(4));
            contactBlend=1-Mathf.SmoothStep(0,1,(camera.orthographicSize-9)/7);
            long observing=Timings.Now;
            sight.Update(game,owner?.Lan.LocalSeat ?? -1,AirFeed,RevealEnemies || owner?.AtTitle==true,Time.unscaledDeltaTime);
            Timings.Lap(Timings.Part.GroundSight,observing);
            land.Render(camera,phase,game.Ticks+fraction,game,owner?.Rig.Covered==true);
            t=Timings.Lap(Timings.Part.Ground,t);
            Buildings(camera,AirFeed ? 1 : Time.deltaTime,open,survey,levels.Detail);
            SyncGroups(displaying:true);
            Sites(camera,fraction,dt,phase);
            DrawEquipment();
            DrawBridge();
            DrawTemporary();
            DrawPhone();
            if (lampsChanged || stovesChanged) RefreshFixtures();
            t=Timings.Lap(Timings.Part.Buildings,t);
            Mortars(fraction);
            var frame=new FigureFrame(camera);
            bool prepared=false;
            int distantCount=0,packed=0;
            for (int id = 0; id < groups.Count; ++id)
            {
                Group g = game.OwnGroups[id];
                var team = groups[id];
                if (g.ReportedAt<0 || g.Safe)
                {
                    foreach (var member in team) Show(member,false);
                    continue;
                }
                bool human=g.Stats.Human;
                bool overview=human && levels.Overview(g.Id);
                var reports=g.Reports;
                for (int i=0; i<team.Length; ++i)
                {
                    var f = team[i];
                    var pose = game.FriendlyMotion(g,i,fraction);
                    if (pose.Aboard)
                    {
                        Show(f,false);
                        ResetPlacement(f);
                        f.DisplayPoint=Sample(f,pose.Position);
                        continue;
                    }
                    // A vacancy stays empty until the recruit's first report.
                    ref readonly var report=ref reports[i];
                    if (pose.Recovered || report.Recovered) { Show(f,false); continue; }
                    if (human && f.Person.Key!=report.Key) Outfit(f,report.Key,pose.Kit);
                    f.Wear.Observe(game.Map,report.Key,f.ModelRole,pose,game.Ticks,wearPass,f.Vehicle?.Track ?? 0,wearWeather);
                    Count(pose);
                    Vector3 coordinate=Sample(f,pose);
                    bool inFrame=frame.Contains(coordinate,g.Role) && !CutAway(pose);
                    // Keep the mesh that witnessed take-off until contact. A
                    // newly bound skeleton has no outgoing stride to launch.
                    bool distant=overview;
                    if (inFrame && pose.Blast.Push>0 && (game.Ticks-pose.Blast.Tick+fraction)*Skirmish.Step<FallDynamics.Sleep)
                    {
                        if (f.Placed) distant=false;
                        else if (f.Distant.Follows(wearPass,phase,dt,pose.Position)) distant=true;
                    }
                    // The overview mesh has no passenger joint. Keep both far skins through set-down.
                    bool draw=inFrame && (!distant || pose.Pose is Duty.Carrying or Duty.Evacuated ||
                        f.InTransfer || f.Carry!=null);
                    // As with contacts, prepare at most one unseen rig per pass.
                    // Anyone in view gets their full rig before this frame's pose.
                    if (f.Renderers==null && (draw || !prepared))
                    {
                        BindMember(f,g,i,1);
                        prepared=true;
                    }
                    if (human && (pose.InjuryTick>=0 || f.Wound.Active)) ObserveWound(f,pose,draw);
                    if (!draw)
                    {
                        if (inFrame)
                        {
                            // One buffer for all bodies. Pack wearers occupy the prefix
                            // so the bag draw can reuse the very same transforms.
                            int slot=distantCount++;
                            if (pose.Kit.Load!=FieldLoad.NoPack)
                            {
                                if (slot!=packed) distantPoses[slot]=distantPoses[packed];
                                slot=packed++;
                            }
                            distantPoses[slot]=DistantPose(f,pose,coordinate.y,phase,dt);
                            f.OverviewHip=distantPoses[slot].MultiplyPoint3x4(Vector3.up*.94f);
                            f.OverviewAxis=distantPoses[slot].MultiplyVector(Vector3.up*.71f);
                            MarkDistantMuzzle(f,distantPoses[slot]);
                        }
                        else f.DisplayPoint=coordinate;
                        Show(f,false);
                        f.Placed=false;
                        continue;
                    }
                    Show(f,true);
                    Animate(f,pose,coordinate.y,phase,dt,!pose.Dead && g.Pending && i==g.LeaderSlot,report.Key);
                    if (NeedsHelp(f,pose))
                    {
                        bool paired=game.FriendlyHelper(g,i,out int teamId,out int slot);
                        QueueRescue(f,paired ? groups[teamId][slot] : null);
                    }
                }
            }
            if (distantCount>0)
            {
                var batch=new RenderParams(distantPaint) { camera=camera, receiveShadows=false };
                Landscape.DrawInstances(batch,distantPerson,distantPoses,distantCount);
                Landscape.DrawInstances(batch,distantPack,distantPoses,packed);
            }
            t=Timings.Lap(Timings.Part.Figures,t);
            Contacts(frame,fraction,phase,dt,picture);
            DrawTow();
            DrawEw();
            MoveDoors(game.Ticks+fraction);
            footing.End();
            MatchRescues();
            Timings.Lap(Timings.Part.Contacts,t);
            // In the player the Animation component still has to sample the
            // bones. Standalone display probes have no such late pass.
            pendingFrame=owner;
            posePending=true;
            if (owner==null) RenderEffects(camera,phase,fraction,open);
        }

        internal void RenderEffects(Camera camera,float phase,float fraction,HashSet<int> open)
        {
            long start=Timings.Now;
            effects.Render(camera,phase,game,fraction,open,this);
            Timings.Lap(Timings.Part.Effects,start);
        }

        // Each laid mortar where its crew set it down, pointed along its lay:
        // the company's always, the enemy's while their crew is in sight. The
        // tube settles a few centimetres into the ground as each round leaves.
        readonly List<Transform>[] tubes={ new(), new(), new(), new() };
        readonly int[] usedTubes=new int[4];
        readonly HashSet<int> deployedCarriers=new();
        void Mortars(float fraction)
        {
            deployedCarriers.Clear();
            System.Array.Clear(usedTubes,0,usedTubes.Length);
            var emplacements=RevealEnemies ? game.AllEmplacements : game.Emplacements;
            for (int i=0;i<emplacements.Count;i++)
            {
                var e=emplacements[i];
                if (!e.Laid || AirFeed && e.Side!=game.Viewer) continue;
                deployedCarriers.Add(e.TubeCarrier);
                deployedCarriers.Add(e.PlateCarrier);
                int army=MatchRules.IndexOf(e.Side);
                var pool=tubes[army];
                int index=usedTubes[army]++;
                if (index==pool.Count) pool.Add(Make("MortarTube",PaintSide(e.Side)));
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
            foreach (var r in f.Renderers) r.forceRenderingOff = !on;
            if (!on && f.Animation) f.Placed=false;
            if (f.Animation) f.Animation.enabled = on;
        }

        static Quaternion Heading(Figure f,Vector2 forward,float dt,bool foot,bool returning=false)
        {
            bool continuous=f.Placed || returning;
            if (continuous && dt==0 || forward.sqrMagnitude < .001f) return f.Bearing;
            Quaternion goal = Quaternion.LookRotation(-forward.World(0));
            f.Bearing = continuous ? Quaternion.RotateTowards(f.Bearing,goal,dt*(foot ? 386 : 119)) : goal;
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
            f.Pulse=0;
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
            if (pose.Building>=0)
                return point.World(game.Map.SightBase(point,game.Structures[pose.Building])+pose.Lift+pose.Storey);
            return f==null ? point.World(game.Map.GroundHeight(point)) : Sample(f,point);
        }

        static bool PlaceAtPost(Figure f,in Motion pose,Structure building,bool fallen,bool continuous,
            float phase,float dt,ref Vector2 point)
        {
            bool window=building!=null && building.HasPort(pose.Post) && !fallen &&
                pose.Pose==Duty.Holding && !pose.Throwing && !pose.Diving;
            if (window)
            {
                // A first sighting can be paused. Ease in only on a visible approach.
                bool raised=!pose.Ducked && (pose.Exposed || pose.Aiming);
                if (!continuous || f.LastRoom!=pose.Building || f.LastPost!=pose.Post)
                {
                    f.Rise=!continuous && raised ? 1 : 0;
                    f.RiseVelocity=0;
                    f.HoldUntil=phase;
                }
                if (raised) f.HoldUntil=phase+.26f+f.Phase*.13f;
                else if (pose.Ducked) f.HoldUntil=phase;
                bool up=phase<f.HoldUntil;
                if (dt>0) f.Rise=Mathf.SmoothDamp(f.Rise,up?1:0,ref f.RiseVelocity,up?.19f:.24f,2.8f,Mathf.Min(dt,.05f));
                // KneelAim and Aim put the muzzle at 1.02 and 1.38 m at bind scale.
                float height=building.PortHeight(pose.Post);
                float standing=1.38f*f.Stature;
                f.Standing=Mathf.InverseLerp(1.02f*f.Stature,standing,height)*f.Rise;
                f.PortLift=Mathf.Max(0,height-standing)*f.Rise;
                f.MountSide=building.Model=="MGNest" && pose.Post==0 && f.ModelRole==Role.AntiArmor ?
                    Vector2.Perpendicular(building.Facing(0)).World(0) : default;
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
                f.Rise=f.RiseVelocity=f.PortLift=0;
            }
            f.LastRoom=pose.Building;
            f.LastPost=pose.Post;
            f.LastFloor=pose.Storey;
            f.LastDeck=pose.Lift;
            return window;
        }

        Figure FriendlyShooter(in Shot shot)
        {
            int id=shot.Shooter,slot=shot.Slot;
            return id>=0 && id<groups.Count && slot>=0 && slot<groups[id].Length ? groups[id][slot] : null;
        }

        int SeenLaunch(Figure f,int until,out Vector2 rifleFacing)
        {
            // The newest round owns the gesture. A launcher lowers sooner than a rifle.
            rifleFacing=default;
            var shots=ShotPoses;
            for (int i=shots.Count-1;i>=0;i--)
            {
                var shot=shots[i];
                if (shot.Tick<until-Person.FireGestureTicks) break;
                if (shot.Side==game.Viewer ? FriendlyShooter(shot)!=f :
                    f.ActiveIndex<0 || shot.Shooter!=f.Person.Key) continue;
                if (!ShowsLaunch(shot)) return -1;
                if (!shot.Travelling && shot.Tick==until-Person.FireGestureTicks)
                    rifleFacing=(shot.Impact-shot.Muzzle).Ground().normalized;
                return shot.Tick;
            }
            return -1;
        }

        void Animate(Figure f,in Motion pose,float height,float phase,float dt,bool signal,int key=-1)
        {
            var role=f.ModelRole;
            bool human=Profile.Roster[(int)role].Human;
            if (human)
            {
                var kit=pose.Kit;
                // All three carry rounds. Use the case pack while the tube and plate stand on the ground.
                if (role==Role.Mortar && deployedCarriers.Contains(f.Person.Key))
                    kit=new PersonalKit(kit.Load,kit.Issued,kit.Spent,crewPackGroup:2);
                if (!f.Person.Wearing(kit)) Dress(f,f.Person.Key,kit);
                SetHeat(f,pose);
                if (f.Wear.Dirty) Opacity(f,f.Opacity,true);
            }
            bool fallen=human && Fallen(pose);
            // A camera cut during a pause still shows the very same sample.
            // Restore the rig's point before window smoothing or vehicle ride.
            if (!f.Placed && !fallen && dt==0 && f.PosedPhase==phase && f.Point==pose.Position &&
                (!human || f.ClipName!=null))
            {
                f.Placed=true;
                f.DisplayPoint=f.Body.position;
            }
            if (fallen) f.RejoinOffset=Vector2.zero;
            var point=pose.Position;
            if (f.RejoinOffset!=Vector2.zero)
            {
                f.RejoinOffset=Vector2.MoveTowards(f.RejoinOffset,Vector2.zero,dt*6);
                if (pose.Indoors || !game.Map.Routes.OpenSegment(point,point+f.RejoinOffset,Travel.Foot))
                    f.RejoinOffset=Vector2.zero;
                point+=f.RejoinOffset;
                if (f.RejoinOffset!=Vector2.zero) height=Sample(f,pose,f.RejoinOffset).y;
            }
            bool returning=!f.Placed && f.Distant.Follows(wearPass,phase,dt,pose.Position);
            var forward=BodyFacing(pose);
            var building=pose.Building>=0 ? game.Structures[pose.Building] : null;
            // A new shot can overtake the throw's return blend between visible frames.
            bool returnShot=pose.Firing && pose.Post>=0 && f.Blend.HasClip("Throw");
            if (returnShot)
            {
                f.Rise=1;
                f.RiseVelocity=0;
                f.ActionUntil=0;
            }
            bool newAction=(pose.Firing || pose.Throwing) && f.ActionUntil!=pose.ActionUntil;
            bool newShot=human && newAction && pose.Firing;
            float shotAge=0;
            if (newShot)
            {
                int launch=SeenLaunch(f,pose.ActionUntil,out f.RifleFacing);
                bool needsWitness=f.ActiveIndex>=0 && !RevealEnemies;
                f.UnseenShot=needsWitness && launch<0;
                if (needsWitness && launch>=0) shotAge=(game.Ticks-launch)*Skirmish.Step;
            }
            // Commit through the flash, then return to tracking between rounds.
            if (!pose.Firing || pose.Ducked || pose.Indoors || fallen ||
                pose.Pose is Duty.Carrying or Duty.Assisting or Duty.Working) f.RifleFacing=default;
            bool rifle=f.RifleFacing.sqrMagnitude>.5f;
            f.Releasing=rifle && game.Ticks-(pose.ActionUntil-Person.FireGestureTicks)<Person.BurstInterval;
            if (newShot && dt==0 && !f.UnseenShot && (f.ActiveIndex>=0 || f.Releasing)) f.Placed=false;
            bool window=PlaceAtPost(f,pose,building,fallen,f.Placed || returning,phase,dt,ref point);
            if (human && pose.ActionUntil!=0 && pose.Pose is not (Duty.Carrying or Duty.Assisting))
            {
                // Body, head and both grips start to turn on the sighting.
                // Only the actual gesture adds an impulse to the pose.
                if (newAction)
                {
                    f.ActionUntil=pose.ActionUntil;
                    f.Pulse=pose.Firing && f.UnseenShot ? 0 : 1;
                    f.Kick=role==Role.AntiArmor && pose.Firing ? 5 : 3;
                }
                if (pose.Firing && f.UnseenShot) f.ActionFacing=forward;
                else if (f.Releasing) f.ActionFacing=f.RifleFacing;
                else if (pose.ActionFacing.sqrMagnitude>.5f) f.ActionFacing=pose.ActionFacing;
                else if (f.ReachWeight<=0 || !f.Placed) f.ActionFacing=forward;
                if (f.Releasing || pose.Throwing || pose.Speed<.22f)
                {
                    forward=f.ActionFacing;
                    // A new shot can overtake the overview turn. Keep the bearing on repeat views.
                    if (returning && newAction && pose.Firing && !pose.Indoors && f.ClipName!=null)
                        returning=false;
                }
            }
            if (human)
            {
                f.Helping=!fallen && pose.Helping;
                if (pose.Shouldered || f.InTransfer)
                    f.Load.Sample(f,pose,phase,dt,returning);
                var style=BearingStyle.For(role,f.Person,pose.Temper);
                ObserveFall(f,pose,fallen,dt,returning);
                React(f,role,pose,fallen,phase,dt);
                if (fallen) f.Feet=default;
                else f.Feet.Face(f,pose,forward,style,phase,dt,returning);
                Walk(f,pose,f.Bearing,phase,dt,signal,point,height,window,style,role,returning);
                if (returnShot) f.Blend.Finish();
                AdvanceStride(f,pose,dt);
                bool carrying=f.ClipName=="Carry";
                if (carrying) f.Carry=f.Clip;
                else if (f.Carry!=null && !f.Carry.enabled) f.Carry=null;
                if (fallen) f.Flat=f.Hit.Contact;
                float contact=Mathf.Max(f.Hit.Contact,f.Flat);
                bool changingLevel=LevelTake(f.ClipName);
                if (changingLevel)
                    contact=Mathf.Max(contact,f.Clip.weight*Mathf.SmoothStep(0,1,(f.Depth-.15f)/.41f));
                if (contact>0) FitGround(f,point,building==null,contact);
                // Fading hip shift or torso lean with zoom moves the passenger anchor on the chest.
                f.Feet.Balance(f,carrying ? 1 : groundBlend,dt);
                // Once both hands have the rifle, finish changing stance without dropping it mid-burst.
                bool lowering=changingLevel && !rifle;
                bool reach=!fallen && pose.Aiming && !pose.Ducked && f.ActionFacing.sqrMagnitude>.5f &&
                    pose.Pose is not (Duty.Carrying or Duty.Assisting) && !TaskPose(f.ClipName) && !lowering;
                float release=fallen ? 8 : 5;
                // Raise on a witnessed bearing while the feet are still turning.
                float attention=reach ? 1 : 0;
                // Brace both hands along the watch bearing before a target appears.
                if (window && pose.Exposed && !pose.Ducked && !pose.Aiming && !f.Blend.HasClip("Throw"))
                {
                    f.ActionFacing=forward;
                    attention=f.Rise;
                }
                f.ReachWeight=f.Helping || fallen || pose.Pose==Duty.Working || pose.Diving || lowering ? 0 :
                    f.Placed && !returnShot ? Mathf.MoveTowards(f.ReachWeight,attention,dt*(reach ? 5.6f-style.Load : release)) : attention;
                // Throw starts with the outgoing crouch still visible, even on pause.
                bool leavingLow=pose.Throwing && pose.Post>=0 && f.Low is { enabled:true };
                float rise=leavingLow ? 1-f.Low.weight : f.Rise;
                f.TuckWeight=(window || leavingLow) && building.CanAdapt && !building.IsRoof(pose.Post) && !pose.Firing ?
                    Mathf.SmoothStep(1,0,Mathf.InverseLerp(.66f,.96f,Mathf.Max(rise,f.ReachWeight))) : 0;
                if (f.TuckWeight>0) f.TuckNormal=building.Facing(pose.Post).World(0);
                // The detailed rig can sit out a burst in overview. Age only its previous impulse.
                float pulseTime=!f.Placed && !newAction && f.Pulse>0 ? Mathf.Max(dt,phase-f.PosedPhase) : Mathf.Max(dt,shotAge);
                f.Pulse=Mathf.MoveTowards(f.Pulse,0,pulseTime*(role==Role.AntiArmor ? 3.6f : 5));
                f.Contact.Sample(f,game.Map,contactBlend,building);
                // Keep the one over-the-shoulder gesture legible even after
                // ordinary close-up mannerisms fade with zoom.
                f.MotionDetail.Sample(f,pose,style,phase,dt,carrying || pose.WatchSeconds>0 ? 1 : gestureBlend);
                f.SmokeWeight=f.SmokeSeconds=f.SmokePull=0;
                if (pose.SmokeSeconds>0 && !signal && !fallen && !f.Hit.Active &&
                    f.ClipName=="Stand" && f.MotionDetail.Detail>0 && f.ReachWeight==0)
                {
                    f.SmokeSeconds=pose.SmokeSeconds;
                    float cycle=f.SmokeSeconds%6;
                    f.SmokePull=Mathf.SmoothStep(0,1,(cycle-.38f)/.92f)*Mathf.SmoothStep(1,0,(cycle-2.25f)/.86f);
                    float remaining=Section.SmokeDuration*Skirmish.Step-f.SmokeSeconds;
                    f.SmokeWeight=Mathf.SmoothStep(0,1,Mathf.Min(f.SmokeSeconds,remaining)*2)*f.MotionDetail.Detail;
                }
                f.Plant=!fallen && !pose.Diving &&
                    f.ClipName is "Stand" or "Signal" or "Aim" or "Walk" or "Run" or "Sprint" or "CrouchWalk" or
                        "Limp" or "Scramble" or "Carry" or "Drag" or "Help" or "KneelAim" or "Crouch" or "Build" or "Work" or "Dig" or
                        "Throw" or "Vault";
                QueuePose(f);
            }
            else
            {
                // Only this frame's drawable sample can move the mount. Wreck
                // memory and fading contacts must never follow a hidden crew.
                var gunner=f.Vehicle.Battery!=null && !pose.Dead ? game.People[key] : null;
                Drive(f,role,pose,phase,dt,gunner);
                DrawTracks(f.Vehicle);
            }
            f.Point=pose.Position;
            f.PosedPhase=phase;
            f.Placed=true;
        }

        // A held contact keeps the observed pose, but uses the current zoom
        // for the same late joint passes as a live figure.
        void QueuePose(Figure f)
        {
            if (f.Gesturing)
            {
                if (f.Upper is not { Referenced:true }) BindUpper(f);
                if (f.Upper.Valid) gesturing.Add(f);
            }
            bool plant=f.Plant && (groundBlend>0 || f.Feet.Turning);
            if (plant || f.Hit.Fallen || f.Hit.Contact>0 ||
                f.Contact.Detail>0 && f.Contact.Low || groundBlend>0 && (LevelTake(f.ClipName) || f.Flat>0 && f.Flat<1))
            {
                if (f.Left==null) BindJoints(f);
                if (f.Left.Valid && f.Right.Valid) grounded.Add(f);
            }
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

        // Each enemy figure on screen, where it is drawn and how faded, for the
        // marks that pick them out from the grass when the view is wide.
        internal void ShownContacts(List<(Vector3 at,float alpha)> into)
        {
            into.Clear();
            foreach (var f in activeContacts)
                if (f.Shown && f.Placed && !f.Down && !HeldContact(f)) into.Add((f.Marker,f.Opacity));
        }

        // Several Display passes can share a Unity frame, even while a lost contact is still drawn.
        bool CurrentPose(Figure f) => f.SeenAt==Time.frameCount && f.SeenPass==wearPass;

        // The rig is authoritative for presentation only. Never follow a
        // missing contact, even while its last known figure is fading out.
        internal Vector3 LaunchPoint(in Shot shot) => LaunchPoint(shot,ShotRig(shot),out _,sampleTip:false);

        // Freeze departure for flight and sound. The short-lived light still
        // belongs to the moving model, even while the first round is in flight.
        internal Vector3 LaunchPoint(in Shot shot,VehicleRig rig,out Vector3 tip,bool sampleTip=true)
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
            if (shot.Side==game.Viewer) f=FriendlyShooter(shot);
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
            if (vehicle?.HasLaunch(shot.Tick)==true) point=vehicle.LaunchAt(shot.Tick);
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
                if (room.Data.Model=="MGNest")
                {
                    var muzzle=f.ModelRole==Role.AntiArmor ? room.Data.PortOrigin(f.LastPost) : room.Data.NestMuzzle;
                    point=muzzle.World(room.Body.position.y+room.Data.PortHeight(f.LastPost));
                    return true;
                }
                if (room.Data.Model=="Bunker" && room.Data.HasPort(f.LastPost))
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
            local.y=Mathf.Min(local.y,rig.TailLight.y);
            normal=body.TransformDirection(normal);
            if (!shot.Anchored) at=body.TransformPoint(local)+normal*.035f;
        }

        // Bounds are authored in bind space. Resolve each moving joint before
        // the clone builds its turret or loader hierarchy.
        static (Bounds Box,int Joint)[] BindPlates(Transform body,string asset,int[] wheels)
        {
            var plates=new List<(Bounds,int)>(8+wheels.Length);
            string prefix=asset+"_Hit";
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
                    "Engine"=>body.Find(asset+"_Cab"),
                    _ when track=>body.Find(asset+"_TrackSpec"),
                    "Turret" or "Cab" or "Boom" or "Stick" or "Bucket"=>body.Find(asset+"_"+name),
                    _=>null
                };
                // TrackSpec stores dimensions until the rig makes it the running gear origin.
                if (joint && !track) box.center-=joint.localPosition;
                plates.Add((box,joint ? joint.GetSiblingIndex() : -1));
            }
            // A scar and a click must agree on the same wheel, including the gaps between axles.
            foreach (int index in wheels)
                plates.Add((body.GetChild(index).GetComponent<MeshFilter>().sharedMesh.bounds,index));
            return plates.ToArray();
        }

        // Prefer the first incoming face. A grazing hit on the broader
        // simulation hull may miss every plate, so keep its nearest edge.
        internal static Transform PlateContact(VehicleRig rig,Vector3 from,ref Vector3 at,ref Vector3 normal)
        {
            var travel=at-from;
            Ray Approach(Transform frame) => new(frame.InverseTransformPoint(from),frame.InverseTransformDirection(travel));
            var body=Approach(rig.Body);
            Transform part=null;
            float gap=float.PositiveInfinity, first=float.PositiveInfinity;
            foreach (var (box,frame) in rig.Plates)
            {
                if (frame==rig.Cargo && !frame.gameObject.activeSelf) continue;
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
                    var hit=ray.GetPoint(distance);
                    hit[axis]=face;
                    var point=Vector3.Max(min,Vector3.Min(hit,max));
                    float miss=(point-hit).sqrMagnitude;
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
            if (!InSight.Contains(key) || !sightings.TryGetValue(key,out var f) ||
                !f.Shown || f.Down || f.Opacity<=0 || f.CarryHidden) return false;
            body=f.Body;
            bounds=TargetBounds(f);
            return true;
        }

        static Bounds TargetBounds(Figure f)
        {
            if (f.Vehicle!=null) return f.Vehicle.Hull;
            float crouch=f.WindowBlend ? 1-f.Standing :
                (LevelTake(f.ClipName) ? f.Depth : Depth(f.ClipName))/KneeDepth;
            float height=Mathf.Lerp(Mathf.Lerp(1.8f,1.23f,crouch),.55f,f.Flat);
            // The rig faces -Z. A prone body extends further behind the hip.
            float front=Mathf.Lerp(.37f,Skirmish.ProneFront,f.Flat);
            float rear=Mathf.Lerp(.37f,Skirmish.ProneRear,f.Flat);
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

        static float VehicleDepth(VehicleRig rig,Ray ray,out Vector3 nearest)
        {
            float depth=float.PositiveInfinity,gap=float.PositiveInfinity;
            Vector3 near=default;
            void Face(Transform frame,Bounds box)
            {
                var local=LocalRay(ray,frame,out float scale);
                if (box.IntersectRay(local,out float hit)) depth=Mathf.Min(depth,hit/scale);
                if (depth<float.PositiveInfinity) return;
                var point=frame.TransformPoint(box.center);
                float d=GapSquared(ray,point);
                if (d<gap) { gap=d; near=point; }
            }
            void Part(Transform frame)
            {
                if (frame && frame.gameObject.activeSelf && frame.TryGetComponent<MeshFilter>(out var filter))
                    Face(frame,filter.sharedMesh.bounds);
            }
            foreach (var (box,frame) in rig.Plates)
            {
                if (frame==rig.Cargo && !frame.gameObject.activeSelf) continue;
                Face(frame,box);
            }
            Part(rig.Cradle);
            Part(rig.Emitter);
            if (rig.Battery!=null)
            {
                Part(rig.Battery.Yoke);
                Part(rig.Battery.Tube);
            }
            Part(rig.Canopy);
            Part(rig.Gate);
            Part(rig.LeftDoor);
            Part(rig.RightDoor);
            nearest=near;
            return depth;
        }

        // A capsule is a line of spheres. Find the first sphere face along
        // the ray, clamping its centre to the two joints for rounded ends.
        static float CapsuleDepth(Ray ray,Vector3 a,Vector3 b,float radius,out Vector3 closest)
        {
            var axis=b-a;
            var offset=a-ray.origin;
            var side=Vector3.Cross(offset,ray.direction);
            var span=Vector3.Cross(axis,ray.direction);
            float along=Vector3.Dot(axis,ray.direction);
            float t=along<0 ? 1 : 0;
            closest=t==0 ? a : b;
            if (span.sqrMagnitude>1e-8f)
            {
                float mid=-Vector3.Dot(side,span)/span.sqrMagnitude;
                closest=Vector3.Lerp(a,b,mid);
                float chord=radius*radius-(side+span*mid).sqrMagnitude;
                if (chord<0) return float.PositiveInfinity;
                t=Mathf.Clamp01(mid-along*Mathf.Sqrt(chord/(span.sqrMagnitude*axis.sqrMagnitude)));
            }
            float gap=radius*radius-(side+span*t).sqrMagnitude;
            return gap<0 ? float.PositiveInfinity : Vector3.Dot(offset,ray.direction)+along*t-Mathf.Sqrt(gap);
        }

        float FigureDepth(Figure f,Ray ray,out Vector3 nearest)
        {
            if (!f.Shown)
                return CapsuleDepth(ray,f.OverviewHip-f.OverviewAxis,f.OverviewHip+f.OverviewAxis,.21f*f.Stature,out nearest);
            if (f.Vehicle!=null) return VehicleDepth(f.Vehicle,ray,out nearest);
            nearest=f.DisplayPoint;
            if (f.Upper==null) BindJoints(f);
            if (!f.Upper.Valid || !f.Left.Valid || !f.Right.Valid) return float.PositiveInfinity;
            var bones=f.Upper.Bones;
            float depth=float.PositiveInfinity,gap=float.PositiveInfinity;
            Vector3 near=default;
            void Segment(Vector3 a,Vector3 b,float radius)
            {
                depth=Mathf.Min(depth,CapsuleDepth(ray,a,b,radius*f.Stature,out var point));
                if (depth<float.PositiveInfinity) return;
                float d=GapSquared(ray,point);
                if (d<gap) { gap=d; near=point; }
            }
            void Side(Leg leg,int arm)
            {
                Segment(leg.hip.position,leg.knee.position,.115f);
                Segment(leg.knee.position,leg.boot.position,.093f);
                if (leg.toe) Segment(leg.boot.position,leg.toe.position,.09f);
                Segment(bones[arm].position,bones[arm+1].position,.09f);
                Segment(bones[arm+1].position,Palm(bones,arm),.077f);
            }
            Segment(bones[0].parent.position,bones[1].position,.215f);
            Segment(bones[5].position,bones[9].position,.12f);
            Segment(bones[2].position,bones[3].TransformPoint(Vector3.up*.135f),.145f);
            if (f.Person.Load!=FieldLoad.NoPack)
                Segment(bones[1].position,bones[1].TransformPoint(Vector3.forward*.21f),.175f);
            Side(f.Left,5);
            Side(f.Right,9);
            if (InfantryMuzzle(f,out var muzzle)) Segment(bones[^1].position,muzzle,.046f);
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
                if (b.Inspecting) top+=CutSill+(b.Lowered ? 0 : Structure.Upstairs);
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
                    bool station=s.Type==Works.Outpost;
                    if (station ? s.Host.Collapsed : !bodies[j] || !ShowsSite(s)) continue;
                    if (GapSquared(ray,s.Position.World(map.Natural(s.Position)))>14*14) continue;
                    if (s.Host==null)
                    {
                        bool lost=ruined.Contains(s);
                        var shape=map.ReportedService(s,owner.Faction,lost);
                        var surface=new ShotPath { Time=1 };
                        if (surface.Trace(shape,ray.origin,end) && surface.Time*limit<depth)
                        {
                            depth=surface.Time*limit;
                            house=null;
                            site=owner==game.Own && !lost ? s : null;
                        }
                        continue;
                    }
                    if (ruined.Contains(s)) continue;
                    var body=station ? buildings[s.Host.Id].Body : bodies[j];
                    var local=LocalRay(ray,body,out float scale);
                    foreach (var box in kit.Surfaces(s,owner.Faction))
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
                    if (!s.Collapsed && (s.Model=="Ruin" && s.Contains(end.Ground()) ||
                        s.Model is ("MGNest" or "Outpost") && (s.Center-end.Ground()).sqrMagnitude<=s.Half.x*s.Half.x))
                    { house=s; break; }
            return (house,site,depth);
        }

        bool Displayed(Figure f) => !f.CarryHidden && f.Opacity>0 &&
            (f.Shown && f.Placed || f.Distant.NextPass==wearPass+1);

        static Vector3 BodyCenter(Figure f) =>
            f.Shown ? f.Body.TransformPoint(TargetBounds(f).center) : f.OverviewHip;

        internal (Group group,int member,int? enemy,Structure house,Site site,Structure cutaway) Pick(FieldGame play,Vector2 screen,
            bool actors=true,bool assist=true)
        {
            var lens=play.Rig.Lens;
            if (!lens.pixelRect.Contains(screen)) return default;
            var ray=lens.ScreenPointToRay(screen);
            var ground=play.Rig.Intersect(screen);
            // Stop just above the surface already found by the camera. Only
            // an intervening solid should suppress assistance on open ground.
            var end=ground.World(game.Map.Elevation(ground))-ray.direction*.005f;
            var (house,site,depth)=SceneryAt(ray,end);
            if (!actors) return (null,-1,null,house,site,null);
            float pixel=play.Display.Scale*play.Rig.Span/lens.pixelHeight;
            float groundDepth=Vector3.Dot(end-ray.origin,ray.direction);
            float bestGap=float.PositiveInfinity;
            Vector2 snap=default;
            Structure room=house;
            Group unit=null;
            int member=-1;
            int? enemy=null;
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
                int key=visible[i].Key;
                if (sightings.TryGetValue(key,out var f) && (InSight.Contains(key) || f.Down)) Test(f,null,i);
            }
            // A near miss never competes with a direct hit. Cast again at the
            // closest visible joint so cover and foreground units still win.
            if (float.IsPositiveInfinity(depth) && bestGap<float.PositiveInfinity)
            {
                var tap=Pick(play,snap,assist:false);
                if (tap.group!=null || tap.enemy!=null) return tap;
            }
            return (unit,member,enemy,house,site,room);

            void Test(Figure f,Group group,int index)
            {
                if (!Displayed(f)) return;
                float radius=pixel*(group==null ? 9 : 12);
                if (!NearRay(f,ray,radius)) return;
                float hit=FigureDepth(f,ray,out var near);
                bool blocked=f.Down || f.Vehicle is { WreckTick:>=0 };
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
                    float gap=GapSquared(ray,near);
                    if (gap>=bestGap || gap>radius*radius) return;
                    var pos=lens.WorldToScreenPoint(near);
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
                var ray=lens.ScreenPointToRay(p);
                if (!NearRay(f,ray)) return false;
                float hit=FigureDepth(f,ray,out point);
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
            if (Application.isPlaying) Object.Destroy(f.Body.gameObject);
            else Object.DestroyImmediate(f.Body.gameObject);
        }

        // Enemy bodies stay where they fell for 100 s, or until 50 newer ones
        // are in sight, then fade over 10 s: never popped out in view. Our
        // own dead stay until medics bring them in.
        const float BodySeconds=100, BodyFade=10;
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
                    f.Vehicle is { WreckTick: >=0 } rig && game.Ticks-rig.WreckTick>=Person.WreckTicks ||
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
        internal bool Thermal => thermalGain>0;
        internal Town.Observation Observe(Town town) => new(town,RevealEnemies ? Town.AllBlocks :
            sight.Observed(town,game.Viewer,AirFeed));
        internal bool RevealEnemies { get => revealEnemies && !AirFeed; set => revealEnemies=value; }
        internal bool ShowsLaunch(in Shot shot) => (shot.Seen || RevealEnemies) &&
            (!AirFeed || shot.Side==game.Viewer || InSight.Contains(shot.Shooter));
        internal bool ShowsBlast(Vector3 point) => RevealEnemies ||
            (AirFeed ? game.AirSeesPoint(point) : game.SeenBlast(point,game.Viewer));
        internal IReadOnlyList<Grenade> GrenadePoses => RevealEnemies ? game.AllGrenades : game.Grenades;
        internal IReadOnlyList<Shot> ShotPoses => RevealEnemies && game.AllShots!=null ? game.AllShots : game.Shots;
        internal static bool ShowsSite(Site site,int viewer,bool revealEnemies) =>
            site.Host?.Collapsed!=true && (revealEnemies || site.SeenBy(viewer));
        internal bool ShowsSite(Site site) => ShowsSite(site,game.Viewer,RevealEnemies);
        internal bool RivalSiteTaken(int index) => RivalSiteTaken(game.Foe,index);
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
                        if (p.Aboard || p.Recovered || p.WreckExpired(game.Ticks)) continue;
                        var enemy=new VisibleEnemy(p,fraction,game.Ticks);
                        visible.Add(enemy);
                        if (p.Helper is { } helper) revealedHelpers.Add(p.Key,helper.Key);
                        if (p.Mobile)
                            picture[p.Key]=new Sighting(p.Key,game.Ticks,"Live view",enemy.Motion.Position,enemy.Motion.Facing,team.Stats,enemy.Motion.Post);
                    }
                }
            }
        }

        // A paused view can change its roster without advancing Unity's frame or the fade clock.
        bool HeldContact(Figure f) => f.ActiveIndex>=0 && f.SeenPass!=wearPass;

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
            observed.Clear();
            for (int i=0;i<visible.Count;i++) observed[visible[i].Key]=i;
            // Remember only the final observed pose. Never add remembered
            // wrecks to InSight, radar, targeting or the live audio contacts.
            if (AirFeed) game.AirWrecks(visible);
            else if (!RevealEnemies)
                foreach (var wreck in game.WitnessedWrecks)
                    if (!InSight.Contains(wreck.Key)) visible.Add(wreck);
            // Prepare a reported contact between camera moves. This spreads
            // the first overview's model setup across frames. Anyone actually
            // in view always gets their rig immediately.
            bool prepared=false;
            int frameNumber=Time.frameCount;
            for (int i=0;i<visible.Count;i++)
            {
                var enemy=visible[i];
                bool human=enemy.Stats.Human;
                bool dead=human && enemy.Motion.Dead;
                float body=dead ? BodyAlpha(enemy.Key,enemy.Motion.InjuryTick,now) : 1;
                if (body<=0)
                {
                    RetireContact(enemy.Key);
                    continue;
                }
                if (enemy.Motion.Building>=0)
                {
                    var b=buildings[enemy.Motion.Building];
                    b.Entry?.Pass(enemy.Motion);
                    b.OpenWindow(enemy.Motion.Post,wallVertices,paneIndices);
                }
                var point=enemy.Motion.Position;
                sightings.TryGetValue(enemy.Key,out var f);
                // Footprints and wounds follow direct sight, even before a
                // person's first camera visit. Only bind the rig when needed.
                if (human && f==null) sightings.Add(enemy.Key,f=Register(enemy.Stats,enemy.Key,enemy.Motion.Kit));
                if (dead) f.Died=enemy.Motion.InjuryTick;
                var coordinate=Sample(f,enemy.Motion);
                bool draw=frame.Contains(coordinate,enemy.Role) && !CutAway(enemy.Motion);
                if (f?.Renderers==null && (draw || !prepared && !enemy.Motion.Dead))
                {
                    int paint=PaintSide(enemy.Side);
                    if (f==null) sightings.Add(enemy.Key,f=Create(enemy.Stats,paint,enemy.Key,enemy.Motion.Kit));
                    else BindModel(f,enemy.Stats,paint);
                    if (!draw) Show(f,false);
                    prepared=true;
                }
                ContactWear(f,enemy);
                if (f!=null && f.Vehicle==null && (enemy.Motion.InjuryTick>=0 || f.Wound.Active))
                    ObserveWound(f,enemy.Motion,draw);
                if (!draw)
                {
                    if (f!=null) HideContact(f);
                    continue;
                }
                bool entering=f.ActiveIndex<0;
                if (entering)
                {
                    f.ActiveIndex=activeContacts.Count;
                    activeContacts.Add(f);
                }
                bool wrecked=enemy.Motion.Dead && f.Vehicle!=null;
                f.Down=enemy.Motion.Dead || enemy.Motion.Health==Condition.Unable;
                if (wrecked && f.Vehicle.WreckTick<0)
                    f.Vehicle.DiscoveredWreck=!game.WitnessedLoss(enemy.Key,enemy.Motion.DamageTick);
                Show(f,true);
                // A held pose cannot tell us about a set-down or a change of window out of sight.
                bool changedPost=f.LastPost!=enemy.Motion.Post || f.LastPost>=0 && f.LastRoom!=enemy.Motion.Building;
                if ((f.InTransfer || enemy.Motion.Shouldered || changedPost) && f.SeenPass!=wearPass-1 &&
                    (f.Point!=point || phase>f.PosedPhase+dt)) f.Placed=false;
                if (changed || !f.Placed) f.RejoinOffset=Vector2.zero;
                else if (f.Missing>0 && f.Animation)
                {
                    if (Fallen(enemy.Motion)) f.Placed=false;
                    var gap=f.DisplayPoint.Ground()-point;
                    if (f.Placed && !enemy.Motion.Indoors && f.LastRoom<0 && gap.sqrMagnitude<2.25f)
                        f.RejoinOffset=gap;
                }
                Opacity(f,changed || AirFeed || entering || wrecked || RevealEnemies ? body : Mathf.Min(body,Mathf.MoveTowards(f.Opacity,1,elapsed*7)));
                // A held contact keeps its last recoil only until sight returns.
                if (f.Missing>0) f.Pulse=0;
                f.Missing=0;
                f.SeenAt=frameNumber;
                f.SeenPass=wearPass;
                Animate(f,enemy.Motion,coordinate.y,phase,dt,false,enemy.Key);
                if (NeedsHelp(f,enemy.Motion)) contactPatients.Add((f,i));
            }
            for (int i=activeContacts.Count-1;i>=0;--i)
            {
                var f=activeContacts[i];
                if (!HeldContact(f)) continue;
                // Changing the setting must also remove hidden models while paused.
                if (changed || AirFeed || RevealEnemies || f.Vehicle is { WreckTick: >=0 } ||
                    f.Vehicle==null && game.OwnDesk.Surrendered(f.Person.Key)) { HideContact(f); continue; }
                f.SmokeSeconds=f.SmokeWeight=0;
                f.Missing+=elapsed;
                if (f.Missing>=FadeEnd || f.LastRoom>=0 && buildings[f.LastRoom].Data.Collapsed ||
                    CutAway(f.LastRoom,f.LastFloor))
                {
                    HideContact(f);
                    continue;
                }
                float alpha=ContactAlpha(f.Missing);
                if (f.Died is int died) alpha=Mathf.Min(alpha,BodyAlpha(f.Person.Key,died,now));
                Opacity(f,Mathf.Min(f.Opacity,alpha));
                if (f.Vehicle!=null) DrawTracks(f.Vehicle);
                if (!f.Animation || f.CarryHidden || !frame.Contains(f.DisplayPoint,f.ModelRole)) continue;
                f.Contact.Detail=Mathf.Min(f.Contact.SampledDetail,contactBlend);
                QueuePose(f);
            }
        }

        void Sites(Camera camera,float fraction,float dt,float phase)
        {
            Deliveries(game.Own,ref inbound,camera,phase,dt,fraction);
            for (int i=0;i<game.Armies.Count;i++)
            {
                var owner=game.Armies[i];
                if (owner!=game.Own && (RevealEnemies || rivalDeliveries[i]!=null || AirFeed || airLastFrame))
                    Deliveries(owner,ref rivalDeliveries[i],camera,phase,dt,fraction);
                Bases(owner,siteBodies[i]??=new List<Transform>());
            }
            while (removedFences<game.Map.RemovedDefences.Count)
            {
                int index=game.Map.RemovedDefences[removedFences++];
                if (index>=fences.Count) continue;
                foreach (var piece in fences[index]) Project.Remove(piece);
                fences.RemoveAt(index);
            }
            while (fences.Count<game.Map.Defences.Count)
            {
                var line=game.Map.Defences[fences.Count];
                var pieces=line.type==Works.Sandbags ? null : new List<Transform>();
                fences.Add(pieces);
                if (KeepLeg(line.type,line.a,line.b,line.side,pieces) || line.a==line.b) continue;
                lines.Clear();
                Lay(line.type,line.a,line.b,1,pieces ?? lines,PaintSide(line.side));
            }
            // Work pauses with the field, but a fast match still gives each course time to land.
            float step=dt>0 ? Time.unscaledDeltaTime : 0;
            SettleSites(step);
            int active=Projects(game.Own,step);
            if (RevealEnemies)
                for (int i=0;i<game.Armies.Count;i++)
                    if (game.Armies[i]!=game.Own) active+=Projects(game.Armies[i],step);
            // New jobs are already in the dictionary, even on a same-tick replacement.
            if (active==construction.Count) return;
            foreach (var (work,project) in construction)
                if (project.LastPass!=wearPass) finished.Add(work);
            foreach (var work in finished)
            {
                if (!work.Line && work.Progress>=1 && ShowWork(work,RevealEnemies,game.Viewer))
                    FinishSite(work,construction[work],step);
                construction[work].Clear();
                construction.Remove(work);
            }
            finished.Clear();
            Debug.Assert(construction.Count==active);
        }

        int Projects(Force owner,float dt)
        {
            int active=0;
            foreach (var work in owner.Works)
            {
                if (!ShowWork(work,RevealEnemies,game.Viewer)) continue;
                if (!construction.TryGetValue(work,out var project))
                    construction.Add(work,project=Begin(work));
                else if (project.LastPass==wearPass) continue;
                project.LastPass=wearPass;
                ++active;
                Advance(work,project,dt);
            }
            return active;
        }

        readonly List<Transform>[] siteBodies=new List<Transform>[4];
        readonly HashSet<Site> ruined = new HashSet<Site>();

        // Our buildings as they stand, the other side's
        // once one of our people has seen them. A lost FOB is left a ruin.
        void Bases(Force f,List<Transform> bodies)
        {
            while (bodies.Count < f.Sites.Count) bodies.Add(null);
            for (int i = 0; i < f.Sites.Count; ++i)
            {
                var site = f.Sites[i];
                // The ring is already a complete structure with its own mast.
                // Only a converted house needs a service sign at its doorway.
                if (site.Type==Works.Outpost) continue;
                bool shown=ShowsSite(site);
                bool lost=shown && (f==game.Own ? site.Lost : RivalSiteTaken(f,i));
                if (!shown || !lost && ruined.Contains(site))
                {
                    ruined.Remove(site);
                    if (bodies[i])
                    {
                        SiteChanged(site);
                        Object.Destroy(bodies[i].gameObject);
                        bodies[i]=null;
                    }
                    if (!shown) continue;
                }
                if (bodies[i] == null)
                {
                    if (site.Host!=null)
                    {
                        var at=Footprint.ToWorld(new Vector2(0,-.72f),site.Host.Doorway,site.Yaw);
                        bodies[i]=Finished(site.Plan.Model+"Sign",at,site.Yaw,PaintSide(f.Side));
                    }
                    else bodies[i] = Finished(site.Plan.Model,site.Position,site.Yaw,PaintSide(f.Side));
                    if (!lost) SiteChanged(site,bodies[i]);
                }
                if (!lost || bodies[i] == null || ruined.Contains(site)) continue;
                ruined.Add(site);
                SiteChanged(site);
                if (site.Host!=null) bodies[i].gameObject.SetActive(false);
                else
                {
                    Object.Destroy(bodies[i].gameObject);
                    bodies[i] = Place("Ruin",site.Position,0,site.Yaw);
                    bodies[i].localScale = site.RuinScale;
                }
            }
        }

        // Cache light spill and stove mouths from the displayed buildings.
        // An unseen construction must not give away its position.
        internal readonly List<Vector3> Stoves=new();
        readonly Dictionary<(Site site,int index),Transform> stoveMouths=new();
        internal static Transform Flue(Transform body,int index) => body.Find($"{body.name}_Flue{index}");
        bool lampsChanged=true, stovesChanged;
        readonly Texture2D lamps;
        struct Lamp
        {
            public (int group,int owner,int post) Order;
            public (Vector2 at,Vector2 forward,float reach,float strength,byte height) Light;
            public RectInt Area;
        }
        List<Lamp> lampSources, nextLamps=new();
        readonly List<RectInt> lampChanges=new();
        RectInt LampField => new(0,0,game.Map.Width,game.Map.Height);

        static bool HasLamp(Site site) => site.Type==Works.ForwardBase && site.Host==null;

        void SiteChanged(Site site,Transform body=null)
        {
            // Bind only the newly displayed model. A hidden or ruined site loses its flues.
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

        void RefreshFixtures()
        {
            if (lampsChanged)
            {
                nextLamps.Clear();
                foreach (var b in buildings)
                {
                    var house=b.Data;
                    if (!b.LitWindows) continue;
                    for (int i=0;i<house.Capacity;i++)
                    {
                        if (house.Level(i)!=0) continue;
                        var normal=house.Facing(i);
                        nextLamps.Add(LampAt((0,house.Id,i),house.Window(i)+normal*.5f,normal,3.35f,.53f));
                    }
                }
            }
            if (stovesChanged) Stoves.Clear();
            for (int i=0;i<game.Armies.Count;i++)
                if (siteBodies[i]!=null) Tents(game.Armies[i],siteBodies[i],i+1);
            if (lampsChanged)
            {
                if (lampSources==null)
                {
                    lampSources=new List<Lamp>(nextLamps.Capacity);
                    lampChanges.Add(LampField);
                }
                else MarkLampChanges(lampSources,nextLamps,lampChanges);
                (lampSources,nextLamps)=(nextLamps,lampSources);
                if (lampChanges.Count!=0)
                {
                    var spill=lamps.GetPixelData<byte>(0).AsSpan();
                    foreach (var area in lampChanges) RebuildSpill(spill,area,lampSources);
                    lamps.Apply(false,false);
                    lampChanges.Clear();
                }
                Shader.SetGlobalTexture("_LampSpill",lamps);
            }
            lampsChanged=stovesChanged=false;

            void Tents(Force force,List<Transform> bodies,int group)
            {
                for (int i=0;i<force.Sites.Count;i++)
                {
                    var site=force.Sites[i];
                    var body=bodies[i];
                    if (!body || ruined.Contains(site)) continue;
                    if (stovesChanged)
                    {
                        for (int j=0;stoveMouths.TryGetValue((site,j),out var mouth);j++)
                        {
                            Debug.Assert(mouth && mouth.parent==body);
                            Stoves.Add(mouth.position);
                        }
                    }
                    if (lampsChanged && HasLamp(site))
                        nextLamps.Add(LampAt((group,i,0),body.TransformPoint(.6f,0,-3.4f).Ground(),-body.forward.Ground(),5,1));
                }
            }
        }

        Lamp LampAt((int,int,int) order,Vector2 at,Vector2 forward,float reach,float strength)
        {
            byte height=(byte)Mathf.Clamp(Mathf.RoundToInt((game.Map.Natural(at)+8)*4),0,255);
            // Pad height by a texel so bilinear filtering at the dim edge
            // never mixes the ground with an uninitialised height.
            float pad=reach+1;
            int x0=Mathf.Clamp(Mathf.FloorToInt(at.x-pad),0,game.Map.Width);
            int y0=Mathf.Clamp(Mathf.FloorToInt(at.y-pad),0,game.Map.Height);
            int x1=Mathf.Clamp(Mathf.CeilToInt(at.x+pad),0,game.Map.Width);
            int y1=Mathf.Clamp(Mathf.CeilToInt(at.y+pad),0,game.Map.Height);
            return new Lamp { Order=order, Light=(at,forward,reach,strength,height),
                Area=new RectInt(x0,y0,x1-x0,y1-y0) };
        }

        // Merge in draw order so a lost window doesn't shift every following light.
        static void MarkLampChanges(List<Lamp> before,List<Lamp> after,List<RectInt> changes)
        {
            int i=0;
            foreach (var lamp in after)
            {
                while (i<before.Count && before[i].Order.CompareTo(lamp.Order)<0) Dirty(before[i++].Area);
                if (i<before.Count && before[i].Order==lamp.Order)
                {
                    var old=before[i++];
                    if (old.Light.Equals(lamp.Light)) continue;
                    Dirty(old.Area);
                }
                Dirty(lamp.Area);
            }
            while (i<before.Count) Dirty(before[i++].Area);

            void Dirty(RectInt area)
            {
                if (area.width==0 || area.height==0) return;
                if (changes.Count==0 || !changes[^1].Overlaps(area))
                {
                    changes.Add(area);
                    return;
                }
                var last=changes[^1];
                area.SetMinMax(Vector2Int.Min(last.min,area.min),Vector2Int.Max(last.max,area.max));
                changes[^1]=area;
            }
        }

        void RebuildSpill(System.Span<byte> spill,RectInt area,List<Lamp> sources)
        {
            for (int y=area.yMin;y<area.yMax;y++)
                spill.Slice(2*(y*game.Map.Width+area.xMin),2*area.width).Clear();
            // The first equal light wins, but the last padded height wins on dark texels.
            foreach (var lamp in sources)
            {
                if (!lamp.Area.Overlaps(area)) continue;
                int x0=Mathf.Max(area.xMin,lamp.Area.xMin),y0=Mathf.Max(area.yMin,lamp.Area.yMin);
                int x1=Mathf.Min(area.xMax,lamp.Area.xMax),y1=Mathf.Min(area.yMax,lamp.Area.yMax);
                var (at,forward,reach,strength,height)=lamp.Light;
                for (int y=y0;y<y1;y++)
                {
                    float dy=y+.5f-at.y,along=dy*forward.y,across=dy*forward.x;
                    int index=2*(y*game.Map.Width+x0);
                    for (int x=x0;x<x1;x++,index+=2)
                    {
                        if (spill[index]==0) spill[index+1]=height;
                        float dx=x+.5f-at.x;
                        float depth=dx*forward.x+along, width=across-dx*forward.y;
                        float r2=(depth*depth+width*width*1.75f)/(reach*reach);
                        if (r2>=1 || depth< -1.5f) continue;
                        byte value=(byte)(255*strength*(1-r2)*(1-r2)/(1+2*r2));
                        if (spill[index]>=value) continue;
                        spill[index]=value;
                        spill[index+1]=height;
                    }
                }
            }
        }

        void CheckLampSpill()
        {
            if (lampSources==null) throw new System.InvalidOperationException("Lamp spill was never drawn");
            var spill=lamps.GetRawTextureData();
            var fresh=new byte[spill.Length];
            var changes=new List<RectInt>();
            // Lose a window, move another lamp to the map edge, then restore both on a copy.
            var altered=new List<Lamp>(lampSources);
            if (altered.Count!=0) altered.RemoveAt(0);
            if (altered.Count!=0)
            {
                var last=altered[^1];
                altered[^1]=LampAt(last.Order,Vector2.zero,Vector2.right,last.Light.reach,last.Light.strength);
            }
            Check(lampSources,lampSources);
            Check(lampSources,altered);
            Check(altered,lampSources);

            void Check(List<Lamp> before,List<Lamp> after)
            {
                changes.Clear();
                MarkLampChanges(before,after,changes);
                foreach (var area in changes) RebuildSpill(spill,area,after);
                RebuildSpill(fresh,LampField,after);
                if (!System.MemoryExtensions.SequenceEqual<byte>(new System.ReadOnlySpan<byte>(spill),fresh))
                    throw new System.InvalidOperationException("Window spill or padded height differs from a full rebuild");
            }
        }

        // Keep the start of the live section planted as the head moves. Only
        // the last section and any newly reached ones need placement.
        void LayPath(Assignment work,Project project)
        {
            var path=work.Path;
            var into=project.Segments;
            float unit=Battlefield.SegmentLength(work.Type), remaining=work.VisibleMetres;
            int index = 0;
            for (int i=1; i<path.Count && remaining>0; ++i)
            {
                var a=path[i-1];
                var delta=path[i]-a;
                float leg=delta.magnitude;
                if (leg<.001f) continue;
                int count=Battlefield.SegmentCount(work.Type,leg);
                float span=leg/count;
                var along=delta/leg;
                for (int k=Mathf.Max(0,into.Count-1-index); k<count; ++k)
                {
                    float laid=Mathf.Min(span,remaining-k*span);
                    if (laid<.001f) return;
                    if (index+k==into.Count) into.Add(Make(work.Plan.Model,PaintSide(work.Side),out _,scenery:true));
                    var piece=into[index+k];
                    var at=a+along*(k*span+laid*.5f);
                    var pose=game.Map.SegmentPose(at,along,laid,unit);
                    piece.SetPositionAndRotation(pose.at,pose.turn);
                    piece.localScale=new Vector3(1,1,pose.stretch);
                }
                index+=count;
                remaining-=leg;
            }
        }

        // Segments laid end to end along a line, stretched slightly to fit exactly.
        void Lay(Works type,Vector2 a,Vector2 b,float share,List<Transform> into,int side = 1)
        {
            var plan = Blueprint.Of(type);
            float length = (b-a).magnitude;
            int count = Battlefield.SegmentCount(type,length);
            int shown = Mathf.FloorToInt(count*share+.001f);
            if (length<.001f) return;
            var along = (b-a)/length;
            for (int i = into.Count; i < shown; ++i)
            {
                var at = a+along*((i+.5f)*length/count);
                var piece = Make(plan.Model,side,out _,scenery:true);
                var pose=game.Map.SegmentPose(at,along,length/count,Battlefield.SegmentLength(type));
                piece.SetPositionAndRotation(pose.at,pose.turn);
                piece.localScale = new Vector3(1,1,pose.stretch);
                into.Add(piece);
            }
        }

        Project Begin(Assignment work)
        {
            var project = new Project();
            if (work.Line)
            {
                project.Segments=new List<Transform>();
                return project;
            }
            var house=work.Building;
            if (work.Type==Works.Fortify || work.Hardening)
            {
                var repair=project.Body=new GameObject(work.Hardening ? "Roof works" : "Shoring").transform;
                repair.SetParent(root,false);
                repair.SetPositionAndRotation(house.Center.World(game.Map.Natural(house.Center)),Quaternion.Euler(0,house.Yaw,0));
                project.Main=kit.Assemble(repair,null,house,upgrade:work.Hardening);
                return project;
            }
            var at=work.Conversion ? Footprint.ToWorld(new Vector2(0,-.72f),house.Doorway,house.Yaw) : work.Start;
            string model=work.Conversion ? work.Plan.Model+"Sign" : work.Plan.Model;
            var faction=game.Of(work.Side).Faction;
            var body=project.Body=Place(model,at,PaintSide(work.Side),work.Yaw,out var parts);
            if (work.Type==Works.Outpost)
            {
                project.PostArcs=body.childCount;
                project.Main=kit.Station(body,faction,animate:true);
            }
            else
            {
                if (work.Type is Works.MGNest or Works.Bunker) Backfill(body,work.Plan);
                project.Main=kit.Assemble(body,parts,faction:faction);
            }
            project.Main.Panels.sharedMaterial=Team(kit.Paint,PaintSide(work.Side));
            return project;
        }

        // Each course follows the amount of work completed.
        void Advance(Assignment work,Project project,float dt)
        {
            float progress=work.Progress;
            if (work.Line)
            {
                if (progress==project.Shown) return;
                project.Shown=progress;
                LayPath(work,project);
                return;
            }
            if (work.Type==Works.Outpost && progress!=project.Shown)
            {
                int shown=Mathf.CeilToInt(project.PostArcs*Mathf.Min(1,progress*1.7f));
                for (int i=0;i<project.PostArcs;i++)
                {
                    var arc=project.Body.GetChild(i).gameObject;
                    if (arc.activeSelf==(i<shown)) continue;
                    arc.SetActive(i<shown);
                    if (i<shown && project.Shown>=0) SeatCourse(arc.transform,.38f,dt);
                }
            }
            project.Shown=progress;
            float stage=work.Type==Works.Outpost ? progress*ConstructionKit.StationReady : progress;
            if (project.Main.Show(stage,dt,this) is Vector3 local)
                CourseLanded(work,project.Body.TransformPoint(local),false);
        }

        // Ghost runs before the marks. Both read the same resolved segment verdicts.
        internal bool LegValid(int leg,bool valid) => valid || leg>0 && leg<=validSegments.Count && validSegments[leg-1];

        public void Ghost(Blueprint plan,Vector2 at,List<Vector2> path,float yaw,bool valid)
        {
            float dt=Time.unscaledDeltaTime;
            bool linked=pendingFrame && (pendingFrame.Fitted || pendingFrame.UsingPlot ||
                pendingFrame.From.Attached || pendingFrame.To.Attached || pendingFrame.AccessLength>0);
            validSegments.Clear();
            LineObstructions.Clear();
            if (!valid && plan is { Line:true } && path is { Count:>1 } && game.BuildError(plan.Type)==null &&
                game.InspectLine(plan.Type,path,validSegments,LineObstructions)==null)
                validSegments.Clear(); // An order-wide refusal still blocks the entire line.

            void PlacePreview(Preview preview,Vector3 position,Quaternion turn,bool activate,bool allowed,float stretch=0)
            {
                var point=position.Ground();
                if (activate) preview.Body.gameObject.SetActive(true);
                // Only an outpost seats its children on the excavated surface.
                bool post=plan.Type==Works.Outpost;
                var placement=(position,turn,stretch,post ? game.Map.Cuts.Count : 0);
                bool changed=activate || !preview.Placement.Equals(placement);
                bool locked=allowed && linked;
                if (changed)
                {
                    preview.Body.SetPositionAndRotation(position,turn);
                    if (post) SeatPost(preview.Body);
                }
                if (preview.Fill && (changed || preview.Valid!=allowed))
                {
                    float depth=allowed ? FillDepth(preview.Body,plan) : 0;
                    Toggle(preview.Fill,depth>0);
                    if (depth>0) preview.Fill.transform.localScale=new Vector3(1,depth,1);
                }
                if (plan.Line)
                {
                    // Keep both ends of the segment joined even on a sloping bend.
                    if (activate) preview.Settle=.09f;
                    if (changed || preview.Settle>0)
                    {
                        if (!activate) preview.Settle=Mathf.Max(0,preview.Settle-dt);
                        float remaining=preview.Settle/.09f;
                        preview.Body.localScale=new Vector3(1,1-.48f*remaining*remaining*remaining,stretch);
                    }
                }
                // Snap feedback belongs in the tint. Interpolating or stretching
                // the model would put its barrel off the firing fan on click.
                bool quarter=!plan.Line && !activate && changed && Mathf.Abs(Quaternion.Angle(preview.Placement.turn,turn)-90)<.5f;
                preview.Placement=placement;
                Tint(preview,allowed,locked,activate,dt,quarter);
                Debug.Assert(!activate || preview.Body.position.Ground()==point &&
                    preview.Body.forward==turn*Vector3.forward && preview.Valid==allowed);
            }

            // The ground stroke still shows a refused district-length drag.
            // Avoid instantiating a model for every metre of an impossible wall.
            bool show=plan!=null && plan.Type!=Works.Trench &&
                (!plan.Line || valid || levels.Detail || validSegments.Contains(true));
            if (ghost != null && (!show || plan.Line || ghost.Model != plan.Model))
            {
                ghost.Body.gameObject.SetActive(false);
                ghost = null;
            }
            if (show && plan.Line && path != null && path.Count >= 2)
            {
                if (!ghostLines.TryGetValue(plan.Model,out var pieces))
                    ghostLines.Add(plan.Model,pieces=new List<Preview>());
                if (ghostLine!=pieces)
                {
                    TrimLine(0);
                    ghostLine=pieces;
                }
                float unit=Battlefield.SegmentLength(plan.Type);
                int index = 0;
                for (int i = 1; i < path.Count; ++i)
                {
                    var a = path[i-1];
                    var b = path[i];
                    float leg = (b-a).magnitude;
                    if (leg < .001f) continue;
                    int count = Battlefield.SegmentCount(plan.Type,leg);
                    var along = (b-a)/leg;
                    bool allowed=LegValid(i,valid);
                    for (int k = 0; k < count; ++k, ++index)
                    {
                        if (index >= ghostLine.Count) ghostLine.Add(Translucent(plan.Model));
                        var piece = ghostLine[index];
                        var p = a+along*((k+.5f)*leg/count);
                        var pose=game.Map.SegmentPose(p,along,leg/count,unit);
                        PlacePreview(piece,pose.at,pose.turn,index>=activePieces,allowed,pose.stretch);
                    }
                }
                TrimLine(index);
                Debug.Assert(index==0 || ghostLine[index-1].Body.gameObject.activeSelf &&
                    ghostLine[index-1].Body.localScale.z==ghostLine[index-1].Placement.stretch);
                return;
            }
            if (activePieces>0) TrimLine(0);
            if (!show || plan.Line) return;
            bool entering=ghost==null;
            if (entering && !ghosts.TryGetValue(plan.Model,out ghost))
            {
                ghost = Translucent(plan.Model);
                if (plan.Type is Works.MGNest or Works.Bunker) ghost.Fill=Backfill(ghost.Body,plan,preview:true);
                foreach (var r in ghost.Parts) if (Stage(r.name)) r.enabled = false;
                ghosts.Add(plan.Model,ghost);
            }
            // A refused drop into a trench has no foundation. Follow the visible
            // boards there. A legal rear connection still seats on the level bed.
            float height=game.Map.Natural(at);
            if (!valid && plan.Type!=Works.Outpost && game.Map.NearExcavation(at,1))
                height=Trenches.TryTread(at,out float top) ? top : FieldMarks.CutSurface(game.Map,at);
            PlacePreview(ghost,at.World(height),Quaternion.Euler(0,yaw,0),entering,valid);
            Debug.Assert(ghost.Body.gameObject.activeSelf && ghost.Body.position.Ground()==at);
        }

        void TrimLine(int count)
        {
            for (int i=count;i<activePieces;i++) ghostLine[i].Body.gameObject.SetActive(false);
            activePieces=count;
        }

        // Vehicle arrival indicators retain their immediate order verdict.
        void Tint(Preview preview,bool valid)
        {
            if (preview.Valid == valid) return;
            preview.Valid=valid;
            PaintPreview(preview,valid ? new Color(.32f,.99f,.72f,.51f) : new Color(1,.29f,.19f,.51f));
        }

        void Tint(Preview preview,bool valid,bool locked,bool activate,float dt,bool quarter)
        {
            if (!activate && preview.Valid==valid && preview.Locked==locked && preview.Fade>=1 && !quarter) return;
            if (activate || preview.Valid!=valid || preview.Locked!=locked || quarter)
            {
                bool instant=activate || preview.Valid!=valid;
                preview.Valid=valid;
                preview.Locked=locked;
                preview.From=preview.Paint;
                preview.Fade=instant ? 1 : 0;
                if (!instant && valid && (locked || quarter)) preview.From.a=.72f;
            }
            var target=!valid ? new Color(.90f,.36f,.30f,.55f) :
                locked ? new Color(.39f,.79f,.59f,.57f) : new Color(.84f,.87f,.69f,.53f);
            preview.Fade=Mathf.Min(1,preview.Fade+dt/.09f);
            preview.Paint=Color.Lerp(preview.From,target,Mathf.SmoothStep(0,1,preview.Fade));
            PaintPreview(preview,preview.Paint);
        }

        void PaintPreview(Preview preview,Color color)
        {
            ghostTint.SetColor("_BaseColor",color);
            ghostTint.SetTexture(WearMap,Texture2D.whiteTexture);
            ghostTint.SetTexture(WearNormal,Texture2D.normalTexture);
            foreach (var r in preview.Parts) r.SetPropertyBlock(ghostTint);
            if (preview.Fill) preview.Fill.SetPropertyBlock(ghostTint);
        }

        Preview Translucent(string model,Profile unit=null)
        {
            var t=Make(model,1,out var parts);
            if (unit!=null && Profile.Battery(unit.Family))
                _=new BatteryRig(t,unit,game.Own.Faction,kit,ref parts);
            if (model=="Outpost")
            {
                var station=kit.Station(t,game.Own.Faction);
                station.Show(ConstructionKit.StationReady);
                postPreview=station.Mesh;
                parts=t.GetComponentsInChildren<Renderer>();
            }
            foreach (var r in parts)
            {
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; ++i) slots[i] = faded;
                r.sharedMaterials = slots;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return new Preview { Model=model, Body=t, Parts=parts };
        }

        // Both skin levels share these joints. Resolve them only on the first close view.
        internal static Vector3 GripPoint(Transform prop,Transform wrist) =>
            prop.InverseTransformPoint(Reach.Glove(wrist.parent,wrist));

        // Move both glove contacts with the prop. A failed second reach must undo the first.
        internal static bool FoldWeapon(Transform prop,(Transform arm,Transform elbow,Transform hand) left,
            (Transform arm,Transform elbow,Transform hand) right,Vector3 leftGrip,Vector3 goal,Vector3 along,float weight,
            bool atSill=false)
        {
            var l=Reach.Glove(left.elbow,left.hand);
            var r=Reach.Glove(right.elbow,right.hand);
            // An interrupted throw carries the gun in one hand until both grips return.
            var local=prop.worldToLocalMatrix;
            float gap=Mathf.Max((local.MultiplyPoint3x4(l)-leftGrip).sqrMagnitude,local.MultiplyPoint3x4(r).sqrMagnitude);
            weight*=GripContact(gap);
            if (weight<=0) return false;
            var barrel=Vector3.ProjectOnPlane(-prop.forward,Vector3.up);
            var turn=Quaternion.AngleAxis(Vector3.SignedAngle(barrel,along,Vector3.up)*weight,Vector3.up);
            var pivot=(l+r)*.5f;
            goal.y=pivot.y;
            goal=Vector3.Lerp(pivot,goal,weight);
            var upperL=left.arm.localRotation;
            var lowerL=left.elbow.localRotation;
            var upperR=right.arm.localRotation;
            var lowerR=right.elbow.localRotation;
            prop.GetPositionAndRotation(out var at,out var rotation);
            var foregrip=prop.TransformPoint(leftGrip);
            if (atSill)
            {
                // As the shoulders turn, a grip can fall inside the elbow's minimum
                // reach. Lower the whole rifle enough to keep both hands attached.
                ClearElbow(left,l,foregrip);
                ClearElbow(right,r,at);
            }
            if (!Fold(left,l,foregrip) || !Fold(right,r,at))
            {
                left.arm.localRotation=upperL;
                left.elbow.localRotation=lowerL;
                right.arm.localRotation=upperR;
                right.elbow.localRotation=lowerR;
                return false;
            }
            prop.SetPositionAndRotation(goal+turn*(at-pivot),turn*rotation);
            return true;

            void ClearElbow((Transform arm,Transform elbow,Transform hand) side,Vector3 grip,Vector3 socket)
            {
                var shoulder=side.arm.position;
                var elbow=side.elbow.position;
                var delta=goal+turn*(Vector3.Lerp(grip,socket,weight)-pivot)-shoulder;
                float near=JointReach((elbow-shoulder).magnitude,(grip-elbow).magnitude,0,false);
                float shortfall=near*near-delta.sqrMagnitude;
                if (shortfall>0) goal.y-=delta.y+Mathf.Sqrt(delta.y*delta.y+shortfall);
            }

            bool Fold((Transform arm,Transform elbow,Transform hand) side,Vector3 grip,Vector3 socket)
            {
                // Close gaps in the sampled crouch on the same grips used for aiming.
                var target=goal+turn*(Vector3.Lerp(grip,socket,weight)-pivot);
                return FitChain(side.arm,side.elbow,grip,target) &&
                    (Reach.Glove(side.elbow,side.hand)-target).sqrMagnitude<1e-6f;
            }
        }

        // Capture the authored closed chain as a unit. Prop is a sibling of
        // the clavicles, not a child of either hand (Art/rig.py).
        sealed class Reach
        {
            public readonly Quaternion[] Rotations;
            public readonly Vector3 Prop,LeftGrip;
            public readonly float Side;
            // The glove centre is a little beyond the wrist, along the
            // forearm (the same landmark used by Art/rig.py hands).
            public static Vector3 Glove(Transform elbow,Transform wrist) =>
                wrist.position+(wrist.position-elbow.position)*(.072f/.27f);

            public Reach(Figure f,Transform[] bones,AnimationClip clip)
            {
                clip.SampleAnimation(f.Animation.gameObject,0);
                Rotations=new Quaternion[bones.Length];
                Rotations[0]=Quaternion.Inverse(f.Body.rotation)*bones[0].rotation;
                for (int i=1;i<bones.Length-1;i++) Rotations[i]=bones[i].localRotation;
                var prop=bones[^1];
                prop.GetLocalPositionAndRotation(out Prop,out Rotations[^1]);
                Side=Mathf.Sign(Vector3.Dot(bones[9].position-bones[5].position,f.Body.right));
                LeftGrip=GripPoint(prop,bones[7]);
            }
        }

        void BindJoints(Figure f)
        {
            f.Body.GetComponentsInChildren(true,joints);
            f.Upper=new UpperBody(joints,f);
            joints.Clear();
        }

        void BindUpper(Figure f)
        {
            if (f.Upper==null) BindJoints(f);
            if (!f.Upper.Valid || f.Upper.Referenced) return;
            f.Upper.Referenced=true;
            bool sampled=false;
            Reach Reference(string name)
            {
                var clip=f.Animation.GetClip(name);
                if (!clip) return null;
                if (!reaches.TryGetValue(clip,out var reference))
                {
                    sampled=true;
                    reaches.Add(clip,reference=new Reach(f,f.Upper.Bones,clip));
                }
                return reference;
            }
            f.Upper.Tall=Reference("Aim");
            f.Upper.Flat=Reference("ProneAim") ?? f.Upper.Tall;
            if (sampled) f.Animation.Sample();
        }

        // State belongs to the figure, not the shared animation assets. Keep the
        // original fall clock even when another injury changes Unable to Dead.
        struct Reaction
        {
            public bool Fallen, FaceDown, Low, FatalHead, Dead, Carried, Asleep, Dressed;
            public bool? PendingFromProne;
            public int FallTick, TerrainStamp;
            public LostLimb Loss;
            public Vector2 TerrainPoint;
            public float Age, Duration, Progress, Contact, Side, Surge, Guard, Brace, Breath, Twitch, Shock, Nod, Pull;
            public bool Knocked, HeadWound, Tended;
            public Vector3 Start, Away;
            public float Travel, Overrun, Lift, Spin, GuardSide;
            public bool Active => Fallen || Contact>0 || Guard>0 || Shock!=0 || Nod!=0;

            public void Launch(Figure f,in Motion pose,bool prone)
            {
                var blast=pose.Blast;
                Start=f.DisplayPoint;
                Away=pose.ImpactDirection.World(0);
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
                h.PendingFromProne=null;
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

                bool changing=f.Placed && LevelTake(f.ClipName);
                bool prone=f.Placed ? f.Flat>.45f || changing && f.Depth>.46f : pose.Stance==Stance.Prone;
                h.Low=f.Placed ? Depth(f.ClipName)==KneeDepth || changing && f.Depth>.19f :
                    pose.Stance==Stance.Crouch;
                if (blast && !f.Placed && returning)
                {
                    prone=f.Distant.Level>.46f;
                    h.Low=f.Distant.Level>.19f;
                }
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
                h.Contact=prone && !changing ? 1 : 0;
                h.TerrainStamp=-1;
                h.Fallen=true;
                h.PendingFromProne=prone;
            }
            // Both clips put the head at the helper's hands, on opposite ends of the rig.
            if (pose.Pose==Duty.Evacuated)
                Heading(f,h.FaceDown ? pose.Facing : -pose.Facing,dt,true,returning);
        }

        void React(Figure f,Role role,in Motion pose,bool fallen,float phase,float dt)
        {
            ref var h=ref f.Hit;
            bool carried=pose.Pose==Duty.Evacuated;
            // Panning away and back during a pause must not advance a fall.
            // A genuinely new sighting has no pose history to interpolate.
            if (!f.Placed && fallen && !h.PendingFromProne.HasValue && !carried && f.Fall.Observed &&
                (f.Point-pose.Position).sqrMagnitude<.01f &&
                (game.Ticks-h.FallTick+tickFraction)*Skirmish.Step-h.Age<.06f)
                f.Placed=true;
            h.Carried=carried;
            if (carried) h.Lift=h.Spin=h.Overrun=0;
            h.Dead=pose.Dead;
            h.Pull=f.Placed ? Mathf.MoveTowards(h.Pull,pose.BeingDragged ? 1 : 0,dt*3.2f) : pose.BeingDragged ? 1 : 0;
            bool injured=pose.Health==Condition.Injured && !fallen;
            float age=pose.InjuryTick<0 ? 10 : Mathf.Max(0,(game.Ticks-pose.InjuryTick+tickFraction)*Skirmish.Step);
            if (h.PendingFromProne.HasValue || injured && h.GuardSide==0)
            {
                h.GuardSide=Mathf.Sign(pose.ImpactDirection==Vector2.zero ? f.Person.Bias : -h.Side);
                h.HeadWound=pose.HeadImpact;
            }
            else if (!injured && !fallen && h.Guard==0) h.GuardSide=0;
            if (h.PendingFromProne is bool prone)
            {
                // Capture the outgoing stance before Walk changes the root or
                // any clip weights. A contact first seen lying down has none.
                BindUpper(f);
                f.Fall.Begin(f,role,prone);
                h.PendingFromProne=null;
            }
            if (fallen)
            {
                float elapsed=(game.Ticks-h.FallTick+tickFraction)*Skirmish.Step;
                if (dt>0 || !f.Placed) h.Age=Mathf.Max(h.Age,Mathf.Max(elapsed,dt));
                h.Asleep|=carried || !f.Placed || h.Age>=FallDynamics.Sleep;
                h.Progress=h.Asleep ? 1 : Mathf.Clamp01(h.Age/h.Duration);
                h.Contact=Mathf.Max(h.Contact,Mathf.SmoothStep(0,1,h.Progress));
            }
            float guard=GuardWound(pose) && !h.Tended ? 1 : 0;
            h.Guard=!f.Placed ? guard : Mathf.MoveTowards(h.Guard,guard,dt*(fallen ? 7 : 3.8f));
            bool recent=!carried && (injured || fallen && h.Progress<1 && pose.InjuryTick==h.FallTick);
            h.Shock=recent ? Envelope(age,.065f,.29f)-.22f*Envelope(age-.13f,.13f,.33f) : 0;
            h.Nod=recent ? (pose.HeadImpact ? 16 : 6)*Envelope(age,.048f,.18f) : 0;
            // A prone patient can still support a little weight on one elbow.
            // Ease that support away on expiry without changing the base clip.
            float brace=fallen && !pose.Dead && !carried && !h.Tended ?
                h.Lift>0 ? Mathf.SmoothStep(0,1,(h.Progress-.84f)/.16f) : h.Contact : 0;
            h.Tended=false;
            h.Brace=f.Placed ? Mathf.MoveTowards(h.Brace,brace,dt*3) : brace;
            h.Breath=h.Twitch=0;
            if (injured || fallen && !pose.Dead && !carried && h.Contact>.75f)
            {
                float cycle=phase*(.31f+.09f*f.Phase)+f.Phase;
                float strength=injured ? h.Guard : (h.Contact-.75f)*4;
                h.Breath=strength*Envelope(Mathf.Repeat(cycle,1),.33f,.94f);
                h.Twitch=strength*Envelope(Mathf.Repeat(cycle+f.Phase*3,3),.12f,.48f);
            }
        }

        internal void SmokeBreaks(FieldEffects fx,Vector3 toward,float pixel)
        {
            foreach (var f in gesturing)
            {
                if (f.SmokeWeight<=0 || !f.Shown || !f.Body) continue;
                var forward=f.Body.rotation*Vector3.back;
                fx.Cigarette(f.Upper.Mouth(f),f.Upper.SmokeHand(f),forward,toward,pixel,
                    f.SmokeSeconds,f.SmokePull,f.SmokeWeight);
            }
        }

        sealed class UpperBody
        {
            static readonly string[] Names={"Spine","Chest","Neck","Head",
                "ClavicleL","ArmL","ForearmL","HandL","ClavicleR","ArmR","ForearmR","HandR","Prop"};
            public readonly Transform[] Bones=new Transform[Names.Length];
            readonly Quaternion[] before=new Quaternion[Names.Length];
            public readonly bool Valid;
            public readonly Transform Spade, Mallet, Passenger;
            readonly Transform hips;
            public Reach Tall,Flat;
            public bool Referenced;
            public (Vector3 Pivot,float Weight) ArmRest;
            Vector3 position,pelvis,folded,leftBase,rightBase;
            Quaternion pelvisTurn;
            bool shifted,masked,swinging;
            int saved;

            public UpperBody(List<Transform> joints,Figure figure=null)
            {
                Transform legL=null,shinL=null,footL=null,legR=null,shinR=null,footR=null;
                foreach (var joint in joints)
                {
                    string name=joint.name;
                    switch (name)
                    {
                        case "Spade": Spade=joint; continue;
                        case "Mallet": Mallet=joint; continue;
                        case "Passenger": Passenger=joint; continue;
                        case "LegL": legL=joint; continue;
                        case "ShinL": shinL=joint; continue;
                        case "FootL": footL=joint; continue;
                        case "LegR": legR=joint; continue;
                        case "ShinR": shinR=joint; continue;
                        case "FootR": footR=joint; continue;
                    }
                    int i=System.Array.IndexOf(Names,name);
                    if (i>=0) Bones[i]=joint;
                }
                if (figure!=null)
                {
                    figure.Left=new Leg(legL,shinL,footL,false);
                    figure.Right=new Leg(legR,shinR,footR,true);
                }
                foreach (var bone in Bones) if (!bone) return;
                hips=Bones[0].parent;
                Valid=true;
            }

            public void Apply(Figure f)
            {
                if (saved!=0) return;
                // Ordinary breathing and attention touch only spine through
                // head. A gesture or a fall owns the whole upper chain.
                swinging=f.MotionDetail.ArmSwing.sqrMagnitude>.0025f;
                saved=f.ReachWeight>0 || f.RaisedPort || f.TuckWeight>0 || f.SmokeWeight>0 || f.Hit.Active || f.Contact.Arms || f.Helping ||
                    f.MotionDetail.Support>0 || f.MotionDetail.Tow>0 || swinging ? Bones.Length : 4;
                // The imported take includes a generic passenger. Keep its
                // moving anchor, but never draw a second person, even on fade.
                masked=f.Carry!=null && Passenger;
                if (masked)
                {
                    folded=Passenger.localScale;
                    Passenger.localScale=Vector3.one*.0001f;
                }
                bool move=!f.Feet.Shift.Equals(Vector3.zero);
                shifted=move || f.Hit.Fallen || f.Hit.Contact>0 || f.Contact.Low;
                if (shifted)
                {
                    hips.GetLocalPositionAndRotation(out pelvis,out pelvisTurn);
                    if (move) hips.position+=f.Feet.Shift;
                }
                var prop=Bones[^1];
                for (int i=0,end=Mathf.Min(saved,Bones.Length-1);i<end;i++) before[i]=Bones[i].localRotation;
                if (saved==Bones.Length) prop.GetLocalPositionAndRotation(out position,out before[^1]);
                // PortLift already fades with Rise, including a lookout with no target.
                var shift=f.RaisedPort ? Vector3.up*f.PortLift : Vector3.zero;
                float weight=1;
                if (Tall!=null && f.ReachWeight>0)
                {
                    float w=Mathf.SmoothStep(0,1,f.ReachWeight);
                    var direction=f.Body.rotation*Quaternion.Euler(0,f.MotionDetail.AimYaw,0);
                    direction*=SightTilt(f);
                    for (int i=0;i<Bones.Length;i++)
                    {
                        var target=Quaternion.Slerp(Tall.Rotations[i],Flat.Rotations[i],f.Flat);
                        if (i==0) target=Quaternion.Inverse(hips.rotation)*direction*target;
                        var turn=Quaternion.Slerp(before[i],target,w);
                        if (i==Bones.Length-1)
                            prop.SetLocalPositionAndRotation(Vector3.Lerp(position,Vector3.Lerp(Tall.Prop,Flat.Prop,f.Flat),w),turn);
                        else Bones[i].localRotation=turn;
                    }
                    // Give a held focus a distinct silhouette at both skin
                    // levels. Fold from the waist and lead with the neck.
                    // Preserve the authored chest frame and both arm chains.
                    float intent=w*(1-f.Flat);
                    if (intent>0)
                    {
                        var chest=Bones[1].rotation;
                        var inverse=Quaternion.Inverse(direction);
                        float lean=22+3*f.Person.Drive+2*f.MotionDetail.AimBreath;
                        Bones[0].rotation=direction*Quaternion.Euler(-lean*intent,0,0)*inverse*Bones[0].rotation;
                        Bones[1].rotation=chest;
                        var head=Bones[3].rotation;
                        Bones[2].rotation=direction*Quaternion.Euler(-26*intent,0,-Tall.Side*19*intent)*inverse*Bones[2].rotation;
                        Bones[3].rotation=direction*Quaternion.Euler(-6*intent,0,-Tall.Side*11*intent)*inverse*head;
                    }
                    // Local rotation blends don't preserve both contacts in
                    // the middle of a reach. Only close tiny gaps in held
                    // poses; leave released hands and stowed kit alone.
                    if (w<1 && f.MotionDetail.Detail>0 && !f.Hit.Fallen && f.Hit.Contact==0 &&
                        f.ClipName is "Stand" or "Walk" or "Limp" or "Run" or "Sprint" or "Scramble" or
                            "Crouch" or "CrouchWalk" or "Aim" or "KneelAim" or "Prone" or "ProneAim")
                    {
                        Hold(f,5,prop.TransformPoint(Tall.LeftGrip));
                        Hold(f,9,prop.position);
                    }
                    // Keep a personal launcher beside the mounted grips, opposite the feed box.
                    if (f.WindowBlend && f.MountSide!=Vector3.zero)
                    {
                        float across=Vector3.Dot(prop.position-f.DisplayPoint,f.MountSide);
                        shift+=f.MountSide*(Mathf.Clamp(.23f-across,0,.35f)*f.Rise);
                        weight=w;
                    }
                }
                if (Tall!=null && shift!=Vector3.zero) SupportArms(f,Bones,ElbowCentre(Bones)+shift,weight,grounded:false);
                if (f.MotionDetail.Detail>0) f.MotionDetail.Apply(f,Bones);
                if (swinging) SettleArms(f,prop);
                if (f.SmokeWeight>0)
                {
                    var glove=Reach.Glove(Bones[6],Bones[7]);
                    FitChain(Bones[5],Bones[6],glove,Vector3.Lerp(glove,SmokeHand(f),f.SmokeWeight));
                }
                if (f.Hit.Active) ReactUpper(f);
            }

            static Quaternion SightTilt(Figure f) => Quaternion.Euler(
                f.MotionDetail.AimBreath+f.Kick*Stroke(1-f.Pulse,0,.21f,.24f,1),0,f.MotionDetail.AimRoll);

            // A close contact can fire before the stock reaches the shoulder.
            // Keep that height and the rising torso, but put the barrel and
            // both grips on the witnessed departure through recoil.
            public void QuickShot(Figure f)
            {
                if (Tall==null) return;
                var prop=Bones[^1];
                prop.rotation=Quaternion.LookRotation(-f.RifleFacing.World(0))*SightTilt(f);
                Grip(Bones,9,prop.position,1);
                Grip(Bones,5,prop.TransformPoint(Tall.LeftGrip),1);
            }

            // Both clavicles and the prop are siblings under Chest. Turn the
            // three together around the sternum. The shoulder roots glide a
            // few millimetres, preserving both glove contacts exactly.
            void SettleArms(Figure f,Transform prop)
            {
                Bones[4].GetLocalPositionAndRotation(out leftBase,out var leftTurn);
                Bones[8].GetLocalPositionAndRotation(out rightBase,out var rightTurn);
                prop.GetLocalPositionAndRotation(out var held,out var propTurn);
                var pivot=(leftBase+rightBase)*.5f;
                var frame=Quaternion.Inverse(Bones[1].rotation)*f.Body.rotation;
                var swing=f.MotionDetail.ArmSwing;
                var tilt=frame*Quaternion.Euler(swing.x,swing.y,0)*Quaternion.Inverse(frame);
                Swing(Bones[4],leftBase,leftTurn);
                Swing(Bones[8],rightBase,rightTurn);
                Swing(prop,held,propTurn);

                void Swing(Transform bone,Vector3 at,Quaternion turn) =>
                    bone.SetLocalPositionAndRotation(pivot+tilt*(at-pivot),tilt*turn);
            }

            // Carry the barrel parallel to the inside face below the sill.
            public void Tuck(Figure f)
            {
                if (Tall==null) return;
                var prop=Bones[^1];
                var normal=f.TuckNormal;
                var along=Vector3.Cross(Vector3.up,normal)*Tall.Side;
                var goal=f.DisplayPoint+normal*(.24f*f.Stature);
                FoldWeapon(prop,(Bones[5],Bones[6],Bones[7]),(Bones[9],Bones[10],Bones[11]),Tall.LeftGrip,goal,along,f.TuckWeight,atSill:true);
            }

            public Vector3 Mouth(Figure f) => Bones[3].position+
                f.Body.rotation*new Vector3(0,.014f,-.125f)*f.Stature;

            public Vector3 SmokeHand(Figure f)
            {
                var side=Mathf.Sign(Vector3.Dot(Bones[5].position-Bones[2].position,f.Body.right));
                var offset=Vector3.Lerp(new Vector3(side*.29f,-.39f,-.12f),
                    new Vector3(side*.035f,-.025f,-.045f),f.SmokePull);
                return Mouth(f)+f.Body.rotation*offset*f.Stature;
            }

            void Hold(Figure f,int arm,Vector3 target)
            {
                var elbow=Bones[arm+1];
                var tip=Reach.Glove(elbow,Bones[arm+2]);
                float gap=(tip-target).sqrMagnitude/(f.Stature*f.Stature);
                if (gap<.000004f) return;
                float pull=f.MotionDetail.Detail*GripContact(gap);
                if (pull>0) FitChain(Bones[arm],elbow,tip,Vector3.Lerp(tip,target,pull));
            }

            // In figure space +Y is up, -Z is forward. Applying offsets in
            // that frame avoids assuming identical bind axes on every bone.
            void ReactUpper(Figure f)
            {
                var h=f.Hit;
                var frame=f.Body.rotation;
                var inverse=Quaternion.Inverse(frame);
                // A raised watch supports the weapon even before a target is acquired.
                float free=1-Mathf.Max(f.ReachWeight,f.WindowBlend ? f.Rise : 0);
                float guard=h.Guard*free*(1-h.Contact)*(LevelTake(f.ClipName) ? 1-f.Clip.weight : 1);
                if (f.Helping || f.Hit.Fallen || TaskPose(f.ClipName) || f.ClipName is "Throw" or "Carry" or "Drag" or "Dive" or "Crawl")
                    guard=0;
                float upright=guard*(1-f.Flat);
                float load=FreeStride(f.ClipName) ? .5f-.5f*WeightSide(f.ClipName,f.Clip.normalizedTime) : 0;
                float shock=h.Shock*(1-.85f*f.Flat);
                float sway=h.Side*10*shock+h.GuardSide*guard*(9+6*load+4*h.Twitch);
                float fold=upright*(17+4*h.Breath+7*load)+shock*(4+8*h.Surge);
                Offset(0,-fold*.6f,0,-sway*.65f);
                Offset(1,-fold*.4f,h.GuardSide*guard*9,-sway*.35f);
                Offset(2,-guard*8-shock*4,0,-h.Side*h.Nod*.55f);
                Offset(3,-h.Nod*(.25f+.95f*h.Surge)-guard*(7+6*h.Twitch),h.Side*h.Nod*.6f,-h.Side*h.Nod*.5f);
                // Keep the firing hand on the weapon and both elbows available
                // for crawling. Only the support hand guards an upright wound.
                if (upright>0 && !f.WindowBlend)
                {
                    var target=h.HeadWound ? Bones[3].TransformPoint(.15f,.08f,-.08f) :
                        Bones[1].TransformPoint(.064f*h.GuardSide,-.08f,-ChestDepth(f.Person.Load)-.042f);
                    Grip(Bones,5,target,upright);
                }

                void Offset(int i,float x,float y,float z)
                {
                    if (x==0 && y==0 && z==0) return;
                    var bone=Bones[i];
                    bone.rotation=frame*Quaternion.Euler(x,y,z)*inverse*bone.rotation;
                }
            }

            public void Restore()
            {
                if (saved==0 || !Bones[0]) return;
                if (shifted) hips.SetLocalPositionAndRotation(pelvis,pelvisTurn);
                for (int i=0,end=Mathf.Min(saved,Bones.Length-1);i<end;i++)
                {
                    if (swinging && (i==4 || i==8))
                        Bones[i].SetLocalPositionAndRotation(i==4 ? leftBase : rightBase,before[i]);
                    else Bones[i].localRotation=before[i];
                }
                if (saved==Bones.Length) Bones[^1].SetLocalPositionAndRotation(position,before[^1]);
                if (masked) Passenger.localScale=folded;
                ArmRest=default;
                saved=0;
            }
        }

        internal void FitFeet()
        {
            // Loading and replay yields can leave the late callback running
            // without a new Display to restore and sample the previous pose.
            if (!posePending) return;
            posePending=false;
            long lateStart=pendingFrame ? Timings.Cpu : 0;
            if (contactBlend>0) contactScenery.Sync(game.Map);
            foreach (var f in gesturing)
            {
                if (!f.Body || !f.Shown) continue;
                if (f.Contact.Detail>0)
                {
                    f.Contact.FindBags(f,this);
                    if (f.SampleWeight>.13f && f.SampleWeight<Battlefield.TrenchFloor && f.LastRoom<0 &&
                        f.Speed>.12f && FreeStride(f.ClipName) && !HeldContact(f) && f.Left.Valid && f.Right.Valid)
                    {
                        float bodyY=f.Body.position.y;
                        f.Feet.Shift.y-=Mathf.Max(f.Left.Descent(f,bodyY),f.Right.Descent(f,bodyY))*f.Contact.Detail;
                    }
                }
                f.Upper.Apply(f);
                if (f.Hit.Fallen || f.Hit.Contact>0 || f.Shouldered) continue;
                // Constrain the complete visible bend after terrain and
                // gestures, before a hand or a knee takes weight.
                if (f.Contact.Detail>0) f.Contact.Balance(f,this);
                LimitPosture(f.Upper.Bones);
                if (f.Releasing && f.ReachWeight<1) f.Upper.QuickShot(f);
                if (f.TuckWeight>0) f.Upper.Tuck(f);
            }
            int frame=Time.frameCount;
            foreach (var f in grounded)
            {
                if (!f.Body || !f.Shown || f.CarryHidden || !f.Animation.isPlaying) continue;
                bool held=HeldContact(f);
                if ((f.Hit.Fallen || f.Hit.Contact>0) && f.Upper.Valid && f.Fall.Fit(f,game.Map,held))
                {
                    if (f.Hit.Fallen && !held && f.Transfer<.28f && f.LastRoom<0)
                        BodyContact(f);
                    if (groundBlend>0 && f.Transfer<.28f)
                        f.Fall.Shade(f,effects,groundBlend*f.Opacity*(f.Hit.Fallen ? 1 : f.Hit.Contact)*(1-f.Transfer/.28f));
                    continue;
                }
                if (f.Contact.Detail>0 && f.Contact.Arms && f.Upper.Valid) f.Contact.Fit(f,this);
                Leg.FitPair(f,game.Map,groundBlend,held,frame);
                if (f.Contact.Detail>0)
                {
                    if (f.Fall.Surface.Enclosed)
                    {
                        f.Left.ClearWall(f);
                        f.Right.ClearWall(f);
                    }
                    ShadeSupport(f,f.OnBank && !held);
                }
                if (f.Action.Pending!=Beat.None) OnContact(f);
            }
            FitRescues();
            // Carrying fits both extremities at full length. Close the
            // garment only once that last pose has been applied.
            DrawLosses();
            var owner=pendingFrame;
            pendingFrame=null;
            bool current=owner && owner.View==this;
            if (current) owner.RenderDepartures();
            effects.DrawContacts();
            Foley?.Flush();
            if (current) owner.FinishFrame(lateStart);
        }

        internal void DrawLosses()
        {
            foreach (var f in grounded)
                if (f.Hit.Dead && f.Hit.Loss!=LostLimb.None && f.Shown && !f.CarryHidden && f.Animation.isPlaying)
                    f.Fall.DrawLoss(f,this);
        }

        sealed class Leg
        {
            public readonly Transform pelvis,hip,knee,boot,toe;
            readonly bool right;
            Quaternion thighPose,shinPose,bootPose,toePose;
            Vector2 plant;
            Vector3 strideEnd;
            Quaternion strideTurn,plantTurn;
            int plantedAt=-2, sampledAt=-2;
            bool corrected,rolled;
            public bool Valid => hip && knee && boot;

            public Leg(Transform thigh,Transform shin,Transform foot,bool right)
            {
                this.right=right;
                if (!thigh || !foot || !shin || foot.parent!=shin || shin.parent!=thigh) return;
                hip=thigh;
                pelvis=thigh.parent;
                knee=shin;
                boot=foot;
                if (boot.childCount>0) toe=boot.GetChild(0);
            }

            // Never feed the corrected pose back into a paused or culled animation.
            public void Restore()
            {
                if (!corrected || !Valid) return;
                hip.localRotation=thighPose;
                knee.localRotation=shinPose;
                boot.localRotation=bootPose;
                if (rolled) toe.localRotation=toePose;
                corrected=rolled=false;
            }

            public void Save()
            {
                if (corrected) return;
                thighPose=hip.localRotation;
                shinPose=knee.localRotation;
                bootPose=boot.localRotation;
                corrected=true;
            }

            // Interpolating two planted poses in local bone space swings the
            // ankle in an arc below the ground, especially kneel <-> prone.
            // Fit the intermediate pose to the figure's floor, including a
            // tipped shoe. Never move the root or overwrite the authored take.
            public void Support(Figure f,float detail,Vector3 up,float floor)
            {
                if (corrected) return;
                plantedAt=-2;
                boot.GetPositionAndRotation(out var ankle,out var bootTurn);
                float scale=f.Stature;
                float roll=toe ? Mathf.Clamp01((Vector3.Dot(ankle-toe.position,up)/scale-.059f)/.067f) : 0;
                float lift=floor+(.095f+.108f*roll)*scale-Vector3.Dot(ankle,up);
                float pad=floor+.105f*scale;
                if (f.Contact.Detail>0)
                {
                    // A trailing boot is balanced on its toe. Measure both
                    // edges, preserving clearance during the leg's recovery.
                    var ground=f.Fall.Surface;
                    float weight=f.Contact.Detail;
                    var joint=knee.position;
                    var pos=joint;
                    var normal=ground.Normal(pos,.13f);
                    var goal=ground.Inside(ankle,.098f*scale);
                    var turn=Quaternion.FromToRotation(up,ground.Normal(goal,.14f));
                    var rotation=Quaternion.RotateTowards(Quaternion.identity,turn,14*weight)*bootTurn;
                    float air=Mathf.Max(0,-lift-.004f);
                    goal.y=ground.Sole(toe,rotation,goal,scale)+air;
                    goal=ankle+Vector3.ClampMagnitude(goal-ankle,.16f);
                    var fallback=ankle+up*Mathf.Max(0,lift);
                    goal=Vector3.Lerp(fallback,goal,weight);
                    float load=right ? f.Contact.Knee*weight : 0;
                    pos.y=ground.Floor(pos);
                    float clearance=Vector3.Dot(pos,normal)+scale*Mathf.Lerp(.105f,.118f,load);
                    float rest=load*(1-Mathf.SmoothStep(0,1,(Vector3.Dot(joint,normal)-clearance)/.056f));
                    Save();
                    if (FitChain(hip,knee,ankle,goal,normal,clearance,weight,rest:rest,leg:true)) boot.rotation=rotation;
                    return;
                }
                if (lift<=0 && Vector3.Dot(knee.position,up)>=pad) return;
                Solve(ankle,ankle+up*(Mathf.Max(0,lift)*detail),bootTurn,up,pad,detail);
            }

            // Keep the actual post and planted sole. A forward knee can
            // still cross the plaster as the guard rises or looks sideways.
            public void ClearWall(Figure f)
            {
                var room=f.Fall.Surface;
                float scale=f.Stature;
                boot.GetPositionAndRotation(out var ankle,out var rotation);
                var goal=room.Inside(ankle,.105f*scale);
                if (toe)
                {
                    toe.GetPositionAndRotation(out var tip,out var turn);
                    var cap=goal+(tip-ankle)+(turn*Vector3.up)*(.08f*scale);
                    goal+=room.Inside(cap,.064f*scale)-cap;
                }
                if (goal!=ankle)
                {
                    Save();
                    if (FitChain(hip,knee,ankle,goal,leg:true)) boot.rotation=rotation;
                }
                var joint=knee.position;
                var pad=room.Inside(joint,.118f*scale);
                var inward=(pad-joint).normalized;
                if (inward==Vector3.zero) return;
                Save();
                // The bend plane is ambiguous when looking square at the wall.
                var side=Vector3.Cross(inward,Vector3.up);
                var thigh=hip.position;
                var pole=joint-thigh+side*(.012f*Mathf.Sign(Vector3.Dot(thigh-pelvis.position,side)));
                if (goal!=ankle) ankle=boot.position;
                if (FitChain(hip,knee,ankle,ankle,inward,Vector3.Dot(inward,pad),1,pole,leg:true))
                    boot.rotation=rotation;
            }

            // Leave a little bend at full extension. The shift is applied once
            // to the hips and removed again from both world-space foot goals.
            float ReachLimit(Vector3 thigh,Vector3 ankle)
            {
                var joint=knee.position;
                return (thigh-joint).magnitude+(joint-ankle).magnitude-.009f;
            }

            public float Descent(Figure f,float bodyY)
            {
                var at=boot.position;
                float air=at.y-bodyY-.095f*f.Stature;
                if (air>=.105f) return 0;
                float floor=f.Fall.Surface.WalkFloor(at,out _);
                float drop=bodyY-floor;
                if (drop<=0) return 0;
                var thigh=hip.position;
                var delta=thigh+f.Feet.Shift-at;
                float length=ReachLimit(thigh,at);
                float vertical=Mathf.Sqrt(Mathf.Max(0,length*length-delta.Ground().sqrMagnitude));
                return Mathf.Clamp(delta.y+drop-vertical,0,.16f*f.Stature)*
                    Mathf.SmoothStep(1,0,Mathf.InverseLerp(.018f,.105f,air));
            }

            // Match the heel and toe arcs in Art/rig.py step. A side step
            // lands flatter; a back step loads the toe before the heel.
            static float RockHeight(float angle)
            {
                if (angle>0) return .084f*Mathf.Sin(angle)+.095f*(Mathf.Cos(angle)-1);
                float tip=.36f*angle;
                return -.112f*Mathf.Sin(angle)+.059f*(Mathf.Cos(angle)-1)
                    -.084f*Mathf.Sin(tip)+.036f*(Mathf.Cos(tip)-1);
            }

            // Sample after the contact pass has shifted the hips. Solving one
            // leg rotates only its own joints, leaving this frame valid for both.
            readonly struct StrideSample
            {
                public readonly Vector3 Origin, Hips, Across;
                public readonly bool Terrain, Free, Timed;
                public readonly float Time, Weight, Forward, Roll;

                public StrideSample(Figure f,Vector3 origin)
                {
                    Origin=origin;
                    Hips=f.Left.pelvis.position;
                    Across=f.Bearing*Vector3.right;
                    Terrain=f.LastRoom<0 && f.SampleWeight<.1f;
                    Free=FreeStride(f.ClipName);
                    bool walk=f.ClipName is "Walk" or "CrouchWalk";
                    Forward=walk ? Mathf.InverseLerp(.78f,1,Vector3.Dot(f.Feet.Course,f.Bearing*Vector3.back)) : 0;
                    Roll=walk || f.Feet.Steering ? f.Feet.SoleRoll(f) : 1;
                    Timed=Forward>0 || Free && !f.Feet.Steering;
                    Time=Timed ? f.Clip.normalizedTime : 0;
                    Weight=Timed ? f.Clip.weight : 0;
                }
            }

            public static void FitPair(Figure f,Battlefield map,float blend,bool held,int frame)
            {
                // Stairs and vaults can already own both legs.
                if (f.Left.corrected && f.Right.corrected) return;
                bool support=f.Flat>0 || LevelTake(f.ClipName) && !f.Feet.Steering && !f.Feet.Pivoting;
                bool brace=support || f.Contact.Knee>.5f && !f.Feet.Steering;
                Vector3 origin,up=default;
                if (brace)
                {
                    f.Body.GetPositionAndRotation(out origin,out var turn);
                    up=turn*Vector3.up;
                }
                else origin=f.Body.position;
                if (!support)
                {
                    var sample=new StrideSample(f,origin);
                    f.Left.Fit(f,map,sample,blend,held,frame);
                    if (!brace) f.Right.Fit(f,map,sample,blend,held,frame);
                }
                if (brace)
                {
                    float floor=Vector3.Dot(origin,up);
                    if (support) f.Left.Support(f,blend,up,floor);
                    f.Right.Support(f,blend,up,floor);
                }
            }

            void Roll(Figure f,Vector3 ankle,Quaternion bootTurn,float factor,float push,ref Vector3 goal,ref Quaternion rotation)
            {
                var span=toe.position-ankle;
                var across=Vector3.Cross(span,Vector3.up);
                float angle=Mathf.Atan2(span.y,across.magnitude)+Mathf.Atan2(.059f,.112f);
                if (Mathf.Abs(angle)<.002f && push==0 || across.sqrMagnitude<.000001f) return;
                float next=angle*factor-push;
                goal.y+=(RockHeight(next)-RockHeight(angle))*f.Stature;
                var local=Quaternion.Inverse(bootTurn)*across.normalized;
                rotation*=Quaternion.AngleAxis((next-angle)*Mathf.Rad2Deg,local);
                float flex=.64f*(Mathf.Min(0,angle)-Mathf.Min(0,next));
                if (flex==0) return;
                Save();
                rolled=true;
                toePose=toe.localRotation;
                toe.localRotation=Quaternion.AngleAxis(flex*Mathf.Rad2Deg,local)*toePose;
            }

            // A fading contact must not follow new boards laid out of sight.
            float swingFloor;
            Vector3 landing;
            bool tread;

            // A planted boot at squad zoom keeps the same three terrain samples.
            // Cache only the slope and floor. Its load and rotation still change.
            int slopeRevision=-1;
            Vector2 slopePoint;
            float slopeFloor;
            Quaternion slopeTurn;

            float StrideFloor(Battlefield map,Vector2 at,bool detailed)
            {
                if (detailed) return map.Natural(at);
                int revision=map.GroundVersion;
                if (slopeRevision==revision && slopePoint.Equals(at)) return slopeFloor;
                slopeRevision=revision;
                slopePoint=at;
                slopeFloor=map.Natural(at);
                float dx=slopeFloor-map.Natural(at+Vector2.right*.18f);
                float dz=slopeFloor-map.Natural(at+Vector2.up*.18f);
                slopeTurn=Quaternion.FromToRotation(Vector3.up,new Vector3(dx,.18f,dz).normalized);
                return slopeFloor;
            }

            void Fit(Figure f,Battlefield map,in StrideSample stride,float blend,bool held,int frame)
            {
                if (corrected) return;
                boot.GetPositionAndRotation(out var ankle,out var bootTurn);
                var origin=stride.Origin;
                var goal=ankle;
                var rotation=bootTurn;
                // Measure handedness in the imported rig; clip phase stays
                // tied to the named boot even if the model axes are mirrored.
                var thigh=hip.position;
                var center=ReferenceEquals(pelvis,f.Left.pelvis) ? stride.Hips : pelvis.position;
                float side=Mathf.Sign(Vector3.Dot(thigh-center,stride.Across));
                bool stepping=f.Feet.Place(f,right,side,ref goal,ref rotation,origin);
                float t=stride.Timed ? Mathf.Repeat(stride.Time+(right ? .5f : 0),1) : 0;
                float stance=stride.Timed ? StanceTime(f.ClipName,right) : 0;
                float push=stride.Forward>0 ?
                    .094f*Stroke(t/stance,.61f,.95f,1,1.25f)*stride.Forward*stride.Weight*f.Contact.Detail : 0;
                if ((stride.Roll<=.99f || push!=0) && toe)
                    Roll(f,ankle,bootTurn,stride.Roll,push,ref goal,ref rotation);
                // Remember the outgoing boot in world space, before slope
                // correction. The next pass fits the slope exactly once.
                bool gather=f.Feet.Stop.Active && (sampledAt==frame-1 || f.Feet.Frozen && sampledAt>=0);
                sampledAt=frame;
                if (gather) f.Feet.Stop.Place(right,f.Stature,strideEnd,strideTurn,ref goal,ref rotation);
                else
                {
                    strideEnd=goal;
                    strideTurn=rotation;
                }
                if (blend<=0 && !stepping) { plantedAt=-2; return; }
                float sole=.095f*f.Stature;
                float clearance=goal.y-origin.y-sole;
                float load=1, recovery=0;
                if (f.Feet.Steering)
                {
                    load=f.Feet.SolePin(right);
                    recovery=f.Feet.RecoveryHeight(right);
                }
                else if (stride.Free)
                {
                    load=SoleLoad(t,stance);
                    recovery=Recovery(t,stance)*stride.Weight;
                }
                if (recovery>0 && clearance<recovery*f.Stature)
                {
                    clearance=recovery*f.Stature;
                    goal.y=origin.y+sole+clearance;
                }
                var ground=f.Fall.Surface;
                bool bank=f.OnBank;
                // A boot in mid-swing can already be below the next patch
                // of rising ground. Compare against the bank before culling it.
                bool swingTread=false;
                if (bank && !held) swingFloor=ground.WalkFloor(goal,out swingTread);
                float air=bank ? Mathf.Min(clearance,goal.y-sole-swingFloor) : clearance;
                if (blend<=0 || air>.105f || clearance<-.12f)
                {
                    plantedAt=-2;
                    if (stepping || rolled) Solve(ankle,goal,rotation,Vector3.up,origin.y,0);
                    return;
                }
                var at=goal.Ground();
                // The pivot already has a world anchor. For a walking foot
                // ease the pin away as the heel lifts, rather than snapping it
                // back to the clip on the first frame the foot leaves the dirt.
                // At walking pace the deceleration blend can unload a foot
                // before the heel lifts. Keep friction until it leaves the ground.
                if (f.Feet.Steering && f.Feet.Drive.Speed<1.6f)
                    load=Mathf.Max(load,(1-Mathf.SmoothStep(0,1,f.Feet.Drive.Speed/1.6f))*
                        (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.015f,.052f,air))));
                float pin=load*(1-Mathf.SmoothStep(0,1,(clearance-.011f)/.052f));
                float reach=stride.Free ? .116f*f.Stature : .065f;
                if (f.Feet.Steering)
                {
                    // In a fast reversal the turning hip sweeps a wider arc
                    // over the same footprint. Absorb it through the knee
                    // until toe-off, without allowing the legs to cross.
                    float turn=Mathf.InverseLerp(90,270,Mathf.Abs(f.Feet.Rate));
                    reach=Mathf.Lerp(.116f,.21f,Mathf.Max(turn,f.Feet.Drive.Curve))*f.Stature;
                }
                bool consecutive=plantedAt==frame-1 || f.Feet.Frozen && plantedAt>=0;
                if (!consecutive || !f.Feet.Continuous || pin<=0 || f.Feet.Swinging(right) || gather)
                {
                    plant=at;
                    plantTurn=rotation;
                }
                else
                {
                    var slip=Vector2.ClampMagnitude(plant-at,reach);
                    if (stepping)
                    {
                        var outside=stride.Across.Ground()*side;
                        // A runner can pass directly over the loaded foot
                        // on a curve. Keep a wider lane for side steps.
                        // Let the hip cross the planted foot while sprinting.
                        float drive=Mathf.InverseLerp(3,5,f.Feet.Drive.Speed);
                        float lane=.087f-.053f*Mathf.Max(f.Feet.Drive.Curve,drive*pin);
                        float room=Vector2.Dot(at-origin.Ground(),outside)-lane*f.Stature;
                        slip+=outside*Mathf.Max(0,-Vector2.Dot(slip,outside)-Mathf.Max(0,room));
                    }
                    if (f.Feet.Steering || f.Feet.Pivoting)
                    {
                        // Lock yaw through the flat part of stance without
                        // cancelling heel roll, toe-off or the terrain tilt.
                        var turn=plantTurn*Quaternion.Inverse(rotation);
                        float yaw=Mathf.DeltaAngle(0,2*Mathf.Rad2Deg*Mathf.Atan2(turn.y,turn.w));
                        rotation=Quaternion.AngleAxis(Mathf.Clamp(yaw,-38,38)*pin*blend,Vector3.up)*rotation;
                    }
                    // Start the next frame from the contact we actually
                    // showed, not an earlier point out in front of the heel.
                    if (!f.Feet.Frozen) plant=at+slip*pin;
                }
                plantedAt=frame;
                float contact=blend*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.018f,.105f,air)));
                var sample=plant;
                if (!gather)
                {
                    strideEnd=sample.World(goal.y);
                    strideTurn=rotation;
                }
                bool detailed=f.Contact.Detail>0;
                float floor=stride.Terrain ? StrideFloor(map,sample,detailed) : origin.y;
                var target=sample.World(floor+sole+Mathf.Max(0,clearance));
                if (detailed)
                {
                    if (!held)
                    {
                        landing=ground.Inside(target,.105f*f.Stature);
                        // WalkFloor samples only XZ. A pinned or wall-adjusted boot can land elsewhere.
                        if (bank && landing.x==goal.x && landing.z==goal.z)
                        {
                            landing.y=swingFloor;
                            tread=swingTread;
                        }
                        else landing.y=ground.WalkFloor(landing,out tread);
                        if (bank && landing.y<origin.y && Vector3.Dot(landing-thigh,f.Feet.Course)>0)
                            ShortenLanding(f,ground,sole+Mathf.Max(0,air),thigh,ankle);
                    }
                    floor=Mathf.Lerp(floor,landing.y,f.Contact.Detail);
                    target=Vector3.Lerp(target,landing,f.Contact.Detail);
                    target.y=floor+sole+Mathf.Max(0,air);
                }
                if (bank) reach=Mathf.Max(reach,.32f*f.Contact.Detail);
                target=goal+Vector3.ClampMagnitude(target-goal,Mathf.Max(.125f,reach))*contact;

                if (detailed)
                {
                    var slope=tread ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up,ground.Normal(target,.14f));
                    rotation=Quaternion.RotateTowards(Quaternion.identity,slope,14*contact)*rotation;
                }
                else if (stride.Terrain)
                    rotation=Quaternion.RotateTowards(Quaternion.identity,slopeTurn,14*contact)*rotation;
                Solve(ankle,target,rotation,Vector3.up,floor+.105f*f.Stature,contact);
            }

            // Shorten only the downhill lead step, leaving the rear boot planted.
            void ShortenLanding(Figure f,LandingSurface ground,float clearance,Vector3 thigh,Vector3 ankle)
            {
                var over=thigh.Ground();
                float height=thigh.y-landing.y-clearance;
                float length=ReachLimit(thigh,ankle);
                float span=Mathf.Sqrt(Mathf.Max(0,length*length-height*height));
                var step=landing.Ground()-over;
                if (step.sqrMagnitude<=span*span) return;
                landing=(over+step.normalized*span).World(landing.y);
                landing.y=ground.WalkFloor(landing,out tread);
                if (!f.Feet.Frozen) plant=landing.Ground();
            }

            void Solve(Vector3 ankle,Vector3 target,Quaternion rotation,Vector3 up,float pad,float contact)
            {
                Save();
                if (FitChain(hip,knee,ankle,target,up,pad,contact,leg:true)) boot.rotation=rotation;
            }
        }

        // Metres per second at authored scale (Art/rig.py GAIT and CRAWL_SPEED).
        static float GaitSpeed(string clip) => clip switch
        {
            "Walk"=>1.36f, "Run"=>3.01f, "Limp"=>1.21f, "Scramble"=>3.41f,
            "Sprint"=>5.15f, "CrouchWalk"=>1.06f, "Carry"=>1.12f, "Drag"=>.77f,
            "Crawl"=>.58f, _=>0
        };

        static bool GroundPose(string clip) => clip is "Down" or "Dead" or "Prone" or "ProneAim" or "Crawl" or "Dive";
        static bool TaskPose(string clip) => clip is "Help" or "Work" or "Build" or "Dig";

        // Legacy CrossFade keeps advancing in real time even at state.speed=0.
        // Own the weights on the field clock, including every outgoing take.
        sealed class PoseBlend
        {
            struct Source
            {
                public AnimationState State;
                public string Name;
                public float Start, Rate;
            }
            readonly List<Source> active=new List<Source>(4);
            float elapsed,duration;
            bool settled;

            public void Finish() => duration=0;

            public bool HasClip(string name)
            {
                foreach (var source in active) if (source.Name==name) return true;
                return false;
            }

            void Include(AnimationState state,string name)
            {
                if (HasClip(name)) return;
                state.enabled=true;
                state.speed=0;
                state.weight=0;
                active.Add(new Source { State=state, Name=name });
            }

            public void Begin(Figure f,float seconds,bool freeze=false)
            {
                elapsed=0;
                duration=f.Placed && active.Count>0 ? seconds : 0;
                for (int i=0;i<active.Count;i++)
                {
                    var source=active[i];
                    if (freeze) source.Rate=0;
                    else if (settled) source.Rate=f.Pace;
                    source.Start=source.State.weight;
                    active[i]=source;
                }
                settled=false;
                Include(f.Clip,f.ClipName);
                if (f.WindowBlend) { Include(f.High,"KneelAim"); Include(f.Lift,"Aim"); }
            }

            // A faster outgoing cycle can lap the incoming one during a
            // crossfade. Keep both hips on the same clock through the blend.
            static float BlendRate(Figure f,Source source,float gait) =>
                FreeStride(f.ClipName) && FreeStride(source.Name) ?
                    f.Pace*source.State.length/f.Clip.length : StrideRate(f,gait);

            public void Strides(Figure f)
            {
                foreach (var source in active)
                {
                    if (!FreeStride(source.Name)) continue;
                    var state=source.State;
                    float rate=state==f.Clip ? f.Pace : BlendRate(f,source,GaitSpeed(source.Name));
                    float period=Mathf.Min(1.1f,state.length/Mathf.Max(.01f,rate));
                    f.Feet.Stride(source.Name,state.normalizedTime,period,state.weight);
                }
            }

            public float WeightTransfer(Figure f)
            {
                if (settled) return GaitSpeed(f.ClipName)>0 ? WeightSide(f.ClipName,f.Clip.normalizedTime) : 0;
                float shift=0;
                foreach (var source in active)
                    if (GaitSpeed(source.Name)>0)
                        shift+=source.State.weight*WeightSide(source.Name,source.State.normalizedTime);
                return shift;
            }

            public void Advance(Figure f,float dt)
            {
                // A settled single take only needs its clock. Begin captures
                // its outgoing rate before Walk assigns the new pace.
                if (settled)
                {
                    if (dt>0) f.Clip.time+=f.Pace*dt;
                    return;
                }
                elapsed=f.Placed ? elapsed+dt : duration;
                float t=duration>0 ? Mathf.SmoothStep(0,1,elapsed/duration) : 1;
                f.Flat=0;
                for (int i=active.Count-1;i>=0;i--)
                {
                    var source=active[i];
                    var state=source.State;
                    bool current=source.Name==f.ClipName || f.WindowBlend && (source.Name is "KneelAim" or "Aim");
                    if (!current && t>=1)
                    {
                        state.weight=0;
                        state.enabled=false;
                        active.RemoveAt(i);
                        continue;
                    }
                    if (current)
                    {
                        source.Rate=f.Pace;
                        active[i]=source;
                    }
                    float goal=!current ? 0 : !f.WindowBlend ? 1 : source.Name=="Crouch" ? 1-f.Rise :
                        source.Name=="KneelAim" ? f.Rise-f.Standing : f.Standing;
                    float weight=Mathf.Lerp(source.Start,goal,t);
                    state.weight=weight;
                    // The renderer can run much faster or slower than a field
                    // step. Advance exactly once, including outgoing gaits.
                    if (dt>0 && source.Rate!=0)
                    {
                        // Keep both support feet on the same distance clock
                        // when a loaded walk starts, stops or changes stride.
                        float gait=current ? 0 : GaitSpeed(source.Name);
                        state.time+=(gait>0 ? BlendRate(f,source,gait) : source.Rate)*dt;
                    }
                    if (LevelTake(source.Name))
                    {
                        float depth=source.Name=="Lower" ? state.normalizedTime : 1-state.normalizedTime;
                        f.Flat+=weight*Mathf.SmoothStep(0,1,(depth-KneeDepth)/.52f);
                    }
                    else if (source.Name=="Dive") f.Flat+=weight*Mathf.SmoothStep(0,1,state.normalizedTime/.76f);
                    else if (GroundPose(source.Name)) f.Flat+=weight;
                }
                f.Flat=Mathf.Clamp01(f.Flat);
                settled=t>=1 && !f.WindowBlend && f.ClipName!="Dive" && !LevelTake(f.ClipName);
            }
        }

        static float Transition(string from,string to,bool leavingWindow)
        {
            if (to is "Dive" or "Throw" or "Vault") return .14f;
            if (GroundPose(from)!=GroundPose(to)) return GroundPose(to) ? .51f : .63f;
            if (from is "Help" or "Carry" or "Drag" || to is "Help" or "Carry" or "Drag") return .36f;
            if (from is "Crouch" or "KneelAim" || to is "Crouch" or "KneelAim") return .33f;
            if (leavingWindow || TaskPose(from) || TaskPose(to)) return .28f;
            if (to=="Stand" || from=="Stand") return .24f;
            return .16f;
        }

        void FitGround(Figure f,Vector2 point,bool outdoors,float contact)
        {
            ref var h=ref f.Hit;
            if (outdoors && (!f.Placed || f.GroundTilt.w==0 || h.TerrainStamp!=game.Map.Cuts.Count || !h.TerrainPoint.Equals(point)))
            {
                h.TerrainStamp=game.Map.Cuts.Count;
                h.TerrainPoint=point;
                var x=Vector2.right*.64f;
                var z=Vector2.up*.64f;
                var map=game.Map;
                var normal=new Vector3(map.Elevation(point-x)-map.Elevation(point+x),1.28f,
                    map.Elevation(point-z)-map.Elevation(point+z));
                f.GroundTilt=Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(Vector3.up,normal.normalized),23);
            }
            if (!outdoors) { f.GroundTilt=Quaternion.identity; h.TerrainStamp=-1; }
            f.Body.rotation=Quaternion.Slerp(Quaternion.identity,f.GroundTilt,contact)*f.Body.rotation;
        }

        void Collapse(Figure f)
        {
            ref var h=ref f.Hit;
            // Only an angular reference for twist and joint limits. The fall
            // solver owns translation, support and limb placement for both
            // health states, including when a patient dies on the ground.
            string take=h.FaceDown ? "Prone" : "Dead";
            if (f.ClipName!=take || !f.Placed || f.WindowBlend || (f.Pace!=0 && take=="Prone"))
            {
                f.WindowBlend=false;
                f.ClipName=take;
                f.Clip=f.Animation[take];
                f.Blend.Begin(f,h.Duration,true);
            }
            f.PendingPose=null;
            f.Striding=false;
            f.VaultUntil=f.Pace=0;
            f.Clip.normalizedTime=h.FaceDown ? f.Phase : 1;
        }

        static float StrideRate(Figure f,float gait) => Mathf.Clamp(f.Feet.Drive.Speed/(gait*f.Stature),0,1.85f);

        void Walk(Figure f,in Motion pose,Quaternion heading,float phase,float dt,bool signal,
            Vector2 point,float height,bool window,BearingStyle style,Role role,bool returning)
        {
            var duty=pose.Pose;
            var health=pose.Health;
            f.Speed=f.Hit.Fallen ? pose.Speed : f.Feet.Drive.Speed;
            f.QuietSteps=pose.QuietSteps;
            float gaitSpeed=f.Feet.Drive.Gait;
            bool moving = f.Speed > .22f;
            bool trench = !pose.Indoors && f.SampleWeight>1.09f;
            bool peeking=Skirmish.Peeking(pose,trench,moving);
            f.Peek=Mathf.MoveTowards(f.Peek,peeking?1:0,dt*(peeking?6:4));
            bool continuous=returning || f.Placed && (point-f.Point).sqrMagnitude<MaxStepSquared;
            float travel=VerticalTravel(continuous,dt,f.Speed);
            float cut=pose.Indoors || f.Hit.Fallen ? 0 : f.SampleWeight;
            height=f.Fall.Surface.WalkHeight(game.Map,point.World(height),cut,f.DisplayPoint.y,travel,land.Trenches);
            if (moving && !trench && !pose.Indoors && !pose.Diving && !pose.Aiming && f.Flat<.1f && pose.Stance!=Stance.Prone &&
                duty != Duty.Carrying && health == Condition.Fit && phase>f.VaultUntil+.65f
                && game.Map.CrossesRail(point,(heading*Vector3.back).Ground()))
                f.VaultUntil = phase+.807f;
            bool down=f.Hit.Fallen;
            bool resting=duty is Duty.SeekingShelter or Duty.Resting or Duty.Recovering || pose.Vigil==Vigil.Resting;
            // Give both meshes the same lean even outside the range of
            // individual spine and shoulder corrections.
            var tilt=Quaternion.identity;
            if (!window && !down && !pose.Throwing && pose.Stance!=Stance.Prone && !LevelTake(f.ClipName) && moving)
            {
                var bend=Quaternion.Inverse(heading)*f.Feet.Drive.Bend.World(0);
                float roll=Mathf.Clamp(f.Feet.Rate/240,-1,1)*Mathf.Min(2.5f,f.Speed);
                tilt=Quaternion.Euler(4*bend.z,0,roll-4*bend.x);
            }
            f.Lean=f.Placed && !(down && f.Hit.Progress>=1) ?
                Quaternion.Slerp(f.Lean,tilt,1-Mathf.Exp(-14*dt)) : tilt;
            f.DisplayPoint=point.World(height);
            f.Body.SetPositionAndRotation(f.DisplayPoint,heading*f.Lean);
            if (down)
            {
                Collapse(f);
                return;
            }
            if (f.Hit.Contact>0) f.Hit.Contact=f.Placed ? Mathf.MoveTowards(f.Hit.Contact,0,dt/.74f) : 0;
            if (window)
            {
                // Blend compatible poses rather than repeatedly restarting a
                // full-body stand/crouch transition around a binary threshold.
                if (!f.WindowBlend)
                {
                    var low=f.Low ??= f.Animation["Crouch"];
                    var high=f.High ??= f.Animation["KneelAim"];
                    var lift=f.Lift ??= f.Animation["Aim"];
                    f.PendingPose=null;
                    f.Striding=false;
                    f.VaultUntil=0;
                    if (!low.enabled || low.weight==0) low.normalizedTime=f.Phase;
                    if (!high.enabled || high.weight==0) high.normalizedTime=f.Phase;
                    if (!lift.enabled || lift.weight==0) lift.normalizedTime=f.Phase;
                    f.WindowBlend=true;
                    f.Clip=low;
                    f.ClipName="Crouch";
                    f.Blend.Begin(f,f.Flat>.01f ? .63f : .24f);
                }
                f.Pace=.55f+f.Phase*.14f;
                return;
            }
            // Keep the active window states alive for the outgoing crossfade.
            bool leavingWindow=f.WindowBlend;
            f.WindowBlend=false;
            if (pose.Indoors || pose.Diving || pose.Throwing || pose.Stance==Stance.Prone || pose.Aiming ||
                f.Helping || duty==Duty.Working || resting || !moving) f.VaultUntil=0;
            // Only filter the gait choice; terrain, footprints and contact stay at the sampled position.
            f.Striding=f.Speed>(f.Placed && f.Striding ? .12f : .24f);
            moving=f.Striding;
            string take;
            float pace = 1.01f+f.Phase*.17f-style.Load*.23f+style.Drive*.092f;
            if (duty == Duty.Carrying) take = pose.Dragging ? "Drag" : "Carry";
            else if (pose.Diving) { take="Dive"; pace=1.25f; }
            else if (pose.Throwing) take="Throw";
            else if (phase < f.VaultUntil) { take = "Vault"; pace = 1; }
            else if (moving)
            {
                if (pose.Stance==Stance.Prone) take="Crawl";
                else if (health == Condition.Injured && !pose.Indoors && pose.Stance!=Stance.Crouch) take="Limp";
                else if (pose.Indoors) take="CrouchWalk";
                else if (pose.Stance==Stance.Crouch && (duty==Duty.SeekingShelter ||
                    gaitSpeed>(f.ClipName=="Scramble" ? 1.95f : 2.25f))) take="Scramble";
                else if (pose.Stance==Stance.Crouch || duty==Duty.Assisting) take="CrouchWalk";
                else if (gaitSpeed > (f.ClipName == "Sprint" ? 3.9f : 4.3f)) take="Sprint";
                else if (gaitSpeed > (f.ClipName == "Run" ? 1.69f : 1.94f)) take="Run";
                else take=trench || pose.Low ? "CrouchWalk" : "Walk";
            }
            else if (f.Helping) take="Help";
            else if (duty == Duty.Working) take=WorkTake(role,pose,f.Phase);
            else if (peeking || f.Peek>.44f && pose.Stance!=Stance.Prone) take="Aim";
            else if (pose.Aiming) take=pose.Stance==Stance.Prone ? "ProneAim" :
                pose.Low || pose.Stance==Stance.Crouch ? "KneelAim" : "Aim";
            else if (pose.Stance==Stance.Prone) take="Prone";
            else if (pose.Stance==Stance.Crouch || resting || pose.Low || pose.Indoors || health==Condition.Exhausted)
            {
                take="Crouch";
                if (resting || health==Condition.Exhausted) pace=.62f+f.Phase*.14f;
            }
            else if (!pose.Alert && !pose.Transferring && !f.Hit.Active &&
                (signal || duty==Duty.Waiting && pose.SmokeSeconds==0 && f.Feet.Continuous &&
                    health==Condition.Fit && f.MotionDetail.Signalling))
            {
                take="Signal";
                if (!signal) pace=1;
            }
            else take = "Stand";

            var previous=f.ClipName;
            if (!leavingWindow && ChangeLevel(f,take,pose,dt,style)) return;
            var state=previous==take ? f.Clip : f.Animation[take];
            if (state==null)
            {
                take=moving ? "Walk" : "Stand";
                state=f.Animation[take];
            }
            bool once=(leavingWindow || previous!=take) && state.wrapMode==WrapMode.ClampForever;
            // A brake needs an immediate landing. Keep the debounce for
            // work and small shuffles; never delay a fall or one-shot.
            if (f.Placed && !leavingWindow && previous!=null && previous!=take && !once &&
                previous is not ("Down" or "Carry" or "Drag") && duty!=Duty.Carrying &&
                !pose.Aiming && !LevelTake(previous) && f.Clip.wrapMode!=WrapMode.ClampForever)
            {
                if (f.PendingPose!=take) { f.PendingPose=take; f.PoseSince=phase; }
                bool step=moving ? pose.Speed>.5f : FreeStride(previous);
                float settle=TaskPose(take) ? .14f : step ? 0 :
                    moving || TaskPose(previous) ? .05f : .09f;
                if (phase-f.PoseSince<settle)
                {
                    float outgoing=GaitSpeed(previous);
                    if (outgoing>0) f.Pace=StrideRate(f,outgoing);
                    return;
                }
            }
            f.PendingPose=null;
            if (!f.Placed || leavingWindow || previous!=take)
            {
                float start = f.Placed && state.enabled && state.weight>0 ? state.normalizedTime :
                    take=="Dive" ? .86f*f.Flat : once || take=="Signal" ? 0 :
                    take is "Stand" or "Crouch" ? Mathf.Repeat(f.Phase+phase*pace/state.length,1) :
                    returning && moving && FreeStride(take) ? Mathf.Repeat(f.Distant.Cycle+Midstance(take),1) :
                    !f.Placed || !moving ? f.Phase :
                    GaitSpeed(previous)>0 ? MatchStride(previous,take,f.Clip.normalizedTime) :
                    // Individuals push off with a preferred foot; changes
                    // between gaits retain the existing support phase above.
                    f.Feet.Launch(f,take);
                float duration=Transition(previous,take,leavingWindow);
                if (FreeStride(take) && previous is "Stand" or "Signal" or "Aim")
                    duration=.164f+.044f*style.Load-.021f*style.Drive;
                if (f.Feet.Continuous && groundBlend>0 && FreeStride(previous) && RestFeet(take))
                {
                    bool kneel=Depth(take)==KneeDepth;
                    if (!kneel) duration=.17f+.057f*style.Load;
                    f.Feet.Stop.Begin(previous,f.Clip.normalizedTime,kneel,duration);
                }
                if (f.Hit.Contact>0 && !GroundPose(take) && !once)
                    duration=Mathf.Max(duration,.76f*f.Hit.Contact);
                // Changing stride or starting to aim halfway through a rise
                // must not collapse the remaining height into a short fade.
                if (!once || take=="Throw")
                    duration=Mathf.Max(duration,GroundPose(take) ? .51f*(1-f.Flat) : .63f*f.Flat);
                if (LevelTake(previous) && !once && (f.Depth==Depth(take) || moving))
                    duration=TaskPose(take) || moving ? .22f : .14f;
                f.Clip = state;
                f.ClipName = take;
                f.Blend.Begin(f,duration);
                state.normalizedTime = start;
            }
            if (take=="Throw")
            {
                state.normalizedTime=FieldEffects.ThrowPhase(game.Ticks+tickFraction,pose.ActionUntil);
                pace=0;
            }
            float gait=GaitSpeed(take);
            f.Pace=gait>0 ? f.Feet.Cadence(f,StrideRate(f,gait)) : pace;
        }

        public void Dispose()
        {
            if (posePass)
            {
                posePass.View=null;
                Object.Destroy(posePass);
            }
            foreach (var b in buildings)
            {
                b.Inspect(false);
                b.Clear();
                b.Sky=null;
                if (b.Station!=null) Object.Destroy(b.Station.Mesh);
                if (b.LowerPanes) Object.Destroy(b.LowerPanes);
                if (b.UpperPanes) Object.Destroy(b.UpperPanes);
            }
            foreach (var project in construction.Values) project.Clear();
            construction.Clear();
            if (postPreview) Object.Destroy(postPreview);
            kit.ClearArmaments();
            if (towCable) Object.Destroy(towCable);
            ClearEw();
            ClearTemporary();
            ClearPhone();
            ClearEquipment();
            foreach (var roof in commandRoofs.Values) Object.Destroy(roof);
            foreach (var mesh in foundations.Values) Object.Destroy(mesh);
            footing.Dispose();
            foreach (var piece in casualtyParts.Values) Object.Destroy(piece);
            ClearDoors();
            ClearDistrict();
            if (Shader.GetGlobalTexture("_LampSpill")==lamps)
                Shader.SetGlobalTexture("_LampSpill",Texture2D.blackTexture);
            Object.Destroy(lamps);
            foreach (var mesh in lowWalls.Values) Object.Destroy(mesh);
            effects.Dispose();
            sight.Dispose();
            land.Dispose();
        }
    }
}
