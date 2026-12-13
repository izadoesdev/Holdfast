using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The local scene has motion samples for friendly bodies only. The command
    // map, orders, status panels and every opposing figure use delivered reports.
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
        readonly Dictionary<Assignment,Transform> construction = new Dictionary<Assignment,Transform>();
        readonly List<Assignment> finished = new List<Assignment>();
        readonly Dictionary<SupplyRun,Figure> freight = new Dictionary<SupplyRun,Figure>();
        readonly Figure inbound;
        readonly Building[] buildings;
        readonly Material faded;
        readonly MaterialPropertyBlock fade = new MaterialPropertyBlock();
        int completed;

        // One enterable building: its shell, roof, sandbags, timber and damage
        // are separate meshes from the same Blender model, switched by state.
        sealed class Building
        {
            public Structure Data;
            public Transform Body, Ruin;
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
            Place("Command",home,1,-17);
            Place("Stores",home+new Vector2(3,-7.6f),1,-19);
            Place("Stores",home+new Vector2(-8,2),1,71);
            Place("Relay",game.Map.Layout.relays[1],0,0);
            faded = Resources.Load<Material>("Field/Faded");
            buildings = new Building[game.Structures.Count];
            for (int i = 0; i < buildings.Length; ++i) buildings[i] = Raise(game.Structures[i]);
            inbound=Create("Hauler",1,0);
            Show(inbound,false);
            SyncGroups();
        }

        Transform Make(string name, int side)
        {
            if (!library.TryGetValue(name,out var model))
                library.Add(name,model = Resources.Load<GameObject>("Field/Models/"+name));
            var t = Object.Instantiate(model,root,false).transform;
            t.name = name;
            foreach (var renderer in t.GetComponentsInChildren<Renderer>())
            {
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
            if (g.Ready) while (leader+1<g.People.Length && g.People[leader].Condition==Condition.Unable) ++leader;
            var pos = g.Party < 0 ? Member(g,leader) : g.Position.World(game.Map.Elevation(g.Position));
            return pos + Vector3.up*(g.Stats.Travel == Travel.Air ? .45f : 1.05f);
        }

        public Vector3 Member(Group group,int member) => groups[group.Id][member].DisplayPoint;
        public int VisibleGroups => groups.Count;
        public static float Radius(Group group) => group.Role switch
        {
            Role.Kite => 1.5f, Role.Kestrel => 5, Role.Warden => 3.51f, Role.Mole => 3.1f, _ => .67f
        };

        Building Raise(Structure data)
        {
            // The two search sites keep their unclaimed paint.
            var b = new Building { Data = data, Body = Place(data.Model,data.Center,data.Id < 2 ? 0 : 1,data.Yaw) };
            foreach (var r in b.Body.GetComponentsInChildren<Renderer>())
            {
                string name = r.name;
                if (name.EndsWith("_RoofDamaged")) b.RoofDamaged = r;
                else if (name.EndsWith("_Roof")) b.Roof = r;
                else if (name.EndsWith("_ShellDamaged")) b.ShellDamaged = r;
                else if (name.EndsWith("_Sandbags")) b.Sandbags = r;
                else if (name.EndsWith("_Bunker")) b.Bunker = r;
                else if (name.EndsWith("_Rubble")) b.Rubble = r;
                else b.Shell = r;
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
            foreach (var b in buildings)
            {
                var s = b.Data;
                int state = s.Collapsed ? 99 : (s.Damaged ? 10 : 0) + s.Fortification;
                if (state != b.Shown)
                {
                    b.Shown = state;
                    bool broken = s.Damaged && !s.Collapsed;
                    Toggle(b.Shell,!s.Collapsed && !(broken && b.ShellDamaged));
                    Toggle(b.ShellDamaged,broken);
                    Toggle(b.Rubble,broken);
                    Toggle(b.Sandbags,!s.Collapsed && s.Fortification >= 1);
                    Toggle(b.Bunker,!s.Collapsed && s.Fortification >= 2);
                    if (s.Collapsed && !b.Ruin) b.Ruin = Place("Ruin",s.Center,1,s.Yaw);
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
                            float stature=pose.Health==Condition.Unable ? .17f :
                                pose.Pose==Duty.Resting || pose.Pose==Duty.Working ? .72f : 1+.044f*stride;
                            distantPoses[distantCount++]=Matrix4x4.TRS(coordinate,
                                Quaternion.LookRotation(-pose.Facing.World(0)),new Vector3(1.13f,stature,1.13f));
                        }
                        f.Placed=false;
                        continue;
                    }
                    var heading = Heading(f,pose.Facing,dt,g.Stats.Human);
                    if (g.Stats.Human)
                        Walk(f,pose.Position,heading,pose.Speed,pose.Pose,pose.Health,
                            pose.Turn,phase,dt,clock,g.Pending && i==0);
                    else Drive(f,pose.Position,heading,g.Role,pose.Speed,pose.Turn,phase,pose.Pose == Duty.Working);
                    f.DisplayPoint=f.Body.position;
                    f.Point = pose.Position;
                    f.Placed = true;
                }
            }
            if (distantCount>0)
            {
                var batch=new RenderParams(distantPaint) { camera=camera, receiveShadows=false };
                Graphics.RenderMeshInstanced(batch,distantPerson,0,distantPoses,distantCount);
            }
            Contacts(picture,phase,dt,clock,overview);
            effects.Render(camera,phase);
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

        void Contacts(Dictionary<int,Sighting> picture,float phase,float dt,float clock,bool overview)
        {
            foreach (var pair in sightings)
                if (!picture.ContainsKey(pair.Key)) Show(pair.Value,false);
            foreach (var record in picture.Values)
            {
                bool fresh = !overview && game.Ticks-record.At < 130;
                if (!sightings.TryGetValue(record.Key,out var f))
                {
                    if (!fresh) continue;
                    sightings.Add(record.Key,f=Create(record.Shape.ToString(),-1,record.Key));
                }
                bool shown = f.Shown;
                Show(f,fresh);
                if (!fresh) continue;
                bool blend = shown && f.Placed && (record.Position-f.Point).sqrMagnitude < 12*12;
                var stats = Profile.Roster[(int)record.Shape];
                Vector2 point = blend ? Vector2.MoveTowards(f.Point,record.Position,stats.Speed*dt) : record.Position;
                float speed = !blend || dt <= 0 ? 0 : (point-f.Point).magnitude/dt;
                var heading = Heading(f,record.Facing,dt,stats.Human);
                if (stats.Human) Walk(f,point,heading,speed,Duty.Waiting,Condition.Fit,0,phase,dt,clock,false);
                else Drive(f,point,heading,record.Shape,speed,0,phase,false);
                f.Point = point;
                f.Placed = true;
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
            while (completed < game.Sites.Count)
            {
                var site = game.Sites[completed++];
                Place(site.Type==Works.ForwardBase?"Command":"Clinic",site.Position,1,-15);
                if (site.Run != null) freight.Add(site.Run,Create("Hauler",1,completed));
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
                if (work.Type == Works.Trench || work.Type == Works.Fortify || work.Elapsed <= 0) continue;
                string stage = work.Progress < .29f ? "Stores" : "Frame";
                if (construction.TryGetValue(work,out var t))
                {
                    if (stage == t.name) continue;
                    Object.Destroy(t.gameObject);
                }
                construction[work] = Place(stage,work.Start,1,-15);
                if (work.Type==Works.ForwardBase && stage=="Frame")
                    construction[work].localScale=new Vector3(1.55f,1.24f,1.47f);
            }
            foreach (var pair in construction)
                if (!game.WorksInProgress.Contains(pair.Key)) finished.Add(pair.Key);
            foreach (var work in finished)
            {
                Object.Destroy(construction[work].gameObject);
                construction.Remove(work);
            }
            finished.Clear();
        }

        void Walk(Figure f, Vector2 point, Quaternion heading, float speed, Duty duty,
                  Condition health,float turn,float phase,float dt,float clock,bool signal)
        {
            f.Speed = Mathf.MoveTowards(f.Speed,speed,dt*13);
            bool moving = f.Speed > .22f;
            float height = game.Map.Elevation(point);
            bool trench = game.Map.Sheltered(point);
            if (trench) height = Mathf.Max(height,game.Map.Natural(point)-.95f);
            if (moving && duty != Duty.Carrying && health == Condition.Fit && phase>f.VaultUntil+.65f
                && game.Map.CrossesRail(point,(heading*Vector3.back).Ground()))
                f.VaultUntil = phase+.807f;
            float sway = Mathf.Sin(phase*1.32f+f.Phase*12);
            var tilt = Quaternion.Euler(0,moving ? turn*7 : sway*6,moving ? -turn*8 : 0);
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
            if (duty == Duty.Evacuated || health == Condition.Unable) take = "Down";
            else if (duty == Duty.Carrying) take = "Carry";
            else if (phase < f.VaultUntil) { take = "Vault"; pace = 1; }
            else if (moving)
            {
                if (health == Condition.Injured) { take = "Limp"; pace = f.Speed/1.21f; }
                else if (duty == Duty.SeekingShelter) { take = "Scramble"; pace = f.Speed/3.41f; }
                else if (f.Speed > (f.Clip?.name == "Run" ? 1.69f : 1.94f))
                    { take = "Run"; pace = f.Speed/3.01f; }
                else { take = "Walk"; pace = f.Speed/1.36f; }
            }
            else if (duty == Duty.Assisting) take = "Help";
            else if (duty == Duty.Working) take = "Work";
            else if (duty == Duty.Resting || trench || health == Condition.Injured) take = "Crouch";
            else if (signal || Mathf.Repeat(phase+39*f.Phase,22)<1.29f) take = "Signal";
            else take = "Stand";

            if (f.Clip == null || f.Clip.name != take || !f.Animation.isPlaying)
            {
                var state = f.Animation[take];
                float start = take == "Signal" || take == "Vault" ? 0 : f.Clip == null ? f.Phase :
                    moving ? Mathf.Repeat(f.Clip.normalizedTime,1) : f.Phase;
                if (f.Clip == null) f.Animation.Play(take);
                else f.Animation.CrossFade(take,take == "Down" ? .42f : .16f);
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
