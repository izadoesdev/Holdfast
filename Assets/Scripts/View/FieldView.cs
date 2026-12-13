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
    public sealed class FieldView
    {
        readonly Transform root;
        readonly Skirmish game;
        readonly Landscape land;
        readonly FieldEffects effects;
        readonly FieldPosePass posePass;
        readonly List<Figure> grounded = new List<Figure>(32);
        readonly List<Figure> gesturing = new List<Figure>(32);
        readonly Dictionary<AnimationClip,Reach> reaches = new Dictionary<AnimationClip,Reach>();
        readonly List<Transform> joints = new List<Transform>(48);
        float groundBlend;
        readonly Dictionary<string,GameObject> library = new Dictionary<string,GameObject>();
        readonly Material friendly, rival, neutral, distantPaint;
        readonly Dictionary<(Material,int),Material> painted = new Dictionary<(Material,int),Material>();
        readonly Mesh distantPerson;
        Matrix4x4[] distantPoses = new Matrix4x4[256];
        int humanCount;
        readonly List<Figure[]> groups = new List<Figure[]>();
        readonly Dictionary<int,Figure> sightings = new Dictionary<int,Figure>();
        readonly List<Figure> activeContacts = new List<Figure>();
        readonly List<VisibleEnemy> visible = new List<VisibleEnemy>();
        readonly Dictionary<Assignment,Project> construction = new Dictionary<Assignment,Project>();
        readonly List<Assignment> finished = new List<Assignment>();
        readonly Dictionary<SupplyRun,Figure> freight = new Dictionary<SupplyRun,Figure>();
        readonly Figure inbound;
        readonly List<Building> buildings = new List<Building>();
        readonly List<Transform> lines = new List<Transform>();
        readonly Material faded;
        readonly MaterialPropertyBlock fade = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock ghostTint = new MaterialPropertyBlock();
        sealed class Preview
        {
            public string Model;
            public Transform Body;
            public Renderer[] Parts;
            public bool? Valid;
        }
        readonly Dictionary<string,Preview> ghosts = new Dictionary<string,Preview>();
        readonly List<Preview> ghostLine = new List<Preview>();
        Preview ghost;
        int activePieces;
        int completed, fences;

        // Levels of detail by zoom. Close-up meshes (<Model>_Detail, and the fine
        // soldier skin) sit on their own layers and the lens draws a layer only
        // inside its range, so zoomed out the field costs what the base meshes cost.
        const int DetailLayer = 8, NearLayer = 9, FarLayer = 10;
        const float DetailSize = 32, PersonSize = 24;

        static void Levels(Camera camera)
        {
            float size = camera.orthographicSize;
            int mask = camera.cullingMask & ~(1<<DetailLayer | 1<<NearLayer | 1<<FarLayer);
            if (size < DetailSize) mask |= 1<<DetailLayer;
            mask |= 1<<(size < PersonSize ? NearLayer : FarLayer);
            if (camera.cullingMask != mask) camera.cullingMask = mask;
        }

        // A building going up: stakes and stacked materials first, then its frame,
        // then the finished building once the crew completes it.
        sealed class Project
        {
            public Transform Body;
            public Renderer[] Site, Frame;
            public readonly List<Transform> Segments = new List<Transform>();
            public int Shown = -1;
        }

        // One enterable building: its shell, roof, sandbags, timber and damage
        // are separate meshes from the same Blender model, switched by state. A
        // farmhouse or mill repeats them for its upper storey (`_Upper_` parts), which
        // is cut away while the player looks at the ground floor. Rooms (partitions,
        // stairs, furniture) come in three furnishings; each building keeps one, and
        // draws it only with the roof lifted or the camera close.
        sealed class Building
        {
            public Structure Data;
            public Transform Body, Ruin;
            public readonly List<Renderer> Shells = new List<Renderer>();
            public Renderer Shell, ShellDamaged, Roof, RoofDamaged, Sandbags, Bunker, Rubble, Glass, Rooms;
            public Renderer Whole, Ground, UpperShell, UpperDamaged, UpperSandbags, UpperBunker, UpperGlass, UpperDetail, Loft;
            public readonly List<(Renderer part, Material paint)> Storey = new List<(Renderer,Material)>();
            public Material Paint;
            public float Open, Cut;
            public bool Faded, Near;
            public int Shown = -1, Upstairs, Downstairs;
            public int Fracture;
            public int Opened;
            public Mesh LowerPanes, UpperPanes;
            public readonly Dictionary<MeshFilter,(Mesh original,Mesh copy,Vector3[] source,Vector3[] buffer)> Broken=new();

            // A single shared draw per floor until the first window is opened.
            // Remove its sash once on this instance, keeping the outside frame
            // and the other windows intact even after the occupant moves away.
            public void OpenWindow(int post)
            {
                if (post<0 || (Opened & (1<<post))!=0) return;
                bool upstairs=Data.Storey(post)>1;
                var glass=upstairs?UpperGlass:Glass;
                if (!glass) return;
                var filter=glass.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh.isReadable) return;
                var mesh=upstairs?UpperPanes:LowerPanes;
                if (!mesh)
                {
                    mesh=Object.Instantiate(filter.sharedMesh);
                    if (upstairs) UpperPanes=mesh;
                    else LowerPanes=mesh;
                    filter.sharedMesh=mesh;
                }
                var vertices=mesh.vertices;
                var indices=mesh.triangles;
                int kept=0;
                var transform=filter.transform.localToWorldMatrix;
                var at=Data.Post(post);
                var normal=Data.Facing(post);
                var tangent=Vector2.Perpendicular(normal);
                for (int i=0;i<indices.Length;i+=3)
                {
                    var center=(vertices[indices[i]]+vertices[indices[i+1]]+vertices[indices[i+2]])/3;
                    var p=transform.MultiplyPoint3x4(center).Ground();
                    var delta=p-at;
                    float depth=Vector2.Dot(delta,normal);
                    if (depth>0 && depth<1.15f && Mathf.Abs(Vector2.Dot(delta,tangent))<.76f)
                        continue;
                    indices[kept++]=indices[i];
                    indices[kept++]=indices[i+1];
                    indices[kept++]=indices[i+2];
                }
                mesh.SetTriangles(indices,0,kept,0,false);
                Opened|=1<<post;
            }

            // Bend the existing timber and roof meshes from the first break
            // outwards. Always deform from original vertices, never shared FBXs.
            public void Settle()
            {
                int level=Mathf.FloorToInt((1-Data.Integrity)*32);
                if (level==Fracture || !Structure.Enterable(Data.Model)) return;
                Fracture=level;
                if (level==0 || Data.Collapsed) { Clear(); return; }
                if (Broken.Count==0)
                {
                    foreach (var filter in Body.GetComponentsInChildren<MeshFilter>())
                    {
                        var mesh=filter.sharedMesh;
                        if (!mesh || !mesh.isReadable || filter.name.EndsWith("_Rubble") || filter.name.EndsWith("_Glass")) continue;
                        var copy=Object.Instantiate(mesh);
                        Broken.Add(filter,(mesh,copy,mesh.vertices,new Vector3[mesh.vertexCount]));
                        filter.sharedMesh=copy;
                    }
                }
                var origin=Body.InverseTransformPoint(Data.BreakOrigin.World(Body.position.y));
                foreach (var pair in Broken)
                {
                    var part=pair.Value;
                    var transform=Body.worldToLocalMatrix*pair.Key.transform.localToWorldMatrix;
                    var inverse=transform.inverse;
                    for (int i=0;i<part.source.Length;i++)
                    {
                        var v=transform.MultiplyPoint3x4(part.source[i]);
                        float x=v.x-origin.x,z=v.z-origin.z;
                        float dist=Mathf.Sqrt(x*x+z*z)/Mathf.Max(2,Data.Radius*2);
                        float fall=Mathf.SmoothStep(0,1,Mathf.Clamp01(level/19f-dist+.07f*Mathf.Sin(3*x+4*z)));
                        float drop=Mathf.Max(0,v.y-.18f)*fall;
                        v.y-=drop;
                        v.x+=drop*.12f*Mathf.Sin(z);
                        v.z+=drop*.11f*Mathf.Cos(x);
                        part.buffer[i]=inverse.MultiplyPoint3x4(v);
                    }
                    part.copy.vertices=part.buffer;
                    part.copy.RecalculateBounds();
                }
            }

            public void Clear()
            {
                foreach (var pair in Broken)
                {
                    if (pair.Key) pair.Key.sharedMesh=pair.Value.original;
                    Object.Destroy(pair.Value.copy);
                }
                Broken.Clear();
            }
        }

        // Height of the floor boards above the ground a building stands on.
        static float Deck(string model) => model switch
        {
            "Farm" or "Mill" => .46f, "Barn" or "Hangar" => .12f, _ => -1
        };

        sealed class Figure
        {
            public Transform Body, Boom, Scoop, Cargo;
            public Animation Animation;
            public AnimationState Clip, Low, High, Lift;
            public PoseBlend Blend;
            public UpperBody Upper;
            public int ActionUntil;
            public Vector2 ActionFacing;
            public float ReachWeight, Pulse, Flat;
            public string ClipName;
            public int ActiveIndex=-1, SampleCuts=-1;
            public Vector2 SamplePoint;
            public float SampleHeight, SampleWeight, SampleNatural;
            public Quaternion GroundTilt;
            public float GroundHeight;
            public Quaternion Bearing = Quaternion.identity;
            public Transform[] Wheels, Rotors;
            public Vector3[] Axles;
            public float Steering, Suspension;
            public Renderer[] Renderers;
            public bool Shown = true;
            public float WheelAngle, Phase, Speed, LastPrint;
            public float WheelRadius, Stature=1;
            public Leg Left, Right;
            public float VaultUntil, Peek;
            public int SeenAt;
            public bool Placed, WindowBlend;
            public bool Striding;
            public Quaternion Lean = Quaternion.identity;
            public string PendingPose;
            public float PoseSince, Pace;
            public float Rise, RiseVelocity, HoldUntil, Standing;
            public int LastRoom=-1, LastPost=-1;
            public float LastFloor, Missing, Opacity=1;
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
            distantPerson=far.GetComponentInChildren<MeshFilter>().sharedMesh;
            distantPaint=far.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            var district = new GameObject("Amber Vale").transform;
            district.SetParent(parent,false);
            land = new Landscape(game.Map,district,friendly);
            effects = new FieldEffects(game.Map,root);
            var home = game.Map.Layout.home;
            Finished("Stores",home+new Vector2(3,-7.6f),-19);
            Finished("Stores",home+new Vector2(-8,2),71);
            foreach (var r in Place("Relay",game.Map.Layout.relays[1],0,0).GetComponentsInChildren<Renderer>())
                if (Stage(r)) r.enabled = false;
            faded = Resources.Load<Material>("Field/Faded");
            foreach (var structure in game.Structures) buildings.Add(Raise(structure));
            inbound=Create("Hauler",1,0);
            Show(inbound,false);
            SyncGroups();
            posePass=parent.gameObject.AddComponent<FieldPosePass>();
            posePass.View=this;
        }

        Transform Make(string name, int side)
        {
            // Keep the same compound footprint for placement, construction and completed sites.
            if (name is "Lookout" or "FieldSchool")
            {
                var compound = new GameObject(name).transform;
                compound.SetParent(root,false);
                bool school = name=="FieldSchool";
                var hall = Make(school ? "Bunkhouse" : "Watchtower",side);
                var mast = Make("Relay",side);
                hall.SetParent(compound,false);
                mast.SetParent(compound,false);
                hall.localPosition = Vector3.left * (school ? 3.5f : 3.25f);
                mast.localPosition = Vector3.right * (school ? 5 : 2);
                return compound;
            }
            if (!library.TryGetValue(name,out var model))
            {
                // A blueprint whose model hasn't been made yet borrows the construction frame.
                model = Resources.Load<GameObject>("Field/Models/"+name) ?? Resources.Load<GameObject>("Field/Models/Frame");
                library.Add(name,model);
            }
            var t = Object.Instantiate(model,root,false).transform;
            t.name = name;
            foreach (var renderer in t.GetComponentsInChildren<Renderer>())
            {
                // Window glass is close-up detail too: from afar a pane and the dark room behind look alike.
                if (renderer.name.EndsWith("_Detail") || renderer.name.EndsWith("_Glass")) renderer.gameObject.layer = DetailLayer;
                else if (renderer is SkinnedMeshRenderer) renderer.gameObject.layer = renderer.name.EndsWith("_LOD1") ? FarLayer : NearLayer;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; ++i) slots[i] = Team(slots[i],side);
                renderer.sharedMaterials = slots;
            }
            return t;
        }

        // Each model keeps its imported materials; opposing and unclaimed models use the
        // _Rival and _Neutral versions from Resources/Field/Materials when they exist.
        Material Team(Material paint,int side)
        {
            if (side > 0 || !paint) return paint;
            if (paint == friendly) return side < 0 ? rival : neutral;
            if (!painted.TryGetValue((paint,side),out var result))
            {
                result = Resources.Load<Material>("Field/Materials/"+paint.name+(side < 0 ? "_Rival" : "_Neutral"));
                if (!result) result = paint;
                painted.Add((paint,side),result);
            }
            return result;
        }

        Transform Place(string name,Vector2 at,int side,float angle)
        {
            var item = Make(name,side);
            item.SetPositionAndRotation(at.World(game.Map.Natural(at)),Quaternion.Euler(0,angle,0));
            return item;
        }

        static bool Stage(Renderer r) => r.name.EndsWith("_Site") || r.name.EndsWith("_Frame");

        // A finished building shows none of its construction stages.
        Transform Finished(string name,Vector2 at,float angle,int side = 1)
        {
            var item = Place(name,at,side,angle);
            foreach (var r in item.GetComponentsInChildren<Renderer>()) if (Stage(r)) r.enabled = false;
            return item;
        }

        Figure Create(string model,int side,int key)
        {
            model = model switch { nameof(Role.Sniper) => "Scout", nameof(Role.Specialist) => "Engineer", _ => model };
            var body = Make(model,side);
            var f = new Figure { Body = body, Phase = Mathf.Repeat(key*.618f+.243f,1),
                Animation = body.GetComponentInChildren<Animation>(), Renderers = body.GetComponentsInChildren<Renderer>() };
            if (f.Animation)
            {
                f.Animation.playAutomatically = false;
                // Show already disables hidden and overview rigs. Renderer-based
                // sampling can run on camera visibility after the late pose pass,
                // overwriting the hands and feet or skipping intermediate frames.
                f.Animation.cullingType = AnimationCullingType.AlwaysAnimate;
                f.Animation.Stop();
                f.Blend=new PoseBlend();
                f.Stature=.963f + .009f*(key%9);
                body.localScale = Vector3.one*f.Stature;
            }
            else
            {
                var wheels = new List<Transform>();
                var blades = new List<Transform>();
                foreach (Transform child in body)
                {
                    if (child.name.Contains("_Rotor")) blades.Add(child);
                    if (child.name.Contains("_Wheel")) wheels.Add(child);
                    if (child.name.EndsWith("_Freight")) f.Cargo = child;
                }
                f.Wheels = wheels.ToArray();
                // Wheel pivots sit one tyre radius above the model origin.
                if (wheels.Count>0)
                {
                    f.Axles=new Vector3[wheels.Count];
                    for (int i=0;i<wheels.Count;i++) f.Axles[i]=wheels[i].localPosition;
                    f.WheelRadius=Mathf.Clamp(f.Axles[0].y,.4f,.8f);
                }
                f.Rotors = blades.ToArray();
                if (model == "Mole")
                {
                    f.Boom = body.Find("Mole_Boom");
                    f.Scoop = body.Find("Mole_Bucket");
                    f.Scoop.SetParent(f.Boom,true);
                }
            }
            return f;
        }

        void SyncGroups()
        {
            while (groups.Count < game.Groups.Count)
            {
                Group g = game.Groups[groups.Count];
                var figures = new Figure[g.Party >= 0 ? 3 : g.Stats.Members];
                groups.Add(figures);
                if (g.Stats.Human) humanCount+=figures.Length;
                string model=g.Role.ToString();
                for (int i=0; i<figures.Length; ++i)
                {
                    Figure f = figures[i] = Create(model,g.Party < 0 ? 1 : 0,g.Id*13+i);
                    f.Body.name = $"{g.Call} {i+1}";
                    Show(f,false);
                }
            }
            // Reserve on roster growth, not during the first overview frame.
            if (humanCount>distantPoses.Length) distantPoses=new Matrix4x4[Mathf.NextPowerOfTwo(humanCount)];
        }

        public Vector3 Anchor(Group g)
        {
            int leader=0;
            if (g.Ready) while (leader+1<g.People.Length && g.People[leader].Condition is Condition.Unable or Condition.Dead) ++leader;
            var pos = g.Party < 0 ? Member(g,leader) : g.Position.World(game.Map.Elevation(g.Position));
            return pos + Vector3.up*(g.Stats.Travel == Travel.Air ? .45f : 1.05f);
        }

        public Vector3 Member(Group group,int member) => groups[group.Id][member].DisplayPoint;
        public int VisibleGroups => groups.Count;
        public static float Radius(Group group) => group.Role switch
        {
            Role.Kite => 1.1f, Role.Kestrel => 8.4f, Role.Tank => 4.5f, Role.Warden or Role.IFV => 4.1f,
            Role.Mole => 3.9f, Role.Hauler => 4.3f, Role.AFV or Role.Ambulance or Role.Workshop => 3.3f, _ => .67f
        };

        Building Raise(Structure data)
        {
            // The two search sites keep their unclaimed paint.
            var b = new Building { Data = data, Body = Place(data.Model,data.Center,data.Id < 2 ? 0 : 1,data.Yaw) };
            char furnishing = (char)('0'+(data.Id*7+data.Id/3)%3);
            foreach (var r in b.Body.GetComponentsInChildren<Renderer>())
            {
                string name = r.name;
                bool upper = name.Contains("_Upper");
                if (Stage(r)) r.enabled = false;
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
            return b;
        }

        static void Toggle(Renderer r,bool on)
        {
            if (r && r.enabled != on) r.enabled = on;
        }

        // Physical state is public: anyone can see sandbags or a broken roof.
        // Roofs fade for the buildings the player is looking into.
        void Buildings(Camera camera,float dt,HashSet<int> open)
        {
            bool near = camera.orthographicSize < DetailSize;
            while (buildings.Count < game.Structures.Count) buildings.Add(Raise(game.Structures[buildings.Count]));
            foreach (var b in buildings)
            {
                var s = b.Data;
                b.Settle();
                int state = s.Collapsed ? 99 : s.Stage*10 + s.Fortification;
                bool changed=state!=b.Shown || near!=b.Near;
                if (state != b.Shown)
                {
                    b.Shown = state;
                    bool broken = s.Damaged && !s.Collapsed;
                    foreach (var shell in b.Shells) Toggle(shell,!s.Collapsed && !(broken && b.ShellDamaged));
                    Toggle(b.ShellDamaged,broken);
                    Toggle(b.Rubble,!s.Collapsed && s.Stage>=1);
                    Toggle(b.Sandbags,!s.Collapsed && s.Fortification >= 1);
                    Toggle(b.Bunker,!s.Collapsed && s.Fortification >= 2);
                    // Sandbagging a window takes its glass out.
                    Toggle(b.Glass,!s.Collapsed && !broken && s.Fortification == 0);
                    if (s.Collapsed && !b.Ruin)
                    {
                        b.Ruin = Place("Ruin",s.Center,1,s.Yaw);
                        if (!Structure.Enterable(s.Model)) b.Ruin.localScale = new Vector3(1,.5f,1)*Mathf.Clamp(s.Radius/3.2f,.4f,1);
                    }
                }
                bool lifted = open.Contains(s.Id);
                float goal = lifted && s.TwoStorey && !s.Collapsed && GroundFloor(camera,b) ? 1 : 0;
                b.Upstairs = b.Downstairs = 0;
                if (!changed && b.Open==(lifted ? 1 : 0) && b.Cut==goal) continue;
                b.Near=near;
                var roof = s.Stage>=3 ? null : s.Damaged && b.RoofDamaged ? b.RoofDamaged : b.Roof;
                b.Open = Mathf.MoveTowards(b.Open,lifted ? 1 : 0,dt*5.5f);
                b.Cut = Mathf.MoveTowards(b.Cut,goal,dt*5.5f);
                Storeys(b,near);
                Toggle(b.Roof,b.Roof == roof && b.Open < .98f);
                Toggle(b.RoofDamaged,b.RoofDamaged == roof && b.Open < .98f);
                if (!roof) continue;
                bool fading = b.Open > .02f;
                var material = fading ? faded : b.Paint;
                if (roof.sharedMaterial != material) roof.sharedMaterial = material;
                if (fading)
                {
                    fade.SetColor("_BaseColor",new Color(1,1,1,1-b.Open));
                    fade.SetTexture("_BaseMap",b.Paint.GetTexture("_BaseMap"));
                    roof.SetPropertyBlock(fade);
                }
                else if (roof.HasPropertyBlock()) roof.SetPropertyBlock(null);
            }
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
            Toggle(b.Rooms,inside);
            if (b.Storey.Count == 0) return;
            // Whole, the house is one mesh; cut, its ground storey and the fading upper one.
            bool intact = !s.Collapsed && !(broken && b.UpperDamaged), split = b.Cut > .02f;
            Toggle(b.Whole,intact && !split);
            Toggle(b.Ground,intact && split);
            Toggle(b.UpperDetail,upper);
            Toggle(b.UpperShell,upper && intact && split);
            Toggle(b.UpperDamaged,upper && broken);
            Toggle(b.UpperSandbags,upper && s.Fortification >= 1);
            Toggle(b.UpperBunker,upper && s.Fortification >= 2);
            Toggle(b.UpperGlass,upper && !broken && s.Fortification == 0);
            Toggle(b.Loft,upper && inside);
            bool fading = b.Cut > .02f;
            if (!fading && !b.Faded) return;
            b.Faded = fading;
            foreach (var (part,paint) in b.Storey)
            {
                if (!part.enabled) continue;
                var material = fading ? faded : paint;
                if (part.sharedMaterial != material) part.sharedMaterial = material;
                if (fading)
                {
                    fade.SetColor("_BaseColor",new Color(1,1,1,1-b.Cut));
                    fade.SetTexture("_BaseMap",paint.GetTexture("_BaseMap"));
                    part.SetPropertyBlock(fade);
                }
                else if (part.HasPropertyBlock()) part.SetPropertyBlock(null);
            }
        }

        bool GroundFloor(Camera camera,Building b)
        {
            var s = b.Data;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                var cursor = mouse.position.ReadValue();
                float best = 90*90, floor = game.Map.Natural(s.Center)+Deck(s.Model);
                int hovered = -1;
                for (int i = 0; i < s.Capacity; ++i)
                {
                    var at = camera.WorldToScreenPoint(s.Window(i).World(floor+s.Storey(i)+1.2f));
                    float d = ((Vector2)at-cursor).sqrMagnitude;
                    if (at.z > 0 && d < best) { best = d; hovered = i; }
                }
                if (hovered >= 0) return s.Storey(hovered) < .5f;
            }
            return b.Downstairs > b.Upstairs;
        }

        // Upstairs people of a building whose upper storey is cut away are not drawn.
        bool CutAway(Motion pose) =>
            pose.Building >= 0 && pose.Building < buildings.Count && pose.Storey > 1.2f && buildings[pose.Building].Cut > .5f;

        void Count(Motion pose)
        {
            if (pose.Building < 0 || pose.Building >= buildings.Count) return;
            buildings[pose.Building].OpenWindow(pose.Post);
            if (pose.Storey > 1.2f) ++buildings[pose.Building].Upstairs;
            else ++buildings[pose.Building].Downstairs;
        }

        public void Display(Camera camera,float dt,float phase,float fraction,Dictionary<int,Sighting> picture,HashSet<int> open,float inset=0)
        {
            foreach (var f in gesturing) f.Upper.Restore();
            gesturing.Clear();
            foreach (var f in grounded)
            {
                f.Left.Restore();
                f.Right.Restore();
            }
            grounded.Clear();
            groundBlend=Mathf.Clamp01((PersonSize-camera.orthographicSize)/7);
            Levels(camera);
            land.Render(camera,inset);
            Buildings(camera,Time.deltaTime,open);
            SyncGroups();
            Sites(fraction,dt,phase);
            bool overview=camera.orthographicSize>=45;
            int distantCount=0;
            for (int id = 0; id < groups.Count; ++id)
            {
                Group g = game.Groups[id];
                bool visible = g.ReportedAt >= 0 && !g.Safe;
                var team = groups[id];
                for (int i=0; i<team.Length; ++i)
                {
                    var f = team[i];
                    if (!visible)
                    {
                        Show(f,false);
                        continue;
                    }
                    var pose = game.FriendlyMotion(g,i,fraction);
                    if (pose.Recovered) { Show(f,false); continue; }
                    Count(pose);
                    Vector3 coordinate=Sample(f,pose.Position);
                    var screen=camera.WorldToViewportPoint(coordinate);
                    bool inFrame=screen.x>-.16f && screen.x<1.16f && screen.y>-.4f && screen.y<1.25f && !CutAway(pose);
                    bool draw=inFrame && !(overview && g.Stats.Human);
                    Show(f,draw);
                    if (!draw)
                    {
                        f.DisplayPoint=coordinate;
                        if (inFrame)
                        {
                            // Keep the individual motion in a single instanced draw.
                            // No animation graphs, skinning or hidden transform updates.
                            float stride=pose.Speed>.22f ? Mathf.Sin(phase*13+f.Phase*11) : 0;
                            float stature=pose.Health==Condition.Unable || pose.Dead || pose.Stance==Stance.Prone ? .17f :
                                pose.Stance==Stance.Crouch || pose.Pose==Duty.Resting || pose.Pose==Duty.Working ? .72f : 1+.044f*stride;
                            distantPoses[distantCount++]=Matrix4x4.TRS(coordinate,
                                Quaternion.LookRotation(-pose.Facing.World(0)),new Vector3(1.13f,stature,1.13f));
                        }
                        f.Placed=false;
                        continue;
                    }
                    Animate(f,g.Role,pose,phase,dt,g.Pending && i==0);
                    if (g.Role==Role.Hauler && f.Cargo) f.Cargo.gameObject.SetActive(g.People[0].Reserve>0);
                }
            }
            if (distantCount>0)
            {
                var batch=new RenderParams(distantPaint) { camera=camera, receiveShadows=false };
                Graphics.RenderMeshInstanced(batch,distantPerson,0,distantPoses,distantCount);
            }
            Contacts(camera,fraction,phase,dt);
            effects.Render(camera,phase,game,fraction);
        }

        // Hide without deactivating: re-enabling a skinned, animated body costs
        // far more than switching its renderers, and bodies cross the frame edge constantly.
        static void Show(Figure f,bool on)
        {
            if (f.Shown == on) return;
            f.Shown = on;
            foreach (var r in f.Renderers) r.forceRenderingOff = !on;
            if (f.Animation) f.Animation.enabled = on;
        }

        static Quaternion Heading(Figure f,Vector2 forward,float dt,bool foot)
        {
            if (forward.sqrMagnitude < .001f) return f.Bearing;
            Quaternion goal = Quaternion.LookRotation(-forward.World(0));
            f.Bearing = f.Placed ? Quaternion.RotateTowards(f.Bearing,goal,dt*(foot ? 386 : 119)) : goal;
            return f.Bearing;
        }

        // Terrain changes only when cuts are appended. Keep this separate from
        // DisplayPoint, which may be smoothed or offset inside a room.
        Vector3 Sample(Figure f,Vector2 point)
        {
            var map=game.Map;
            if (f.SampleCuts!=map.Cuts.Count || !f.SamplePoint.Equals(point))
            {
                f.SamplePoint=point;
                f.SampleCuts=map.Cuts.Count;
                f.SampleWeight=map.CutWeight(point);
                f.SampleNatural=map.Natural(point);
                f.SampleHeight=f.SampleNatural+Battlefield.Deformation(f.SampleWeight);
            }
            return point.World(f.SampleHeight);
        }

        void Animate(Figure f,Role role,Motion pose,float phase,float dt,bool signal)
        {
            bool human=Profile.Roster[(int)role].Human;
            var point=pose.Position;
            if (f.RejoinOffset!=Vector2.zero)
            {
                f.RejoinOffset=Vector2.MoveTowards(f.RejoinOffset,Vector2.zero,dt*6);
                if (pose.Indoors || !game.Map.Routes.OpenSegment(point,point+f.RejoinOffset,Travel.Foot))
                    f.RejoinOffset=Vector2.zero;
                point+=f.RejoinOffset;
            }
            // The drag take is authored walking backwards, while the motion sample
            // always faces along the path.
            var forward=pose.Dragging ? -pose.Facing : pose.Facing;
            float height=Sample(f,point).y+pose.Lift;
            Structure building=null;
            if (pose.Building>=0)
            {
                building=game.Structures[pose.Building];
                float deck=Deck(building.Model);
                if (deck>=0) height=game.Map.Natural(building.Center)+deck+pose.Storey;
            }
            if (building!=null && pose.Post>=0 && building.CanAdapt && !pose.Dead && pose.Health!=Condition.Unable)
            {
                // Keep the feet behind the sill. A short hold absorbs flicker
                // between consecutive samples, then ease back into the idle pose.
                if (f.LastRoom!=pose.Building || f.LastPost!=pose.Post)
                {
                    f.Rise=f.RiseVelocity=0;
                    f.HoldUntil=phase;
                }
                if (pose.Exposed && !pose.Ducked) f.HoldUntil=phase+.26f+f.Phase*.13f;
                bool up=!pose.Ducked && (pose.Exposed || phase<f.HoldUntil);
                if (dt>0) f.Rise=Mathf.SmoothDamp(f.Rise,up?1:0,ref f.RiseVelocity,up?.19f:.24f,2.8f,Mathf.Min(dt,.05f));
                forward=building.Facing(pose.Post);
                var rest=building.Post(pose.Post)-forward*.34f;
                var side=Vector2.ClampMagnitude(building.Cover(pose.Post)-building.Post(pose.Post),.13f);
                var desired=rest+side*(1-f.Rise);
                point=f.Placed && (f.DisplayPoint.Ground()-desired).sqrMagnitude<1
                    ? Vector2.MoveTowards(f.DisplayPoint.Ground(),desired,dt*.65f) : desired;
            }
            else
            {
                if (building!=null && f.Placed && f.LastRoom==pose.Building &&
                    (point-f.DisplayPoint.Ground()).sqrMagnitude<1)
                    point=Vector2.MoveTowards(f.DisplayPoint.Ground(),point,dt*2.4f);
                f.Rise=f.RiseVelocity=0;
            }
            f.LastRoom=pose.Building;
            f.LastPost=pose.Post;
            f.LastFloor=pose.Storey;
            if (human && pose.ActionUntil!=0)
            {
                // Hold the gesture through a lost or reassigned contact. A new
                // action can update its direction even within an unbroken burst.
                if (f.ActionUntil!=pose.ActionUntil || !f.Placed)
                {
                    f.ActionUntil=pose.ActionUntil;
                    f.ActionFacing=pose.ActionFacing.sqrMagnitude>.5f ? pose.ActionFacing :
                        f.ReachWeight>0 ? f.ActionFacing : forward;
                    f.Pulse=1;
                }
                if (pose.Throwing || pose.Speed<.22f) forward=f.ActionFacing;
            }
            var previousBearing=f.Bearing;
            var heading=Heading(f,forward,dt,human);
            if (human)
            {
                if (pose.ActionUntil!=0 && f.ActionFacing.sqrMagnitude>.5f && (dt>0 || !f.Placed))
                {
                    // Limit the desired turn, never teleport the actual pelvis.
                    // At 180 degrees pick the side nearest the current bearing
                    // so tiny changes across the seam cannot reverse the pivot.
                    float twist=pose.Throwing ? 0 : pose.Stance==Stance.Prone ? 23 : 53;
                    var action=Quaternion.LookRotation(-f.ActionFacing.World(0));
                    var travel=forward.sqrMagnitude>.001f ? Quaternion.LookRotation(-forward.World(0)) : heading;
                    var goal=Quaternion.RotateTowards(action,travel,twist);
                    if (Quaternion.Angle(action,travel)>165)
                        goal=Quaternion.RotateTowards(action,previousBearing,twist);
                    f.Bearing=heading=f.Placed ? Quaternion.RotateTowards(previousBearing,goal,dt*420) : goal;
                }
                Walk(f,pose,heading,phase,dt,signal,point,height,building);
                f.Blend.Advance(f,dt);
                f.Flat=f.Blend.Flat;
                bool reach=pose.Firing && !pose.Ducked && f.ActionFacing.sqrMagnitude>.5f &&
                    pose.Pose!=Duty.Carrying && !TaskPose(f.ClipName);
                f.ReachWeight=f.Placed ? Mathf.MoveTowards(f.ReachWeight,reach?1:0,dt*(reach?13:5)) : reach?1:0;
                f.Pulse=Mathf.MoveTowards(f.Pulse,0,dt*5);
                if (f.ReachWeight>0)
                {
                    if (f.Upper==null) BindUpper(f);
                    if (f.Upper.Valid) gesturing.Add(f);
                }
                if (groundBlend>0 && building==null && !pose.Dead && !pose.Diving && !pose.Throwing &&
                    pose.Health!=Condition.Unable && pose.Stance!=Stance.Prone && f.SampleWeight<.1f &&
                    f.ClipName is "Stand" or "Signal" or "Aim" or "Walk" or "Run" or "Sprint" or "CrouchWalk" or "Limp" or "Scramble")
                {
                    if (f.Left==null) BindLegs(f);
                    if (f.Left.Valid && f.Right.Valid) grounded.Add(f);
                }
            }
            else Drive(f,pose.Position,heading,role,pose.Speed,pose.Turn,phase,pose.Pose==Duty.Working);
            f.DisplayPoint=f.Body.position;
            f.Point=pose.Position;
            f.Placed=true;
        }

        // Enemies any of our people can see right now, by identity, for the HUD.
        public readonly HashSet<int> InSight = new HashSet<int>();

        internal int GlassIndices(Structure house,bool upper)
        {
            var b=buildings[house.Id];
            var glass=upper?b.UpperGlass:b.Glass;
            return glass ? (int)glass.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) : -1;
        }

        // Presentation only. A lost contact leaves a frozen, fading copy
        // at the last displayed location. It is not a live observation.
        const float FadeEnd=.9f;
        internal static float ContactAlpha(float missing) =>
            1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,FadeEnd,missing));

        internal float DisplayedAlpha(int key,out Vector3 point)
        {
            point=default;
            if (!sightings.TryGetValue(key,out var f) || !f.Shown) return 0;
            point=f.DisplayPoint;
            return f.Opacity;
        }

        void Opacity(Figure f,float alpha)
        {
            if (Mathf.Abs(alpha-f.Opacity)<.001f && (alpha<1 || f.Opacity==1)) return;
            if (f.Original==null)
            {
                f.Original=new Material[f.Renderers.Length];
                for (int i=0;i<f.Renderers.Length;i++) f.Original[i]=f.Renderers[i].sharedMaterial;
            }
            for (int i=0;i<f.Renderers.Length;i++)
            {
                var r=f.Renderers[i];
                var source=f.Original[i];
                if (alpha>=1)
                {
                    r.sharedMaterial=source;
                    r.SetPropertyBlock(null);
                    continue;
                }
                if (f.Opacity==1) r.sharedMaterial=faded;
                fade.SetColor("_BaseColor",new Color(1,1,1,alpha));
                fade.SetTexture("_BaseMap",source.GetTexture("_BaseMap") ?? Texture2D.whiteTexture);
                r.SetPropertyBlock(fade);
            }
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
        }

        void Contacts(Camera camera,float fraction,float phase,float dt)
        {
            game.VisibleEnemies(fraction,visible);
            float elapsed=dt>0?Mathf.Min(Time.deltaTime,.1f):0;
            InSight.Clear();
            foreach (var enemy in visible)
            {
                InSight.Add(enemy.Key);
                if (enemy.Motion.Building>=0) buildings[enemy.Motion.Building].OpenWindow(enemy.Motion.Post);
                var point=enemy.Motion.Position;
                sightings.TryGetValue(enemy.Key,out var f);
                var screen=camera.WorldToViewportPoint(f==null ? point.World(game.Map.Elevation(point)) : Sample(f,point));
                if (screen.x<-.16f || screen.x>1.16f || screen.y<-.4f || screen.y>1.25f || CutAway(enemy.Motion))
                {
                    if (f!=null) HideContact(f);
                    continue;
                }
                if (f==null)
                    sightings.Add(enemy.Key,f=Create(enemy.Role.ToString(),-1,enemy.Key));
                if (f.ActiveIndex<0)
                {
                    f.ActiveIndex=activeContacts.Count;
                    activeContacts.Add(f);
                }
                Show(f,true);
                if (f.Missing>0 && f.Animation)
                {
                    var gap=f.DisplayPoint.Ground()-point;
                    if (f.Placed && !enemy.Motion.Indoors && f.LastRoom<0 && gap.sqrMagnitude<2.25f)
                        f.RejoinOffset=gap;
                }
                Opacity(f,Mathf.MoveTowards(f.Opacity,1,elapsed*7));
                f.Missing=0;
                f.SeenAt=Time.frameCount;
                Animate(f,enemy.Role,enemy.Motion,phase,dt,false);
            }
            for (int i=activeContacts.Count-1;i>=0;--i)
            {
                var f=activeContacts[i];
                if (f.SeenAt==Time.frameCount) continue;
                f.Missing+=elapsed;
                if (f.Missing<FadeEnd && (f.LastRoom<0 || !buildings[f.LastRoom].Data.Collapsed &&
                    (f.LastFloor<=1.2f || buildings[f.LastRoom].Cut<=.5f)))
                {
                    if (f.ReachWeight>0 && f.Upper!=null && f.Upper.Valid) gesturing.Add(f);
                    Opacity(f,Mathf.Min(f.Opacity,ContactAlpha(f.Missing)));
                    continue;
                }
                HideContact(f);
                f.RejoinOffset=Vector2.zero;
            }
        }

        void Sites(float fraction,float dt,float phase)
        {
            var arrival=game.Inbound;
            Show(inbound,arrival.Visible);
            if (arrival.Visible)
            {
                var p=Vector2.Lerp(arrival.Previous,arrival.Position,fraction);
                inbound.Cargo.gameObject.SetActive(arrival.Loaded);
                Drive(inbound,p,Heading(inbound,arrival.Direction,dt,false),Role.Warden,arrival.Speed,0,phase,false);
                inbound.Point=p;
                inbound.Placed=true;
            }
            else inbound.Placed=false;
            Bases(game.Company,companySites);
            Bases(game.Rival,rivalSites);
            while (fences < game.Map.Defences.Count)
            {
                var line = game.Map.Defences[fences++];
                Lay(line.type,line.a,line.b,1,lines,line.side);
            }
            foreach (var item in freight)
            {
                var truck = item.Value;
                var run = item.Key;
                var at = Vector2.Lerp(run.Previous,run.Position,fraction);
                truck.Cargo.gameObject.SetActive(run.Loaded);
                Drive(truck,at,Heading(truck,run.Facing,dt,false),Role.Warden,run.Speed,0,phase,false);
                truck.Placed = true;
                truck.Point = at;
            }
            foreach (var work in game.WorksInProgress)
            {
                if (work.Type == Works.Trench || work.Building!=null) continue;
                if (!construction.TryGetValue(work,out var project))
                    construction.Add(work,project = Begin(work));
                Advance(work,project);
            }
            foreach (var pair in construction)
                if (!game.WorksInProgress.Contains(pair.Key)) finished.Add(pair.Key);
            foreach (var work in finished)
            {
                var project = construction[work];
                if (project.Body) Object.Destroy(project.Body.gameObject);
                foreach (var segment in project.Segments) Object.Destroy(segment.gameObject);
                construction.Remove(work);
            }
            finished.Clear();
        }

        readonly List<Transform> companySites = new List<Transform>(), rivalSites = new List<Transform>();
        readonly HashSet<Site> ruined = new HashSet<Site>();

        // Each side's buildings: the company's as they stand, the resident force's
        // once one of our people has seen them. A lost FOB is left a ruin.
        void Bases(Force f,List<Transform> bodies)
        {
            while (bodies.Count < f.Sites.Count) bodies.Add(null);
            for (int i = 0; i < f.Sites.Count; ++i)
            {
                var site = f.Sites[i];
                if (!site.Lost && ruined.Remove(site))
                {
                    if (bodies[i]) Object.Destroy(bodies[i].gameObject);
                    bodies[i]=null;
                }
                if (bodies[i] == null && (f.Side > 0 || site.Seen))
                {
                    if (site.Host!=null)
                    {
                        var at=Footprint.ToWorld(new Vector2(0,-.72f),site.Host.Doorway,site.Yaw);
                        bodies[i]=Finished(site.Plan.Model+"Sign",at,site.Yaw,f.Side);
                    }
                    else bodies[i] = Finished(site.Plan.Model,site.Position,site.Yaw,f.Side);
                    if (site.Run != null && f.Side > 0) freight.Add(site.Run,Create("Hauler",1,i+1));
                }
                if (!site.Lost || bodies[i] == null || ruined.Contains(site)) continue;
                ruined.Add(site);
                if (site.Host!=null) bodies[i].gameObject.SetActive(false);
                else
                {
                    Object.Destroy(bodies[i].gameObject);
                    bodies[i] = Place("Ruin",site.Position,0,site.Yaw);
                    bodies[i].localScale = new Vector3(site.Plan.Width/5.8f,.55f,site.Plan.Depth/5.8f);
                }
                if (site.Run != null && freight.TryGetValue(site.Run,out var truck))
                {
                    Object.Destroy(truck.Body.gameObject);
                    freight.Remove(site.Run);
                }
            }
        }

        static float Segment(Works type) => type == Works.Sandbags ? 2 : 4;

        // Segments along a drawn path, leg by leg; the first share of them only.
        void LayPath(Works type,List<Vector2> path,float share,List<Transform> into)
        {
            float total = 0;
            for (int i = 1; i < path.Count; ++i) total += (path[i]-path[i-1]).magnitude;
            float shown = total*share, laid = 0;
            int index = 0;
            for (int i = 1; i < path.Count && laid < shown; ++i)
            {
                var a = path[i-1];
                var b = path[i];
                float leg = (b-a).magnitude;
                int count = Mathf.Max(1,Mathf.RoundToInt(leg/Segment(type)));
                var along = (b-a)/Mathf.Max(.01f,leg);
                var turn = Quaternion.LookRotation(along.World(0));
                for (int k = 0; k < count && laid+leg*(k+1)/count <= shown+.01f; ++k, ++index)
                {
                    if (index < into.Count) continue;
                    var at = a+along*((k+.5f)*leg/count);
                    var piece = Make(Blueprint.Of(type).Model,1);
                    piece.SetPositionAndRotation(at.World(game.Map.Natural(at)),turn);
                    piece.localScale = new Vector3(1,1,leg/count/Segment(type));
                    into.Add(piece);
                }
                laid += leg;
            }
        }

        // Segments laid end to end along a line, stretched slightly to fit exactly.
        void Lay(Works type,Vector2 a,Vector2 b,float share,List<Transform> into,int side = 1)
        {
            var plan = Blueprint.Of(type);
            float length = (b-a).magnitude;
            int count = Mathf.Max(1,Mathf.RoundToInt(length/Segment(type)));
            int shown = Mathf.FloorToInt(count*share+.001f);
            var along = (b-a)/Mathf.Max(.01f,length);
            var turn = Quaternion.LookRotation(along.World(0));
            for (int i = into.Count; i < shown; ++i)
            {
                var at = a+along*((i+.5f)*length/count);
                var piece = Make(plan.Model,side);
                piece.SetPositionAndRotation(at.World(game.Map.Natural(at)),turn);
                piece.localScale = new Vector3(1,1,length/count/Segment(type));
                into.Add(piece);
            }
        }

        Project Begin(Assignment work)
        {
            var project = new Project();
            if (work.Line) return project;
            project.Body = Place(work.Plan.Model,work.Start,1,work.Yaw);
            var site = new List<Renderer>();
            var frame = new List<Renderer>();
            foreach (var r in project.Body.GetComponentsInChildren<Renderer>())
            {
                if (r.name.EndsWith("_Site")) site.Add(r);
                else if (r.name.EndsWith("_Frame")) frame.Add(r);
            }
            project.Site = site.ToArray();
            project.Frame = frame.ToArray();
            return project;
        }

        // Stakes and stacked materials when the site is marked out, the frame
        // once the crew is a third of the way, the building when they finish.
        void Advance(Assignment work,Project project)
        {
            if (work.Line)
            {
                LayPath(work.Type,work.Path,work.Progress,project.Segments);
                return;
            }
            bool staged = project.Site.Length+project.Frame.Length > 0;
            int stage = work.Progress < .34f ? 0 : 1;
            if (stage == project.Shown) return;
            project.Shown = stage;
            foreach (var r in project.Body.GetComponentsInChildren<Renderer>())
            {
                bool site = r.name.EndsWith("_Site"), frame = r.name.EndsWith("_Frame");
                // Older models without stages show as a low frame that rises.
                r.enabled = staged ? site || (frame && stage >= 1) : true;
            }
            if (!staged) project.Body.localScale = new Vector3(1,stage == 0 ? .25f : .7f,1);
        }

        // The blueprint under the cursor: translucent green where it can go, red
        // where it can't; lines show their segments along the dragged path.
        public void Ghost(Blueprint plan,Vector2 at,List<Vector2> path,float yaw,bool valid)
        {
            bool show = plan != null && plan.Type != Works.Trench;
            if (ghost != null && (!show || plan.Line || ghost.Model != plan.Model))
            {
                ghost.Body.gameObject.SetActive(false);
                ghost = null;
            }
            if (show && plan.Line && path != null && path.Count >= 2)
            {
                int index = 0;
                for (int i = 1; i < path.Count && index < 40; ++i)
                {
                    var a = path[i-1];
                    var b = path[i];
                    float leg = (b-a).magnitude;
                    if (leg < .3f) continue;
                    int count = Mathf.Max(1,Mathf.RoundToInt(leg/Segment(plan.Type)));
                    var along = (b-a)/leg;
                    var turn = Quaternion.LookRotation(along.World(0));
                    for (int k = 0; k < count && index < 40; ++k, ++index)
                    {
                        if (index >= ghostLine.Count) ghostLine.Add(Translucent(plan.Model));
                        var piece = ghostLine[index];
                        if (piece.Model != plan.Model)
                        {
                            piece.Body.gameObject.SetActive(false);
                            Object.Destroy(piece.Body.gameObject);
                            piece = ghostLine[index] = Translucent(plan.Model);
                        }
                        var p = a+along*((k+.5f)*leg/count);
                        if (index >= activePieces || !piece.Valid.HasValue) piece.Body.gameObject.SetActive(true);
                        piece.Body.SetPositionAndRotation(p.World(game.Map.Natural(p)+.03f),turn);
                        piece.Body.localScale = new Vector3(1,1,leg/count/Segment(plan.Type));
                        Tint(piece,valid);
                    }
                }
                TrimLine(index);
                return;
            }
            TrimLine(0);
            if (!show || plan.Line) return;
            if (ghost == null)
            {
                if (!ghosts.TryGetValue(plan.Model,out ghost))
                {
                    ghost = Translucent(plan.Model);
                    foreach (var r in ghost.Parts) if (Stage(r)) r.enabled = false;
                    ghosts.Add(plan.Model,ghost);
                }
                ghost.Body.gameObject.SetActive(true);
            }
            ghost.Body.SetPositionAndRotation(at.World(game.Map.Natural(at)+.03f),Quaternion.Euler(0,yaw,0));
            Tint(ghost,valid);
        }

        void TrimLine(int count)
        {
            for (int i=count;i<activePieces;i++) ghostLine[i].Body.gameObject.SetActive(false);
            activePieces=count;
        }

        void Tint(Preview preview,bool valid)
        {
            if (preview.Valid == valid) return;
            preview.Valid=valid;
            ghostTint.SetColor("_BaseColor",valid ? new Color(.55f,1,.62f,.42f) : new Color(1,.38f,.3f,.42f));
            ghostTint.SetTexture("_BaseMap",Texture2D.whiteTexture);
            foreach (var r in preview.Parts) r.SetPropertyBlock(ghostTint);
        }

        Preview Translucent(string model)
        {
            var t=Make(model,1);
            var parts=t.GetComponentsInChildren<Renderer>();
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
        // Capture the authored closed chain as a unit. Prop is a sibling of
        // the clavicles, not a child of either hand (Art/rig.py).
        sealed class Reach
        {
            public readonly Quaternion[] Rotations;
            public readonly Vector3 Prop;
            public Reach(Figure f,Transform[] bones,AnimationClip clip)
            {
                clip.SampleAnimation(f.Animation.gameObject,0);
                Rotations=new Quaternion[bones.Length];
                Rotations[0]=Quaternion.Inverse(f.Body.rotation)*bones[0].rotation;
                for (int i=1;i<bones.Length;i++) Rotations[i]=bones[i].localRotation;
                Prop=bones[bones.Length-1].localPosition;
            }
        }

        void BindUpper(Figure f)
        {
            f.Body.GetComponentsInChildren(true,joints);
            f.Upper=new UpperBody(joints);
            joints.Clear();
            if (!f.Upper.Valid) return;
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

        sealed class UpperBody
        {
            static readonly string[] Names={"Spine","Chest","Neck","Head",
                "ClavicleL","ArmL","ForearmL","HandL","ClavicleR","ArmR","ForearmR","HandR","Prop"};
            public readonly Transform[] Bones=new Transform[Names.Length];
            readonly Quaternion[] before=new Quaternion[Names.Length];
            public readonly bool Valid;
            public Reach Tall,Flat;
            Vector3 position;
            bool applied;

            public UpperBody(List<Transform> joints)
            {
                foreach (var joint in joints)
                {
                    int i=System.Array.IndexOf(Names,joint.name);
                    if (i>=0) Bones[i]=joint;
                }
                foreach (var bone in Bones) if (!bone) return;
                Valid=true;
            }

            public void Apply(Figure f)
            {
                if (Tall==null || applied) return;
                applied=true;
                var prop=Bones[Bones.Length-1];
                position=prop.localPosition;
                float w=Mathf.SmoothStep(0,1,f.ReachWeight);
                var action=Quaternion.LookRotation(-f.ActionFacing.World(0));
                var direction=Quaternion.RotateTowards(f.Bearing,action,Mathf.Lerp(56,26,f.Flat));
                // Keep the gait's hip displacement; a small shared pitch gives
                // the gesture an accent without sliding either hand.
                direction*=Quaternion.Euler(3*Mathf.Sin(f.Pulse*Mathf.PI),0,0);
                for (int i=0;i<Bones.Length;i++)
                {
                    var bone=Bones[i];
                    before[i]=bone.localRotation;
                    var target=Quaternion.Slerp(Tall.Rotations[i],Flat.Rotations[i],f.Flat);
                    if (i==0) target=Quaternion.Inverse(bone.parent.rotation)*direction*target;
                    bone.localRotation=Quaternion.Slerp(before[i],target,w);
                }
                prop.localPosition=Vector3.Lerp(position,Vector3.Lerp(Tall.Prop,Flat.Prop,f.Flat),w);
            }

            public void Restore()
            {
                if (!applied || !Bones[0]) return;
                for (int i=0;i<Bones.Length;i++) Bones[i].localRotation=before[i];
                Bones[Bones.Length-1].localPosition=position;
                applied=false;
            }
        }

        void BindLegs(Figure f)
        {
            f.Body.GetComponentsInChildren(true,joints);
            f.Left=new Leg(joints,"FootL","ShinL","LegL");
            f.Right=new Leg(joints,"FootR","ShinR","LegR");
            joints.Clear();
        }

        internal void FitFeet()
        {
            foreach (var f in gesturing)
                if (f.Body && f.Shown) f.Upper.Apply(f);
            foreach (var f in grounded)
            {
                if (!f.Body || !f.Shown || !f.Animation.isPlaying) continue;
                var origin=f.Body.position;
                float blend=groundBlend*Mathf.Clamp01(f.Clip.weight)*(1-f.Flat);
                f.Left.Fit(game.Map,origin,f.Stature,blend);
                f.Right.Fit(game.Map,origin,f.Stature,blend);
            }
        }

        sealed class Leg
        {
            readonly Transform hip,knee,boot;
            Quaternion thighPose,shinPose,bootPose;
            Vector2 plant;
            int plantedAt=-2;
            bool corrected;
            public bool Valid => hip && knee && boot;

            public Leg(List<Transform> bones,string foot,string shin,string thigh)
            {
                foreach (var bone in bones)
                {
                    if (bone.name!=foot) continue;
                    boot=bone;
                    knee=boot.parent;
                    if (knee && knee.name==shin && knee.parent && knee.parent.name==thigh) hip=knee.parent;
                    break;
                }
            }

            // Never feed the corrected pose back into a paused or culled animation.
            public void Restore()
            {
                if (!corrected || !Valid) return;
                hip.localRotation=thighPose;
                knee.localRotation=shinPose;
                boot.localRotation=bootPose;
                corrected=false;
            }

            public void Fit(Battlefield map,Vector3 origin,float scale,float blend)
            {
                if (corrected || blend<=0) return;
                var ankle=boot.position;
                float sole=.095f*scale;
                float clearance=ankle.y-origin.y-sole;
                // Preserve the authored swing and toe roll. Release before a sharp turn
                // or a long frame can drag a planted leg across the other one.
                if (clearance>.105f || clearance<-.12f) return;
                var at=ankle.Ground();
                if (plantedAt!=Time.frameCount-1) plant=at;
                else plant=at+Vector2.ClampMagnitude(plant-at,.065f);
                plantedAt=Time.frameCount;
                float contact=blend*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.018f,.105f,clearance)));
                var sample=Vector2.Lerp(at,plant,contact);
                float floor=map.Natural(sample);
                var target=sample.World(floor+sole+Mathf.Max(0,clearance));
                target=ankle+Vector3.ClampMagnitude(target-ankle,.125f)*contact;

                // Two-link solve in the animated knee plane, preserving twist and bone lengths.
                var a=hip.position;
                var b=knee.position;
                var upper=b-a;
                var lower=ankle-b;
                var axis=(target-a).normalized;
                var bend=Vector3.ProjectOnPlane(upper,ankle-a);
                bend=Vector3.ProjectOnPlane(bend,axis);
                if (bend.sqrMagnitude<.000001f || axis.sqrMagnitude<.5f) return;
                float u=upper.magnitude,v=lower.magnitude;
                if (u<.01f || v<.01f) return;
                float reach=Mathf.Clamp((target-a).magnitude,Mathf.Abs(u-v)+.001f,u+v-.0001f);
                float along=(u*u-v*v+reach*reach)/(2*reach);
                var joint=axis*along+bend.normalized*Mathf.Sqrt(Mathf.Max(0,u*u-along*along));
                thighPose=hip.localRotation;
                shinPose=knee.localRotation;
                bootPose=boot.localRotation;
                var rotation=boot.rotation;
                hip.rotation=Quaternion.FromToRotation(upper,joint)*hip.rotation;
                knee.rotation=Quaternion.FromToRotation(boot.position-knee.position,axis*reach-joint)*knee.rotation;
                float dx=floor-map.Natural(sample+Vector2.right*.18f);
                float dz=floor-map.Natural(sample+Vector2.up*.18f);
                var slope=Quaternion.FromToRotation(Vector3.up,new Vector3(dx,.18f,dz).normalized);
                boot.rotation=Quaternion.RotateTowards(Quaternion.identity,slope,14*contact)*rotation;
                corrected=true;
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
            public float Flat { get; private set; }

            void Include(AnimationState state)
            {
                string name=state.name;
                foreach (var source in active) if (source.Name==name) return;
                state.enabled=true;
                state.weight=0;
                active.Add(new Source { State=state, Name=name });
            }

            public void Begin(Figure f,AnimationState next,float seconds,bool window=false)
            {
                elapsed=0;
                duration=f.Placed && active.Count>0 ? seconds : 0;
                for (int i=0;i<active.Count;i++)
                {
                    var source=active[i];
                    source.Start=source.State.weight;
                    active[i]=source;
                }
                Include(next);
                if (window) { Include(f.High); Include(f.Lift); }
            }

            public void Advance(Figure f,float dt)
            {
                elapsed+=dt;
                float t=duration>0 ? Mathf.SmoothStep(0,1,elapsed/duration) : 1;
                Flat=0;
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
                    state.weight=Mathf.Lerp(source.Start,goal,t);
                    // The renderer can run much faster or slower than a field
                    // step. Advance exactly once, including outgoing gaits.
                    state.speed=0;
                    if (dt>0) state.time+=source.Rate*dt;
                    if (source.Name=="Dive") Flat+=state.weight*Mathf.SmoothStep(0,1,state.normalizedTime/.76f);
                    else if (GroundPose(source.Name)) Flat+=state.weight;
                }
            }
        }

        static float Transition(string from,string to,bool leavingWindow)
        {
            if (to is "Dive" or "Throw" or "Vault") return .1f;
            if (GroundPose(from)!=GroundPose(to)) return to=="Dead" ? .15f : GroundPose(to) ? .51f : .63f;
            if (leavingWindow || TaskPose(from) || TaskPose(to)) return .28f;
            if (to is "Stand" or "Crouch" || from is "Stand" or "Crouch") return .24f;
            return .16f;
        }

        void Walk(Figure f,Motion pose,Quaternion heading,float phase,float dt,bool signal,
            Vector2 point,float height,Structure building)
        {
            var duty=pose.Pose;
            var health=pose.Health;
            float turn=pose.Turn;
            f.Speed = f.Placed ? Mathf.MoveTowards(f.Speed,pose.Speed,dt*13) : pose.Speed;
            bool moving = f.Speed > .22f;
            bool trench = !pose.Indoors && f.SampleWeight>1.09f;
            bool peeking=trench && pose.Firing && pose.Stance!=Stance.Prone && !moving && !pose.Low;
            f.Peek=Mathf.MoveTowards(f.Peek,peeking?1:0,dt*(peeking?6:4));
            if (trench) height = Mathf.Max(height,(f.SamplePoint.Equals(point) ? f.SampleNatural : game.Map.Natural(point))-.98f+.31f*f.Peek);
            if (f.Placed && (point-f.Point).sqrMagnitude<1.44f)
                height=Mathf.MoveTowards(f.DisplayPoint.y,height,dt*(2.1f+f.Speed*.68f));
            if (moving && !trench && !pose.Indoors && !pose.Diving && !pose.Firing && f.Flat<.1f && pose.Stance!=Stance.Prone &&
                duty != Duty.Carrying && health == Condition.Fit && phase>f.VaultUntil+.65f
                && game.Map.CrossesRail(point,(heading*Vector3.back).Ground()))
                f.VaultUntil = phase+.807f;
            float sway = Mathf.Sin(phase*1.32f+f.Phase*12);
            bool window=building!=null && building.CanAdapt && pose.Post>=0 && !pose.Dead && health!=Condition.Unable;
            bool down=pose.Dead || health==Condition.Unable || duty==Duty.Evacuated;
            bool resting=duty is Duty.SeekingShelter or Duty.Resting or Duty.Recovering;
            var tilt = window || down || pose.Throwing || pose.Stance==Stance.Prone ? Quaternion.identity :
                Quaternion.Euler(0,moving || pose.Firing ? turn*7 : sway*(resting ? 1 : 6),moving ? -turn*8 : 0);
            f.Lean=f.Placed ? Quaternion.Slerp(f.Lean,tilt,1-Mathf.Exp(-14*dt)) : tilt;
            f.Body.SetPositionAndRotation(point.World(height),heading*f.Lean);
            if (f.Placed && moving && building==null)
            {
                f.LastPrint += (point-f.Point).magnitude;
                if (f.LastPrint > .96f)
                {
                    f.LastPrint = 0;
                    effects.Print(point,heading,false);
                }
            }

            if (window)
            {
                // Blend compatible poses rather than repeatedly restarting a
                // full-body stand/crouch transition around a binary threshold.
                var low=f.Low ??= f.Animation["Crouch"];
                var high=f.High ??= f.Animation["KneelAim"];
                var lift=f.Lift ??= f.Animation["Aim"];
                if (!f.WindowBlend)
                {
                    f.PendingPose=null;
                    f.Striding=false;
                    f.VaultUntil=0;
                    if (!low.enabled || low.weight==0) low.normalizedTime=f.Phase;
                    if (!high.enabled || high.weight==0) high.normalizedTime=f.Phase;
                    if (!lift.enabled || lift.weight==0) lift.normalizedTime=f.Phase;
                    f.WindowBlend=true;
                    f.Blend.Begin(f,low,f.Flat>.01f ? .63f : .24f,true);
                    f.Clip=low;
                    f.ClipName="Crouch";
                }
                f.Standing=(building.Fortification>0?.22f:.46f)*f.Rise;
                f.Pace=.55f+f.Phase*.14f;
                return;
            }
            // Keep the active window states alive for the outgoing crossfade.
            bool leavingWindow=f.WindowBlend;
            f.WindowBlend=false;
            if (down || pose.Indoors || pose.Diving || pose.Stance==Stance.Prone || pose.Firing) f.VaultUntil=0;
            // Only filter the gait choice; terrain, footprints and contact stay at the sampled position.
            f.Striding=!down && f.Speed>(f.Striding ? .14f : .29f);
            moving=f.Striding;
            string take;
            float pace = .89f+f.Phase*.23f;
            if (pose.Dead) take="Dead";
            else if (duty == Duty.Evacuated || health == Condition.Unable) take = "Down";
            else if (pose.Diving) { take="Dive"; pace=1.25f; }
            else if (pose.Throwing) { take="Throw"; pace=1.1f; }
            else if (duty == Duty.Carrying) take = pose.Dragging ? "Drag" : "Carry";
            else if (phase < f.VaultUntil) { take = "Vault"; pace = 1; }
            else if (moving)
            {
                if (pose.Stance==Stance.Prone) take="Crawl";
                else if (health == Condition.Injured) take="Limp";
                else if (pose.Indoors) take="CrouchWalk";
                else if (duty == Duty.SeekingShelter) take="Scramble";
                else if (pose.Stance==Stance.Crouch || duty==Duty.Assisting) take="CrouchWalk";
                else if (f.Speed > (f.ClipName == "Sprint" ? 3.9f : 4.3f)) take="Sprint";
                else if (f.Speed > (f.ClipName == "Run" ? 1.69f : 1.94f)) take="Run";
                else take=pose.Alert || trench ? "CrouchWalk" : "Walk";
            }
            else if (duty == Duty.Assisting) take = "Help";
            else if (duty == Duty.Working) take = f.Phase>.65f ? "Build" : f.Phase>.32f ? "Dig" : "Work";
            else if (peeking || f.Peek>.44f && pose.Stance!=Stance.Prone) take="Aim";
            else if (pose.Firing) take=pose.Stance==Stance.Prone ? "ProneAim" :
                pose.Low || pose.Stance==Stance.Crouch ? "KneelAim" : "Aim";
            else if (pose.Stance==Stance.Prone) take="Prone";
            else if (pose.Stance==Stance.Crouch || resting || pose.Low || pose.Indoors)
            {
                take="Crouch";
                if (resting) pace=.62f+f.Phase*.14f;
            }
            else if (signal || Mathf.Repeat(phase+39*f.Phase,22)<1.29f) take = "Signal";
            else take = "Stand";

            var previous=f.ClipName;
            var state=previous==take ? f.Clip : f.Animation[take];
            if (state==null)
            {
                take=moving ? "Walk" : "Stand";
                state=f.Animation[take];
            }
            bool once=state.wrapMode==WrapMode.ClampForever;
            // Ignore brief stops and interrupted work samples, but never delay a fall or one-shot.
            if (f.Placed && !leavingWindow && previous!=null && previous!=take && !down && !once &&
                previous!="Down" && !pose.Firing && f.Clip.wrapMode!=WrapMode.ClampForever)
            {
                if (f.PendingPose!=take) { f.PendingPose=take; f.PoseSince=phase; }
                float settle=TaskPose(take) ? .14f : moving || TaskPose(previous) ? .05f : .09f;
                if (phase-f.PoseSince<settle) return;
            }
            f.PendingPose=null;
            if (leavingWindow || previous!=take)
            {
                // A grounded casualty must not stand up to replay the authored fall.
                float start = take=="Dead" && GroundPose(previous) ? 1 :
                    take=="Dive" ? .86f*f.Flat :
                    once || take=="Signal" ? 0 : state.enabled && state.weight>0 ? state.normalizedTime :
                    moving && f.Clip!=null ? Mathf.Repeat(f.Clip.normalizedTime,1) : f.Phase;
                float duration=Transition(previous,take,leavingWindow);
                // Changing stride or starting to aim halfway through a rise
                // must not collapse the remaining height into a short fade.
                if ((!once || take=="Throw") && !down)
                    duration=Mathf.Max(duration,GroundPose(take) ? .51f*(1-f.Flat) : .63f*f.Flat);
                f.Blend.Begin(f,state,duration);
                state.normalizedTime = start;
                f.Clip = state;
                f.ClipName = take;
            }
            float gait=GaitSpeed(take);
            f.Pace=gait>0 ? Mathf.Clamp(f.Speed/(gait*f.Stature),0,1.85f) : pace;
        }

        void Drive(Figure f,Vector2 at,Quaternion heading,Role role,float speed,float turn,float phase,bool digging)
        {
            float altitude = role == Role.Kestrel ? 7.1f : role == Role.Kite ? 5.4f : 0;
            // Natural terrain is fixed. Trucks in Sites bypass Sample; other
            // vehicles already sampled the centre for viewport culling.
            bool moved = !f.Placed || !f.Point.Equals(at);
            if (moved)
                f.GroundHeight = f.SampleCuts>=0 && f.SamplePoint.Equals(at) ? f.SampleNatural : game.Map.Natural(at);
            Quaternion attitude;
            if (altitude > 0)
            {
                float drift = Mathf.Sin(phase*1.81f + f.Phase*10);
                altitude += drift*.19f;
                attitude = Quaternion.Euler(-speed*.42f,drift*2,drift*2-turn*13);
                for (int i=0; i<f.Rotors.Length; ++i)
                    f.Rotors[i].localRotation = Quaternion.Euler(0,phase*(i%2 == 0 ? 1 : -1)*1165,0);
            }
            else
            {
                if (moved)
                {
                    float x = game.Map.Natural(at+Vector2.left)-game.Map.Natural(at+Vector2.right);
                    float z = game.Map.Natural(at+Vector2.down)-game.Map.Natural(at+Vector2.up);
                    f.GroundTilt = Quaternion.FromToRotation(Vector3.up,new Vector3(x,2,z).normalized);
                }
                attitude = f.GroundTilt;
                float travelled = f.Placed ? (at-f.Point).magnitude : 0;
                float steer=-24*turn;
                if (f.Wheels.Length>0 && (moved || f.Steering!=steer || f.Suspension!=groundBlend))
                {
                    f.Steering=steer;
                    f.Suspension=groundBlend;
                    float roll=f.Placed ? Vector2.Dot(at-f.Point,(heading*Vector3.back).Ground()) : 0;
                    f.WheelAngle = Mathf.Repeat(f.WheelAngle-roll*Mathf.Rad2Deg/f.WheelRadius,360);
                    var rotation = Quaternion.Euler(f.WheelAngle,0,0);
                    var front=Quaternion.Euler(0,steer,0)*rotation;
                    var chassis=attitude*heading;
                    for (int i=0;i<f.Wheels.Length;i++)
                    {
                        var pivot=f.Axles[i];
                        f.Wheels[i].localRotation=pivot.z<0 ? front : rotation;
                        if (groundBlend>0)
                        {
                            var offset=chassis*pivot;
                            float surface=game.Map.Natural(at+offset.Ground());
                            float travel=surface+f.WheelRadius-(f.GroundHeight+.026f+offset.y);
                            pivot.y+=Mathf.Clamp(travel,-.115f,.115f)*groundBlend;
                        }
                        f.Wheels[i].localPosition=pivot;
                    }
                }
                f.LastPrint += travelled;
                if (f.LastPrint >= .57f)
                {
                    f.LastPrint = 0;
                    effects.Print(at,heading,true);
                }
            }
            if (f.Boom)
            {
                float stroke = digging ? Mathf.Sin(phase*4.2f) : 0;
                f.Boom.localRotation = Quaternion.Euler(digging ? stroke*9-6 : 3,0,0);
                f.Scoop.localRotation = Quaternion.Euler(stroke*36,0,0);
            }
            var pos = at.World(f.GroundHeight+altitude+.026f);
            f.Body.SetPositionAndRotation(pos,attitude*heading);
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
                b.Clear();
                if (b.LowerPanes) Object.Destroy(b.LowerPanes);
                if (b.UpperPanes) Object.Destroy(b.UpperPanes);
            }
            effects.Dispose();
            land.Dispose();
        }
    }
}
