using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The local scene uses direct sight. The command map and status panels
    // continue to use delivered reports, even when a contact leaves sight.
    public sealed class FieldView
    {
        readonly Transform root;
        readonly Skirmish game;
        readonly Landscape land;
        readonly FieldEffects effects;
        readonly Dictionary<string,GameObject> library = new Dictionary<string,GameObject>();
        readonly Material friendly, rival, neutral, distantPaint;
        readonly Dictionary<(Material,int),Material> painted = new Dictionary<(Material,int),Material>();
        readonly Mesh distantPerson;
        readonly Matrix4x4[] distantPoses = new Matrix4x4[256];
        readonly List<Figure[]> groups = new List<Figure[]>();
        readonly Dictionary<int,Figure> sightings = new Dictionary<int,Figure>();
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
        readonly Dictionary<string,Transform> ghosts = new Dictionary<string,Transform>();
        readonly List<Transform> ghostLine = new List<Transform>();
        Transform ghost;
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
        // are separate meshes from the same Blender model, switched by state.
        sealed class Building
        {
            public Structure Data;
            public Transform Body, Ruin;
            public readonly List<Renderer> Shells = new List<Renderer>();
            public Renderer Shell, ShellDamaged, Roof, RoofDamaged, Sandbags, Bunker, Rubble;
            public Material Paint;
            public float Open;
            public int Shown = -1;
        }

        sealed class Figure
        {
            public Transform Body, Boom, Scoop, Cargo;
            public Animation Animation;
            public AnimationState Clip;
            public Quaternion Bearing = Quaternion.identity;
            public Transform[] Wheels, Rotors;
            public Renderer[] Renderers;
            public bool Shown = true;
            public float WheelAngle, Phase, Speed, LastPrint;
            public float VaultUntil;
            public int SeenAt;
            public bool Placed;
            public Vector2 Point;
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
        }

        Transform Make(string name, int side)
        {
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
                if (renderer.name.EndsWith("_Detail")) renderer.gameObject.layer = DetailLayer;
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
            var body = Make(model,side);
            var f = new Figure { Body = body, Phase = Mathf.Repeat(key*.618f+.243f,1),
                Animation = body.GetComponentInChildren<Animation>(), Renderers = body.GetComponentsInChildren<Renderer>() };
            if (f.Animation)
            {
                f.Animation.playAutomatically = false;
                f.Animation.cullingType = AnimationCullingType.BasedOnRenderers;
                f.Animation.Stop();
                body.localScale = Vector3.one*(.963f + .009f*(key%9));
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
                for (int i=0; i<figures.Length; ++i)
                {
                    Figure f = figures[i] = Create(g.Role.ToString(),g.Party < 0 ? 1 : 0,g.Id*13+i);
                    f.Body.name = $"{g.Call} {i+1}";
                    Show(f,false);
                }
            }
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
            Role.Kite => 1.1f, Role.Kestrel => 8.4f, Role.Warden => 4.1f, Role.Mole => 3.9f, _ => .67f
        };

        Building Raise(Structure data)
        {
            // The two search sites keep their unclaimed paint.
            var b = new Building { Data = data, Body = Place(data.Model,data.Center,data.Id < 2 ? 0 : 1,data.Yaw) };
            foreach (var r in b.Body.GetComponentsInChildren<Renderer>())
            {
                string name = r.name;
                if (Stage(r)) r.enabled = false;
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
        void Buildings(float dt,HashSet<int> open)
        {
            while (buildings.Count < game.Structures.Count) buildings.Add(Raise(game.Structures[buildings.Count]));
            foreach (var b in buildings)
            {
                var s = b.Data;
                int state = s.Collapsed ? 99 : (s.Damaged ? 10 : 0) + s.Fortification;
                if (state != b.Shown)
                {
                    b.Shown = state;
                    bool broken = s.Damaged && !s.Collapsed;
                    foreach (var shell in b.Shells) Toggle(shell,!s.Collapsed && !(broken && b.ShellDamaged));
                    Toggle(b.ShellDamaged,broken);
                    Toggle(b.Rubble,broken);
                    Toggle(b.Sandbags,!s.Collapsed && s.Fortification >= 1);
                    Toggle(b.Bunker,!s.Collapsed && s.Fortification >= 2);
                    if (s.Collapsed && !b.Ruin)
                    {
                        b.Ruin = Place("Ruin",s.Center,1,s.Yaw);
                        if (!Structure.Enterable(s.Model)) b.Ruin.localScale = new Vector3(1,.5f,1)*Mathf.Clamp(s.Radius/3.2f,.4f,1);
                    }
                }
                var roof = s.Collapsed ? null : s.Damaged && b.RoofDamaged ? b.RoofDamaged : b.Roof;
                b.Open = Mathf.MoveTowards(b.Open,open.Contains(s.Id) ? 1 : 0,dt*5.5f);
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

        public void Display(Camera camera,float dt,float phase,float fraction,Dictionary<int,Sighting> picture,HashSet<int> open)
        {
            Levels(camera);
            land.Render(camera);
            Buildings(Time.deltaTime,open);
            SyncGroups();
            Sites(fraction,dt,phase);
            float clock = dt <= 0 ? 0 : Mathf.Clamp(dt/Mathf.Max(.001f,Time.deltaTime),.25f,4);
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
                    Vector3 coordinate=pose.Position.World(game.Map.Elevation(pose.Position));
                    var screen=camera.WorldToViewportPoint(coordinate);
                    bool inFrame=screen.x>-.16f && screen.x<1.16f && screen.y>-.4f && screen.y<1.25f;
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
                    Animate(f,g.Role,pose,phase,dt,clock,g.Pending && i==0);
                }
            }
            if (distantCount>0)
            {
                var batch=new RenderParams(distantPaint) { camera=camera, receiveShadows=false };
                Graphics.RenderMeshInstanced(batch,distantPerson,0,distantPoses,distantCount);
            }
            Contacts(camera,fraction,phase,dt,clock);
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

        void Animate(Figure f,Role role,Motion pose,float phase,float dt,float clock,bool signal)
        {
            bool human=Profile.Roster[(int)role].Human;
            var heading=Heading(f,pose.Facing,dt,human);
            if (human) Walk(f,pose,heading,phase,dt,clock,signal);
            else Drive(f,pose.Position,heading,role,pose.Speed,pose.Turn,phase,pose.Pose==Duty.Working);
            f.DisplayPoint=f.Body.position;
            f.Point=pose.Position;
            f.Placed=true;
        }

        // Enemies any of our people can see right now, by identity, for the HUD.
        public readonly HashSet<int> InSight = new HashSet<int>();

        void Contacts(Camera camera,float fraction,float phase,float dt,float clock)
        {
            game.VisibleEnemies(fraction,visible);
            InSight.Clear();
            foreach (var enemy in visible) InSight.Add(enemy.Key);
            foreach (var enemy in visible)
            {
                var point=enemy.Motion.Position;
                var screen=camera.WorldToViewportPoint(point.World(game.Map.Elevation(point)));
                if (screen.x<-.16f || screen.x>1.16f || screen.y<-.4f || screen.y>1.25f) continue;
                if (!sightings.TryGetValue(enemy.Key,out var f))
                    sightings.Add(enemy.Key,f=Create(enemy.Role.ToString(),-1,enemy.Key));
                Show(f,true);
                f.SeenAt=Time.frameCount;
                Animate(f,enemy.Role,enemy.Motion,phase,dt,clock,false);
            }
            foreach (var f in sightings.Values)
            {
                if (f.SeenAt==Time.frameCount) continue;
                Show(f,false);
                f.Placed=false;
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
                Drive(inbound,p,Heading(inbound,arrival.Direction,dt,false),Role.Warden,0,0,phase,false);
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
                Drive(truck,at,Heading(truck,run.Facing,dt,false),Role.Warden,run.Moving ? 6.77f : 0,0,phase,false);
                truck.Placed = true;
                truck.Point = at;
            }
            foreach (var work in game.WorksInProgress)
            {
                if (work.Type == Works.Trench || work.Type == Works.Fortify) continue;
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
                if (bodies[i] == null && (f.Side > 0 || site.Seen))
                {
                    bodies[i] = Finished(site.Plan.Model,site.Position,site.Yaw,f.Side);
                    if (site.Run != null && f.Side > 0) freight.Add(site.Run,Create("Hauler",1,i+1));
                }
                if (!site.Lost || bodies[i] == null || ruined.Contains(site)) continue;
                ruined.Add(site);
                Object.Destroy(bodies[i].gameObject);
                bodies[i] = Place("Ruin",site.Position,0,site.Yaw);
                bodies[i].localScale = new Vector3(site.Plan.Width/5.8f,.55f,site.Plan.Depth/5.8f);
                if (site.Run != null && freight.TryGetValue(site.Run,out var truck))
                {
                    Show(truck,false);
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
            if (ghost) ghost.gameObject.SetActive(false);
            foreach (var piece in ghostLine) piece.gameObject.SetActive(false);
            if (plan == null || plan.Type == Works.Trench) return;
            ghostTint.SetColor("_BaseColor",valid ? new Color(.55f,1,.62f,.42f) : new Color(1,.38f,.3f,.42f));
            ghostTint.SetTexture("_BaseMap",Texture2D.whiteTexture);
            if (plan.Line)
            {
                if (path == null || path.Count < 2) return;
                int index = 0;
                for (int i = 1; i < path.Count; ++i)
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
                        if (index >= ghostLine.Count) ghostLine.Add(Translucent(Make(plan.Model,1)));
                        var piece = ghostLine[index];
                        if (piece.name != plan.Model)
                        {
                            Object.Destroy(piece.gameObject);
                            piece = ghostLine[index] = Translucent(Make(plan.Model,1));
                        }
                        var p = a+along*((k+.5f)*leg/count);
                        piece.gameObject.SetActive(true);
                        piece.SetPositionAndRotation(p.World(game.Map.Natural(p)+.03f),turn);
                        piece.localScale = new Vector3(1,1,leg/count/Segment(plan.Type));
                        foreach (var r in piece.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(ghostTint);
                    }
                }
                return;
            }
            if (!ghosts.TryGetValue(plan.Model,out ghost))
            {
                ghost = Translucent(Make(plan.Model,1));
                foreach (var r in ghost.GetComponentsInChildren<Renderer>()) if (Stage(r)) r.enabled = false;
                ghosts.Add(plan.Model,ghost);
            }
            ghost.gameObject.SetActive(true);
            ghost.SetPositionAndRotation(at.World(game.Map.Natural(at)+.03f),Quaternion.Euler(0,yaw,0));
            foreach (var r in ghost.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(ghostTint);
        }

        Transform Translucent(Transform t)
        {
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                var slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; ++i) slots[i] = faded;
                r.sharedMaterials = slots;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return t;
        }

        void Walk(Figure f,Motion pose,Quaternion heading,float phase,float dt,float clock,bool signal)
        {
            var point=pose.Position;
            var duty=pose.Pose;
            var health=pose.Health;
            float turn=pose.Turn;
            f.Speed = Mathf.MoveTowards(f.Speed,pose.Speed,dt*13);
            bool moving = f.Speed > .22f;
            float height = game.Map.Elevation(point)+pose.Lift;
            bool trench = game.Map.Sheltered(point);
            if (trench && pose.Lift == 0) height = Mathf.Max(height,game.Map.Natural(point)-.81f);
            if (moving && duty != Duty.Carrying && health == Condition.Fit && phase>f.VaultUntil+.65f
                && game.Map.CrossesRail(point,(heading*Vector3.back).Ground()))
                f.VaultUntil = phase+.807f;
            float sway = Mathf.Sin(phase*1.32f+f.Phase*12);
            var tilt = Quaternion.Euler(0,moving || pose.Firing || pose.Dead ? turn*7 : sway*6,moving ? -turn*8 : 0);
            f.Body.SetPositionAndRotation(point.World(height),heading*tilt);
            if (f.Placed && moving)
            {
                f.LastPrint += (point-f.Point).magnitude;
                if (f.LastPrint > .96f)
                {
                    f.LastPrint = 0;
                    effects.Print(point,heading,false);
                }
            }

            string take;
            float pace = .89f+f.Phase*.23f;
            if (pose.Dead) take="Dead";
            else if (duty == Duty.Evacuated || health == Condition.Unable) take = "Down";
            else if (pose.Diving) { take="Dive"; pace=1.25f; }
            else if (pose.Throwing) { take="Throw"; pace=1.1f; }
            else if (duty == Duty.Carrying) { take = pose.Dragging ? "Drag" : "Carry"; pace = moving ? f.Speed/1.12f : .5f; }
            else if (phase < f.VaultUntil) { take = "Vault"; pace = 1; }
            else if (moving)
            {
                if (pose.Stance==Stance.Prone) { take="Crawl"; pace=f.Speed/.8f; }
                else if (health == Condition.Injured) { take = "Limp"; pace = f.Speed/1.21f; }
                else if (duty == Duty.SeekingShelter) { take = "Scramble"; pace = f.Speed/3.41f; }
                else if (pose.Stance==Stance.Crouch || duty==Duty.Assisting) { take="CrouchWalk"; pace=f.Speed/1.46f; }
                else if (f.Speed > (f.Clip?.name == "Sprint" ? 3.9f : 4.3f)) { take = "Sprint"; pace = f.Speed/5.15f; }
                else if (f.Speed > (f.Clip?.name == "Run" ? 1.69f : 1.94f)) { take = "Run"; pace = f.Speed/3.01f; }
                else if (pose.Alert || trench) { take = "CrouchWalk"; pace = f.Speed/1.06f; }
                else { take = "Walk"; pace = f.Speed/1.36f; }
            }
            else if (duty == Duty.Assisting) take = "Help";
            else if (duty == Duty.Working) take = f.Phase>.65f ? "Build" : f.Phase>.32f ? "Dig" : "Work";
            else if (pose.Firing) take=pose.Stance==Stance.Prone ? "ProneAim" :
                pose.Low || pose.Stance==Stance.Crouch ? "KneelAim" : "Aim";
            else if (pose.Stance==Stance.Prone) take="Prone";
            else if (pose.Stance==Stance.Crouch || duty==Duty.Resting || pose.Low) take="Crouch";
            else if (signal || Mathf.Repeat(phase+39*f.Phase,22)<1.29f) take = "Signal";
            else take = "Stand";

            if (f.Animation[take] == null) take = moving ? "Walk" : "Stand";
            if (f.Clip == null || f.Clip.name != take || !f.Animation.isPlaying && f.Clip.wrapMode != WrapMode.ClampForever)
            {
                var state = f.Animation[take];
                bool once = state.wrapMode == WrapMode.ClampForever || take == "Signal";
                float start = once ? 0 : f.Clip == null ? f.Phase :
                    moving ? Mathf.Repeat(f.Clip.normalizedTime,1) : f.Phase;
                if (f.Clip == null) f.Animation.Play(take);
                else f.Animation.CrossFade(take,take == "Down" || take == "Prone" || take == "ProneAim" ? .42f : .16f);
                state.normalizedTime = start;
                f.Clip = state;
            }
            f.Clip.speed = Mathf.Clamp(pace,.46f,1.49f)*clock;
        }

        void Drive(Figure f,Vector2 at,Quaternion heading,Role role,float speed,float turn,float phase,bool digging)
        {
            float altitude = role == Role.Kestrel ? 7.1f : role == Role.Kite ? 5.4f : 0;
            float drift = Mathf.Sin(phase*1.81f + f.Phase*10);
            Quaternion attitude;
            if (altitude > 0)
            {
                altitude += drift*.19f;
                attitude = Quaternion.Euler(-speed*.42f,drift*2,drift*2-turn*13);
                for (int i=0; i<f.Rotors.Length; ++i)
                    f.Rotors[i].localRotation = Quaternion.Euler(0,phase*(i%2 == 0 ? 1 : -1)*1165,0);
            }
            else
            {
                float x = game.Map.Natural(at+Vector2.left)-game.Map.Natural(at+Vector2.right);
                float z = game.Map.Natural(at+Vector2.down)-game.Map.Natural(at+Vector2.up);
                attitude = Quaternion.FromToRotation(Vector3.up,new Vector3(x,2,z).normalized);
                float travelled = f.Placed ? (at-f.Point).magnitude : 0;
                f.WheelAngle -= travelled*(f.Cargo ? 105 : 94);
                foreach (var wheel in f.Wheels) wheel.localRotation = Quaternion.Euler(f.WheelAngle,0,0);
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
            var pos = at.World(game.Map.Natural(at)+altitude+.026f);
            f.Body.SetPositionAndRotation(pos,attitude*heading);
        }

        public void Dispose()
        {
            effects.Dispose();
            land.Dispose();
        }
    }
}
