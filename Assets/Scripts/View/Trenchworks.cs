using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // Dug trenches drawn as whole works instead of one repeated piece per metre:
    // duckboards on the floor; walls revetted bay by bay with planks, corrugated
    // sheet or woven stakes, or left as bare earth; posts at the corners; loose
    // sandbags along the parapet that faces the enemy and a few on the parados.
    // Each run of joined cuts gets its own seeded look, junctions stay open, and
    // only the stretch where digging goes on is rebuilt.
    public sealed partial class Trenchworks
    {
        // The trough Battlefield.Deformation cuts: 1.23 m deep, floor out to
        // 0.68 m from the line, ground level again at about 1.16 m, and a spoil
        // lip about 0.2 m high around 1.42 m out.
        const float Depth = 1.23f, FloorHalf = .66f, TopHalf = 1.17f, LipHalf = 1.46f, LipRise = .2f;
        const float CrestOuter = LipHalf-.04f, Spill = .45f;
        // Each metre of a job becomes one straight cut. A planned bend may
        // be up to half a metre from the chord that eventually spans it.
        const float JoinRadius = .501f;
        const int ChunkCuts = 10;
        internal const float LandingHalfWidth = .57f;

        enum Revetment { Planks, Sheet, Wattle, Earth }

        sealed class Chunk
        {
            public readonly Mesh Mesh;
            public readonly List<Vector2> BagPositions = new(32);
            public bool Dirty;
            public readonly int First;
            public int End;
            Vector2 low, high;
            public float Reach = JoinRadius;

            public Chunk(Mesh mesh,int first,Vector2 start)
            {
                Mesh=mesh;
                First=End=first;
                low=high=start;
            }

            // The mesh can lag behind the cut, including at a new chunk's seam.
            public void Append(Vector2 point)
            {
                ++End;
                low=Vector2.Min(low,point);
                high=Vector2.Max(high,point);
            }

            public bool Overlaps(Vector2 min,Vector2 max,float reach)
            {
                // Keep touching edges despite rounding in the line projection.
                reach+=.001f;
                return low.x<=max.x+reach && high.x>=min.x-reach &&
                    low.y<=max.y+reach && high.y>=min.y-reach;
            }

            public bool Covers(Run run)
            {
                for (int i=First;i<End;i++)
                {
                    var a=run.Points[i];
                    var b=run.Points[i+1];
                    if (!Overlaps(a,a,0) || !Overlaps(b,b,0) || Reach<run.Cuts[i].reach ||
                        (run.Ring && Reach<RingReach(a,b))) return false;
                }
                return true;
            }
        }

        sealed class Run
        {
            public readonly List<Vector2> Points = new List<Vector2>();
            public readonly List<(int bay,float reach,List<Vector2> rims)> Cuts = new();
            public readonly List<Chunk> Chunks = new();
            public readonly List<Vector2> Openings = new();
            // Where the last cut begins in its mesh, before the end cap and steps.
            public (int cut,int vertices,int indices,int bags) Tail;
            public Vector2 Mid;
            public float Reach;
            public readonly List<(int chunk,Vector2 foot,Vector2 sill)> Steps = new();
            public uint Seed;
            public int Front;
            public int Waiting;
            public bool Ring;
            public bool Closed => Points.Count > 1 && Points[0] == Points[^1];

            // Record the area tested by this cut, even before its first
            // junction. An opening there can change what the mesh contains.
            public bool Open(Vector2 p, float reach)
            {
                Reach = Mathf.Max(Reach,(p-Mid).magnitude+reach);
                foreach (var at in Openings)
                    if ((at-p).sqrMagnitude < reach*reach) return true;
                return false;
            }
        }

        readonly Battlefield field;
        readonly Transform parent;
        readonly Material material;
        readonly List<Run> runs = new List<Run>();
        readonly HashSet<Vector2> landings = new();
        int knownHubs;
        readonly List<Vector3> positions = new List<Vector3>(8192);
        readonly List<Vector3> normals = new List<Vector3>(8192);
        readonly List<Color32> colors = new List<Color32>(8192);
        readonly List<Vector2> grains = new List<Vector2>(8192);
        readonly List<int> triangles = new List<int>(16384);
        readonly List<Vector3> crest = new(12);
        readonly List<(Vector2 a,Vector2 b,float width)> nearby = new();
        readonly List<(Vector2 at,Vector2 edge)> ribs = new();
        readonly List<(int first,int last)> exposed = new();
        List<Vector2> rims;
        readonly Dictionary<Vector2Int,List<FieldView.ContactShape>> parapets = new();
        List<Vector2> laying;

        public Trenchworks(Battlefield map, Transform root)
        {
            field = map;
            parent = root;
            material = new Material(Resources.Load<Shader>("Field/Earthworks")) { name = "Earthworks" };
            if (map.Layout.Id==District.Frostmill) BuildStation();
        }

        public void Dispose()
        {
            foreach (var run in runs)
                foreach (var chunk in run.Chunks) Object.Destroy(chunk.Mesh);
            foreach (var section in railway) Object.Destroy(section);
            Object.Destroy(material);
        }

        // One more dug metre. It extends the run it continues, or starts a run,
        // opening a gap in any trench it starts on or reaches.
        public void Add(Vector2 a, Vector2 b)
        {
            if ((b-a).sqrMagnitude < 1e-6f) return;
            Run run = null;
            foreach (var r in runs)
                if (!r.Closed && (r.Points[^1]-a).sqrMagnitude < 1e-4f) { run = r; break; }
            if (run == null)
            {
                run = new Run { Seed = Hash(a) };
                run.Points.Add(a);
                // Sandbags go on the side that faces the other side's main FOB.
                var mid = (a+b)*.5f;
                var enemy = (mid-field.Yard).sqrMagnitude < (mid-field.Opposite).sqrMagnitude ? field.Opposite : field.Yard;
                run.Front = Vector2.Dot(Vector2.Perpendicular(b-a),enemy-mid) >= 0 ? 1 : -1;
                runs.Add(run);
            }
            // Use the same seam for the clearance checks and the built mesh.
            a=run.Points[^1];
            if ((b-a).sqrMagnitude < 1e-6f) return;
            int cut = run.Points.Count-1;
            var heading = b-a;
            int bay = 0;
            if (cut > 0)
            {
                var before = run.Points[cut]-run.Points[cut-1];
                bay = run.Cuts[cut-1].bay+(Vector2.Angle(before,heading) > 12 ? 1 : 0);
            }
            run.Points.Add(b);
            run.Cuts.Add((bay,0,new List<Vector2>(8)));
            int chunk = cut/ChunkCuts;
            if (run.Chunks.Count <= chunk)
            {
                var mesh = new Mesh { name = "Trench works" };
                mesh.MarkDynamic();
                var body = new GameObject("Trench works",typeof(MeshFilter),typeof(MeshRenderer));
                body.transform.SetParent(parent,false);
                body.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = body.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                run.Chunks.Add(new Chunk(mesh,cut,a));
            }
            var tip=run.Chunks[chunk];
            tip.Append(b);
            Debug.Assert(tip.End==run.Cuts.Count && tip.Covers(run));
            Mark(run,chunk);
            // The cap at the old end comes off.
            if (chunk > 0 && cut%ChunkCuts == 0) Mark(run,chunk-1);
            if (run.Closed)
            {
                Mark(run,0);
                if (cut+1==Skirmish.PostRingSides)
                    foreach (var hub in field.TrenchHubs)
                    {
                        if (hub.Plan.Type!=Works.Outpost || Mathf.Abs((hub.Center-b).magnitude-Skirmish.PostRadius)>.01f) continue;
                        // The clockwise ring has an outward lip all the way
                        // around. Open the inner wall at the deck's steps.
                        run.Ring=true;
                        run.Front=1;
                        var foot=hub.Sill(0);
                        AddSteps(run,0,foot,hub.Center+hub.Normal(0)*1.1f);
                        // The ring can close before any of its meshes have been built.
                        for (int c=0;c<run.Chunks.Count;c++)
                        {
                            var part=run.Chunks[c];
                            for (int i=part.First;i<part.End;i++)
                                part.Reach=Mathf.Max(part.Reach,RingReach(run.Points[i],run.Points[i+1]));
                            Mark(run,c);
                        }
                        break;
                    }
            }
            // Either arm can arrive first. A returning cut can take the
            // bank before its centre reaches the junction.
            // Steps and ring bags also sit on the half-metre brush lattice.
            var low=Vector2.Min(a,b);
            var high=Vector2.Max(a,b);
            foreach (var other in runs)
            {
                foreach (var step in other.Steps)
                    if (Battlefield.DistanceToLine(step.foot,a,b)<=Landscape.CutReach+(step.sill-step.foot).magnitude)
                        Mark(other,step.chunk);
                bool overlaps=false;
                foreach (var part in other.Chunks)
                {
                    if (!part.Overlaps(low,high,part.Reach)) continue;
                    overlaps=true;
                    for (int i=part.First;i<part.End;i++)
                    {
                        if (other==run && i>=cut-1) break;
                        var p=other.Points[i];
                        var q=other.Points[i+1];
                        if (other!=run)
                        {
                            if (cut==0) Join(run,a,other,p,q);
                            Join(run,b,other,p,q);
                        }
                        if (other.Ring && Battlefield.DistanceToLine((p+q)*.5f,a,b)<=RingReach(p,q))
                            Mark(other,i/ChunkCuts);
                        else RefreshBank(other,i,a,b,CrestOuter);
                    }
                }
                if (other==run || !overlaps) continue;
                Join(other,other.Points[0],run,a,b);
                Join(other,other.Points[^1],run,a,b);
            }
            for (int i=0;i<knownHubs;i++) Connect(field.TrenchHubs[i],run,cut);
        }

        static float RingReach(Vector2 a,Vector2 b) => Landscape.CutReach+LipHalf+(b-a).magnitude;

        void RefreshBank(Run run,int i,Vector2 a,Vector2 b,float width)
        {
            var (_,reach,edges)=run.Cuts[i];
            if (Battlefield.DistanceToLine((run.Points[i]+run.Points[i+1])*.5f,a,b)>reach) return;
            foreach (var rim in edges)
            {
                if (!Undercut(rim,a,b,width)) continue;
                if (i<run.Tail.cut) run.Tail=default;
                Mark(run,i/ChunkCuts);
                return;
            }
        }

        // Keep caps and loose details off a join. The actual dug arms
        // determine which side of each bank is open.
        void Join(Run branch, Vector2 p, Run trunk, Vector2 a, Vector2 b)
        {
            var q = Battlefield.NearestOnLine(p,a,b);
            if ((p-q).sqrMagnitude > JoinRadius*JoinRadius) return;
            Opening(trunk,p);
            Opening(branch,p);
        }

        void Opening(Run run, Vector2 at)
        {
            if (run.Openings.Contains(at)) return;
            run.Openings.Add(at);
            foreach (var part in run.Chunks)
            {
                if (!part.Overlaps(at,at,part.Reach)) continue;
                for (int i=part.First;i<part.End;i++)
                {
                    float reach = run.Cuts[i].reach;
                    var mid = (run.Points[i]+run.Points[i+1])*.5f;
                    if ((at-mid).sqrMagnitude < reach*reach) Mark(run,i/ChunkCuts);
                }
            }
        }

        // Only a real cut touching a finished foundation gets steps. Either job
        // may finish first; a cancelled plan never opens a hole in a wall.
        void Connect(TrenchHub hub,Run run,int cut=-1)
        {
            // Outposts connect at floor level with a real continuation of the cut.
            if (hub.Plan.Type==Works.Outpost || !hub.Active) return;
            float reach=hub.Plan.Radius+4;
            if (cut>=0) { TryCut(cut); return; }
            foreach (var part in run.Chunks)
            {
                if (!part.Overlaps(hub.Center,hub.Center,reach)) continue;
                for (int i=part.First;i<part.End;i++) TryCut(i);
            }

            void TryCut(int i)
            {
                var a=run.Points[i];
                if ((hub.Center-a).sqrMagnitude>reach*reach) return;
                for (int face=0;face<4;face++)
                {
                    var port=hub.Port(face);
                    if (Battlefield.DistanceToLine(port,a,run.Points[i+1])>JoinRadius || !landings.Add(port)) continue;
                    AddSteps(run,i/ChunkCuts,port,hub.Sill(face));
                }
            }
        }

        void AddSteps(Run run,int chunk,Vector2 foot,Vector2 sill)
        {
            Opening(run,foot);
            run.Steps.Add((chunk,foot,sill));
            Mark(run,chunk);
            var low=Vector2.Min(foot,sill);
            var high=Vector2.Max(foot,sill);
            foreach (var other in runs)
            foreach (var part in other.Chunks)
            {
                if (!part.Overlaps(low,high,part.Reach)) continue;
                for (int i=part.First;i<part.End;i++) RefreshBank(other,i,foot,sill,LandingHalfWidth);
            }
        }

        void Mark(Run run, int chunk)
        {
            var part=run.Chunks[chunk];
            if (part.Dirty) return;
            part.Dirty = true;
            ++run.Waiting;
            ++waiting;
        }

        int waiting;
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        // What one frame may spend rebuilding trench meshes. At least one goes each frame.
        const double FrameMs = .6;

        // Rebuild what changed, nearest the camera first, within a frame's
        // share of time. The ground is already cut, so a stretch whose boards
        // and bags follow a frame or two later shows nothing missing.
        public void Update(Camera camera = null)
        {
            while (knownHubs<field.TrenchHubs.Count)
            {
                var hub=field.TrenchHubs[knownHubs++];
                foreach (var run in runs) Connect(hub,run);
            }
            if (waiting == 0) return;
            clock.Restart();
            var eye = camera != null ? camera.transform.position.Ground() : Vector2.zero;
            do
            {
                Run nearest = null;
                int chunk = 0;
                float best = float.MaxValue;
                foreach (var run in runs)
                {
                    if (run.Waiting == 0) continue;
                    for (int c = 0; c < run.Chunks.Count; ++c)
                    {
                        var part=run.Chunks[c];
                        if (!part.Dirty) continue;
                        float d = camera == null ? 0 : (run.Points[part.First]-eye).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        nearest = run;
                        chunk = c;
                    }
                }
                nearest.Chunks[chunk].Dirty = false;
                --nearest.Waiting;
                --waiting;
                Build(nearest,chunk);
            }
            while (waiting > 0 && (camera == null || clock.Elapsed.TotalMilliseconds < FrameMs));
        }

        static uint Hash(Vector2 p) =>
            ((uint)Mathf.RoundToInt(p.x*16)*73856093u ^ (uint)Mathf.RoundToInt(p.y*16)*19349663u) | 1u;

        // A repeatable number in [0,1) for one piece of one run.
        static float Roll(uint seed, int a, int b = 0)
        {
            uint h = seed ^ (uint)a*0x9E3779B1u ^ (uint)b*0x85EBCA77u;
            h ^= h >> 15; h *= 0x2C1B3C6Du;
            h ^= h >> 12; h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF)/16777216f;
        }

        static Revetment Style(uint seed, int bay)
        {
            float r = Roll(seed,bay,91);
            return r < .44f ? Revetment.Planks : r < .68f ? Revetment.Sheet : r < .88f ? Revetment.Wattle : Revetment.Earth;
        }

        // Palette, in sRGB, converted for the linear-space shader.
        static readonly Color[] timber = { Rgb(122,96,68), Rgb(108,88,64), Rgb(134,110,80), Rgb(98,84,70), Rgb(116,100,84), Rgb(140,116,86) };
        static readonly Color[] boards = { Rgb(84,70,55), Rgb(76,64,52), Rgb(96,79,60), Rgb(70,61,52) };
        static readonly Color[] sheets = { Rgb(116,112,104), Rgb(104,102,98), Rgb(132,90,60), Rgb(118,80,58), Rgb(96,92,86) };
        static readonly Color[] withies = { Rgb(104,88,64), Rgb(92,76,54), Rgb(114,98,72) };
        static readonly Color[] bags = { Rgb(146,128,92), Rgb(128,118,84), Rgb(138,122,90), Rgb(116,106,78), Rgb(154,138,102), Rgb(124,110,86) };
        static readonly Color post = Rgb(86,70,54), soil = Rgb(92,72,54);

        static Color Rgb(int r, int g, int b) => new Color(r/255f,g/255f,b/255f).linear;

        uint seed;
        int piece;

        Color32 Tone(Color[] palette, float y = Depth, float floor = 0, float vary = .1f)
        {
            var c = palette[(int)(Roll(seed,piece+1,7)*palette.Length)%palette.Length];
            return Tone(c,y,floor,vary);
        }

        Color32 Tone(Color c, float y = Depth, float floor = 0, float vary = .1f)
        {
            ++piece;
            float shade = (1-vary+2*vary*Roll(seed,piece,13))*Mathf.Lerp(.5f,1,Mathf.Clamp01((y-floor)/Depth));
            return (Color32)(c*shade);
        }

        void Build(Run run, int chunk)
        {
            int cuts = run.Points.Count-1;
            var part=run.Chunks[chunk];
            int from = part.First, to = part.End;
            Debug.Assert(from==chunk*ChunkCuts && to==Mathf.Min(cuts,from+ChunkCuts));
            var mesh = part.Mesh;
            // Keep the prefix only while no returning cut has taken its bank.
            bool open = !run.Closed && run.Openings.Count == 0;
            var tail = run.Tail;
            int kept = 0;
            if (open && tail.cut > from && tail.cut < to)
            {
                mesh.GetVertices(positions);
                mesh.GetNormals(normals);
                mesh.GetColors(colors);
                mesh.GetUVs(0,grains);
                mesh.GetTriangles(triangles,0);
                int trim = positions.Count-tail.vertices;
                positions.RemoveRange(tail.vertices,trim);
                normals.RemoveRange(tail.vertices,trim);
                colors.RemoveRange(tail.vertices,trim);
                grains.RemoveRange(tail.vertices,trim);
                triangles.RemoveRange(tail.indices,triangles.Count-tail.indices);
                from = tail.cut;
                kept = tail.bags;
            }
            else
            {
                positions.Clear(); normals.Clear(); colors.Clear(); grains.Clear(); triangles.Clear();
            }
            // A new junction can remove part of a parapet. Retire the old
            // contacts together with the mesh, including its upper course.
            laying=part.BagPositions;
            for (int j=kept;j<laying.Count;j++)
            {
                var point=laying[j];
                var cell=parapets[Vector2Int.FloorToInt(point)];
                for (int i=cell.Count-1;i>=0;i--)
                    if (cell[i].At.Equals(point)) { cell.RemoveAt(i); break; }
            }
            laying.RemoveRange(kept,laying.Count-kept);
            seed = run.Seed;
            var start = Joint(run,from);
            for (int i = from; i < to; ++i)
            {
                if (i == cuts-1) run.Tail = open ? (i,positions.Count,triangles.Count,laying.Count) : default;
                var end = Joint(run,i+1);
                Segment(run,i,cuts,start,end);
                // Prefix cuts can survive a tail rebuild, so never shrink their reach.
                part.Reach=Mathf.Max(part.Reach,run.Reach);
                start = end;
            }
            Debug.Assert(part.Covers(run));
            foreach (var step in run.Steps)
                if (step.chunk==chunk) Landing(step.foot,step.sill,run.Ring);
            Upload(mesh);
        }

        void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0,grains);
            mesh.SetTriangles(triangles,0);
        }

        Vector3 Surface(Vector2 p, float offset) => p.World(Landscape.RootHeight(field,p,offset));

        // The boards can keep their mitre after the wider lip runs out of room.
        const float WallInset = .06f;
        static (Vector2 floor,Vector2 bank) Joint(Run run, int j)
        {
            var points = run.Points;
            int last = points.Count-1;
            if ((j == 0 || j == last) && !run.Closed) return default;
            var back = points[j]-points[j == 0 ? last-1 : j-1];
            var next = points[j == last ? 1 : j+1]-points[j];
            var u = back.normalized;
            var v = next.normalized;
            // The required run is width * tan(turn/2) = width * |u-v| / |u+v|.
            float scale = (u+v).sqrMagnitude;
            float limit=Mathf.Min(back.sqrMagnitude,next.sqrMagnitude)*scale;
            float turn=(u-v).sqrMagnitude;
            const float width=TopHalf-WallInset;
            if (width*width*turn>=limit) return default;
            var joint=Vector2.Perpendicular(u+v)*(2/scale);
            return (joint,LipHalf*LipHalf*turn>=limit ? default : joint);
        }

        // The brush keeps the deepest cut. Where a second cut has taken
        // the crest, leave its excavated slope clear down to the boards.
        static bool Undercut(Vector2 rim,Vector2 a,Vector2 b,float width) =>
            (rim-Battlefield.NearestOnLine(rim,a,b)).sqrMagnitude < width*width;

        void Surroundings(Run run,int cut,float radius)
        {
            rims=run.Cuts[cut].rims;
            rims.Clear();
            nearby.Clear();
            run.Reach=radius+CrestOuter;
            foreach (var other in runs)
            {
                foreach (var part in other.Chunks)
                {
                    if (!part.Overlaps(run.Mid,run.Mid,run.Reach)) continue;
                    for (int i=part.First;i<part.End;i++)
                    {
                        if (other==run && i==cut) continue;
                        var a=other.Points[i];
                        var b=other.Points[i+1];
                        if (Battlefield.DistanceToLine(run.Mid,a,b)<=run.Reach) nearby.Add((a,b,CrestOuter));
                    }
                }
                // The landing can extend past its chunk. Its width fits inside the crest allowance.
                foreach (var step in other.Steps)
                    if (Battlefield.DistanceToLine(run.Mid,step.foot,step.sill)<=run.Reach)
                        nearby.Add((step.foot,step.sill,LandingHalfWidth));
            }
        }

        // Keep only points that a later cut could still take away.
        bool ClearRim(Vector2 point)
        {
            foreach (var (a,b,width) in nearby)
                if (Undercut(point,a,b,width)) return false;
            rims.Add(point);
            return true;
        }

        // Check the same ribs the bank will use. A junction can expose
        // either end of a bank, including only part of a rounded corner.
        void Exposed(Vector2 a,Vector2 b,Vector2 start,Vector2 end,float span)
        {
            exposed.Clear();
            ribs.Clear();
            int count=Mathf.Max(1,Mathf.RoundToInt(span/.32f)), first=-1;
            for (int i=0;i<=count;i++)
            {
                float t=(float)i/count;
                var at=i==count ? b : Vector2.Lerp(a,b,t);
                var edge=i==count ? end : Vector2.Lerp(start,end,t);
                if (a==b && i!=0 && i!=count) edge.Normalize();
                ribs.Add((at,edge));
                bool clear=ClearRim(at+edge*LipHalf);
                if (clear)
                {
                    if (first<0) first=i;
                    if (i<count) continue;
                }
                int last=clear ? i : i-1;
                if (first>=0 && first<last) exposed.Add((first,last));
                first=-1;
            }
        }

        // The long edges of the slats follow the local grade.
        void Board(Vector2 a, Vector2 b, float offset)
        {
            var start = Surface(a,offset);
            var end = Surface(b,offset);
            var span = (end-start)*.5f;
            var side = Vector3.Cross(span,Vector3.up).normalized;
            Block((start+end)*.5f,span,Vector3.Cross(side,span).normalized*.016f,side*.055f,Tone(boards,0),0);
        }

        // One dug metre: floor, walls and banks, including the rounded end of the cut.
        void Segment(Run run, int i, int cuts, (Vector2 floor,Vector2 bank) entry, (Vector2 floor,Vector2 bank) exit)
        {
            var a = run.Points[i];
            var b = run.Points[i+1];
            float length = (b-a).magnitude;
            var dir = (b-a)/length;
            var left = Vector2.Perpendicular(dir);
            var start=entry.bank==default ? left : entry.bank;
            var end=exit.bank==default ? left : exit.bank;
            run.Mid = (a+b)*.5f;
            Surroundings(run,i,length*.5f+(LipHalf+Spill)*Mathf.Max(start.magnitude,end.magnitude));
            if (entry.bank==default && (i>0 || run.Closed))
            {
                var incoming = (a-run.Points[i == 0 ? cuts-1 : i-1]).normalized;
                float outside = Mathf.Sign(Vector2.Dot(incoming,left));
                RoundBank(a,Vector2.Perpendicular(incoming)*outside,(incoming-dir).normalized,left*outside);
            }
            piece = i*977;
            int bay = run.Cuts[i].bay;
            bool bayStart = i == 0 || run.Cuts[i-1].bay != bay;
            var style = run.Ring ? Revetment.Planks : Style(run.Seed,bay);

            // Duckboards on two runners, a few slats missing or knocked askew.
            var floorStart=entry.floor==default ? left : entry.floor;
            var floorEnd=exit.floor==default ? left : exit.floor;
            for (int side = -1; side <= 1; side += 2)
            {
                var p = Surface(a+floorStart*(side*.3f),.035f-Depth);
                var q = Surface(b+floorEnd*(side*.3f),.035f-Depth);
                var runner = Tone(boards,0);
                Course(p,q,Vector3.up*.03f,Vector3.up*.03f,floorStart.World(0)*.04f,floorEnd.World(0)*.04f,runner,runner,0);
            }
            int slats = Mathf.Max(1,Mathf.RoundToInt(length/.25f));
            for (int s = 0; s < slats; ++s)
            {
                if (Roll(seed,i,200+s) < .05f) continue;
                float t = (s+.5f)/slats;
                var at = Vector2.Lerp(a,b,t);
                float skew = (Roll(seed,i,300+s)-.5f)*.1f;
                var across = (Vector2.Lerp(floorStart,floorEnd,t)+dir*skew)*(FloorHalf-.08f);
                Board(at-across,at+across,.075f-Depth+Roll(seed,i,400+s)*.012f);
            }

            bool frontBank=false, backBank=false;
            for (int side = -1; side <= 1; side += 2)
            {
                var outward = left*side;
                bool front = side == run.Front;
                // Two turns can consume the inside crest of a short chord.
                // Leave that bank bare instead of folding the wall back.
                float turn = Vector2.Dot(end-start,dir)*side;
                float span = length+turn*LipHalf;
                if (span <= 0) continue;
                float spill = turn < 0 ? Mathf.Min(Spill,span/-turn) : Spill;
                Exposed(a,b,start*side,end*side,span);
                foreach (var (first,last) in exposed)
                {
                    var (p,u)=ribs[first];
                    var (q,v)=ribs[last];
                    piece = (int)Hash(run.Mid+outward*FloorHalf);
                    Wall(p,q,u,v,style,i,side,bay);
                    if (first==0 && (bayStart || i%2 == 0)) Post(p+u*(FloorHalf-.1f),u);
                    Bank(first,last,spill);
                    float from=(float)first/(ribs.Count-1), to=(float)last/(ribs.Count-1);
                    if (first==0 && last==ribs.Count-1)
                    {
                        if (front) frontBank=true;
                        else backBank=true;
                    }
                    if (run.Ring && front) RingRim(run,a,b,outward,i,from,to);
                    else Parapet(run,dir,outward,span*(to-from),front,i,side);
                }
            }
            if (bayStart && (!run.Ring || i%(Skirmish.PostRingSides/4)==1) && !run.Open(a,1.6f))
                Props(run,i,a,dir,left,frontBank,backBank);
            if (!run.Closed)
            {
                if (i == 0 && !run.Open(a,.6f)) RoundBank(a,left,-dir,-left);
                if (i == cuts-1 && !run.Open(b,.6f)) RoundBank(b,-left,dir,left);
            }
            run.Cuts[i] = (bay,run.Reach,rims);
        }

        // The narrowing cut admits much less sky at the foot. Shade the actual
        // edges of each course so the gradient follows the bank even on a slope.
        static Color32 Exposure(Color tint, float height) => tint*(.26f+1.08f*height*height);

        // The floor and crest have different runs around a bend. Interpolate
        // between their four actual heights, never a single slope for both ends.
        void Wall(Vector2 a, Vector2 b, Vector2 start, Vector2 end, Revetment style, int i, int side, int bay)
        {
            var lowA = Surface(a+start*(FloorHalf-WallInset),-Depth);
            var lowB = Surface(b+end*(FloorHalf-WallInset),-Depth);
            var highA = Surface(a+start*(TopHalf-WallInset),-.03f);
            var highB = Surface(b+end*(TopHalf-WallInset),-.03f);
            var forward = (b-a).normalized.World(0);
            var slopeA = highA-lowA;
            var slopeB = highB-lowB;
            var inA = -start.World(0);
            var inB = -end.World(0);
            float length = Vector3.Dot((highB-highA+lowB-lowA)*.5f,forward);
            float floor = (lowA.y+lowB.y)*.5f;
            switch (style)
            {
                case Revetment.Planks:
                {
                    // A board now and then has gone, and the rest sag a little.
                    const int rows = 4;
                    for (int r = 0; r < rows; ++r)
                    {
                        if (Roll(seed,i*7+side,520+r) < .07f) continue;
                        float t = (r+.5f)/rows;
                        // Sag and setback belong to the joint, too.
                        Vector3 Offset(Vector2 at, Vector3 inward)
                        {
                            int key = (int)Hash(at)*side;
                            float sag = (Roll(seed,key,540+r)-.5f)*.05f;
                            return inward*(.02f+Roll(seed,key,500+r)*.012f)+Vector3.up*sag;
                        }
                        var p = lowA+slopeA*t+Offset(a,inA);
                        var q = lowB+slopeB*t+Offset(b,inB);
                        // A plank keeps its colour and grain between bends, even
                        // across mesh boundaries or a missing neighbouring board.
                        piece = side*(1+bay*rows+r);
                        Color plank = Tone(timber);
                        Course(p,q,slopeA*(.47f/rows),slopeB*(.47f/rows),inA*.022f,inB*.022f,
                            Exposure(plank,r/(float)rows),Exposure(plank,(r+1f)/rows),0);
                    }
                    break;
                }
                case Revetment.Sheet:
                {
                    // Whole waves meet in a trough at both ends of every sheet.
                    Color tint = Tone(sheets,vary:.06f);
                    var bottom = Exposure(tint,0);
                    var upper = Exposure(tint,.97f);
                    int ridges = 2*Mathf.Max(1,Mathf.RoundToInt(length/.15f));
                    var p = lowA+inA*.03f;
                    var q = p+slopeA*.97f;
                    for (int k = 1; k <= ridges; ++k)
                    {
                        float t = (float)k/ridges;
                        var shift = Vector3.Lerp(inA,inB,t)*(k%2 == 0 ? .03f : .058f);
                        var next = Vector3.Lerp(lowA,lowB,t)+shift;
                        var top = next+Vector3.Lerp(slopeA,slopeB,t)*.97f;
                        Panel(p,next,top,q,bottom,new Vector2((k-1)*length/ridges,2),new Vector2(t*length,2),upper);
                        p = next;
                        q = top;
                    }
                    break;
                }
                case Revetment.Wattle:
                {
                    int stakes = Mathf.Max(1,Mathf.RoundToInt(length/.42f));
                    for (int k = 0; k < stakes; ++k)
                    {
                        float t = (k+.5f)/stakes;
                        var slope = Vector3.Lerp(slopeA,slopeB,t);
                        var inward = Vector3.Cross(slope,forward).normalized;
                        var c = Vector3.Lerp(lowA,lowB,t)+slope*.52f+Vector3.Lerp(inA,inB,t)*.05f;
                        Block(c,slope*.56f,forward*.025f,inward*.025f,Tone(withies,c.y,floor),3);
                    }
                    for (int r = 0; r < 6; ++r)
                    {
                        float t = (r+.5f)/6;
                        var p = lowA+slopeA*t+inA*(.03f+.012f*Mathf.Sin(r*1.7f+i));
                        var q = lowB+slopeB*t+inB*(.03f+.012f*Mathf.Sin(r*1.7f+i+1));
                        Color weave = Tone(withies,vary:.16f);
                        Course(p,q,slopeA*.045f,slopeB*.045f,inA*.02f,inB*.02f,
                            Exposure(weave,t-.045f),Exposure(weave,t+.045f),3);
                    }
                    break;
                }
                default:
                    if (Roll(seed,i,600+side) < .4f)
                    {
                        var slope = (slopeA+slopeB)*.5f;
                        var c = (lowA+lowB+slope)*.5f+(inA+inB)*.02f;
                        Block(c,slope*.55f,forward*.03f,Vector3.Cross(slope,forward).normalized*.03f,Tone(withies,c.y,floor),3);
                    }
                    break;
            }
        }

        void Post(Vector2 at, Vector2 outward)
        {
            // Posts lean with the wall and stand a hand above the lip.
            var foot = Surface(at,-Depth);
            var head = Surface(at+outward*(TopHalf-FloorHalf),.16f);
            var axis = (head-foot)*.5f;
            var mid = (foot+head)*.5f;
            var across = Vector3.Cross(axis,Vector3.up).normalized*.05f;
            var depth = Vector3.Cross(axis,across).normalized*.05f;
            Color timberPost = Tone(post);
            Course(mid-across,mid+across,axis,axis,depth,depth,Exposure(timberPost,0),Exposure(timberPost,1),0);
        }

        // Three staggered courses on the same four arcs as the preview.
        // Follow the crest, keeping the landing axes free even before a spur arrives.
        void RingRim(Run run,Vector2 a,Vector2 b,Vector2 outward,int i,float from,float to)
        {
            const int quarter=Skirmish.PostRingSides/4;
            if (i%quarter>=quarter-2) return;
            var dir=(b-a).normalized;
            for (int row=0;row<3;row++)
            for (int k=0;k<2;k++)
            {
                float t=.25f+k*.5f-(row%2)*.15f;
                if (t<from || t>to) continue;
                float lip=LipHalf-.035f*row;
                var spot=(a+b)*.5f+(b-a)*((t-.5f)*(1+lip/Skirmish.PostRadius))+outward*lip;
                if (run.Open(spot,1.15f)) continue;
                piece = (int)Hash(spot);
                float y=Landscape.DugHeight(field,spot)+.064f+row*.146f;
                var along=Rotate(dir,(Roll(seed,i,220+row*2+k)-.5f)*.12f);
                LayBag(spot.World(y),along,.34f,0,.081f,.205f);
            }
        }

        // Space bags along the actual crest. Inside a bend there is less room,
        // and outside it the bank runs farther than the centreline.
        void Parapet(Run run, Vector2 dir, Vector2 outward, float length, bool front, int i, int side)
        {
            const float half = .27f;
            if (length < half) return;
            Vector3 OnBank(float t)
            {
                float p = Mathf.Clamp01(t)*(crest.Count-1);
                int j = Mathf.Min((int)p,crest.Count-2);
                return Vector3.Lerp(crest[j],crest[j+1],p-j);
            }

            int count = front ? Mathf.RoundToInt(length/.52f) : 1;
            // Break the line into low and built-up stretches. Keep the upper
            // course supported by both bags below it, including at open ends.
            bool stacked = front && Roll(seed,i,740) > .38f;
            Vector3? previous = null;
            for (int k = 0; k < count; ++k)
            {
                float gap = Roll(seed,i*5+side,700+k);
                float t = front ? (k+.5f)/count : Roll(seed,i,710+side);
                var spot = OnBank(t)+outward.World(0)*((Roll(seed,i,720+k)-.5f)*.1f);
                if (gap < (front ? .07f : .55f) || run.Open(spot.Ground(),1.4f))
                {
                    previous = null;
                    continue;
                }
                piece = (int)Hash(spot.Ground());
                float yaw = (Roll(seed,i,730+k)-.5f)*.35f;
                float tilt = (OnBank(t+half/length).y-OnBank(t-half/length).y)*.5f;
                LayBag(spot+Vector3.up*.06f,Rotate(dir,yaw),half,tilt,.065f,.15f);
                if (stacked && previous is Vector3 before)
                {
                    var upper = (before+spot)*.5f+(outward*.04f).World(.18f);
                    if (!run.Open(upper.Ground(),1.4f))
                        LayBag(upper,Rotate(dir,(Roll(seed,i,750+k)-.5f)*.3f),.26f,(spot.y-before.y)*.5f,.062f,.145f);
                }
                previous = spot;
            }
        }

        void LayBag(Vector3 at,Vector2 along,float half,float tilt,float rise,float width)
        {
            Bag(at,(along*half).World(tilt),Vector3.up*rise,Vector2.Perpendicular(along).World(0)*width,Tone(bags));
            var p=at.Ground();
            var key=Vector2Int.FloorToInt(p);
            if (!parapets.TryGetValue(key,out var cell)) parapets.Add(key,cell=new());
            cell.Add(new FieldView.ContactShape { At=p, Along=along, Half=half-width*.5f,
                Radius=width, Top=at.y+rise, Grade=tilt/half });
            laying.Add(p);
        }

        // Ease the toe onto the actual filled bags. Gaps, open junctions
        // and the bare back of the cut keep the ordinary earth height.
        internal float Support(Vector2 at,float floor)
        {
            float height=floor;
            var cellAt=Vector2Int.FloorToInt(at);
            for (int y=cellAt.y-1;y<=cellAt.y+1;y++)
            for (int x=cellAt.x-1;x<=cellAt.x+1;x++)
            {
                if (!parapets.TryGetValue(new Vector2Int(x,y),out var cell)) continue;
                foreach (var bag in cell)
                {
                    var nearest=bag.Closest(at);
                    float d=(nearest-at).sqrMagnitude;
                    float top=bag.Top+bag.Grade*Vector2.Dot(nearest-bag.At,bag.Along);
                    if (d>.16f || top<=height) continue;
                    float t=Mathf.InverseLerp(.4f,bag.Radius,Mathf.Sqrt(d));
                    height=Mathf.Max(height,Mathf.SmoothStep(floor,top,t));
                }
            }
            return height;
        }

        // Bits of trench life at the start of some bays: a ladder up the back
        // wall, an ammunition crate, a shovel left in the parados, spare bags.
        void Props(Run run, int i, Vector2 a, Vector2 dir, Vector2 left,bool frontBank,bool backBank)
        {
            piece = (int)Hash(a);
            var back = left*-run.Front;
            var front = left*run.Front;
            var forward = dir.World(0);
            if (backBank && Roll(seed,i,900) < .25f)
            {
                var at = a+dir*.6f;
                var foot = Surface(at+back*(FloorHalf-.16f),.05f-Depth);
                var head = Surface(at+back*(TopHalf+.05f),.35f);
                float floor = foot.y-.05f;
                var axis = head-foot;
                var depth = Vector3.Cross(axis.normalized,forward).normalized;
                for (int s = -1; s <= 1; s += 2)
                    Block((foot+head)*.5f+forward*(s*.21f),axis*.5f,forward*.025f,depth*.025f,Tone(post,foot.y+.6f,floor),0);
                for (int k = 1; k <= 5; ++k)
                {
                    var c = Vector3.Lerp(foot,head,k/6f);
                    Block(c,forward*.21f,Vector3.up*.018f,depth*.018f,Tone(post,c.y,floor),0);
                }
            }
            if (frontBank && Roll(seed,i,901) < .2f)
            {
                var along = Rotate(dir,(Roll(seed,i,903)-.5f)*.5f);
                var c = Surface(a+dir*(.4f+Roll(seed,i,902)*.4f)+front*(FloorHalf-.32f),.27f-Depth);
                var side = Vector2.Perpendicular(along).World(0);
                Block(c,along.World(0)*.28f,Vector3.up*.17f,side*.17f,Tone(Rgb(84,90,62),.27f,0,.06f),0);
                Block(c+Vector3.up*.17f,along.World(0)*.29f,Vector3.up*.012f,side*.18f,Tone(Rgb(70,76,52),.27f,0,.04f),0);
            }
            if (backBank && Roll(seed,i,904) < .14f)
            {
                var spot = a+dir*.3f+back*(LipHalf-.1f);
                var lean = (Vector3.up+back.World(0)*.35f).normalized;
                var flat = Vector3.Cross(lean,forward).normalized;
                var blade = Surface(spot,LipRise+.05f);
                Block(blade+lean*.08f,lean*.14f,forward*.11f,flat*.01f,Tone(Rgb(92,94,92),vary:.05f),2);
                Block(blade+lean*.62f,lean*.42f,forward*.018f,flat*.018f,Tone(Rgb(132,104,70),vary:.05f),0);
            }
            if (frontBank && Roll(seed,i,905) < .16f)
            {
                var at = a+dir*.9f+front*(FloorHalf-.25f);
                for (int k = 0; k < 3; ++k)
                {
                    float rise = .13f+(k == 2 ? .15f : 0);
                    var c = Surface(at+dir*(k == 2 ? .26f : k*.52f),rise-Depth);
                    var along = Rotate(dir,(Roll(seed,i,906+k)-.5f)*.4f);
                    Bag(c,along.World(0)*.25f,Vector3.up*.075f,Vector2.Perpendicular(along).World(0)*.15f,Tone(bags,rise,0,.12f));
                }
            }
        }

        internal static float StationBase(Battlefield field,Vector2 center,Vector2 forward)
        {
            float height=field.Natural(center);
            var across=Vector2.Perpendicular(forward)*1.34f;
            var along=forward*1.1f;
            for (int i=-1;i<=1;i+=2)
            for (int j=-1;j<=1;j+=2)
                height=Mathf.Max(height,field.Natural(center+across*i+along*j)-.1f);
            return height;
        }

        // Follow the deformed ground out of the trough, over the lip and
        // down to the foundation. Close the risers on the steeper steps.
        void Landing(Vector2 foot,Vector2 sill,bool station)
        {
            var d=sill-foot;
            int count=Mathf.CeilToInt(d.magnitude/.24f);
            var across=Vector2.Perpendicular(d).normalized.World(0)*LandingHalfWidth;
            var along=(d/(2*count)).World(0);
            float floor=Landscape.DugHeight(field,foot);
            float last=floor+.08f;
            float deck=station ? StationBase(field,foot+d.normalized*Skirmish.PostRadius,d.normalized)+.13f : 0;
            for (int i=0;i<count;i++)
            {
                var p=foot+d*((i+.5f)/count);
                float y=Mathf.Max(Landscape.DugHeight(field,p),Landscape.DugHeight(field,p+along.Ground()))+.05f;
                if (station) y=Mathf.Max(y,Mathf.Lerp(floor+.08f,deck,(i+1f)/count));
                if (Mathf.Abs(y-last)>.1f)
                    Block(p.World((last+y)*.5f)-along,across,Vector3.up*(Mathf.Abs(y-last)*.5f),
                        along*.2f,Tone(timber,y,floor),0);
                Block(p.World(y),across,Vector3.up*.047f,along,Tone(boards,y,floor),0);
                last=y;
            }
        }

        // Split the arc at its outward bisector so even a full end cap never
        // interpolates between opposite directions through the centre of the cut.
        void RoundBank(Vector2 at, Vector2 start, Vector2 middle, Vector2 end)
        {
            float half = LipHalf*Vector2.Angle(start,middle)*Mathf.Deg2Rad;
            Vector3? join=null;
            Arc(start,middle,true);
            Arc(middle,end,false);
            Debug.Assert(Vector2.Dot(start+end,middle)>=0);

            void Arc(Vector2 u,Vector2 v,bool entering)
            {
                Exposed(at,at,u,v,half);
                foreach (var (first,last) in exposed)
                {
                    Bank(first,last,Spill);
                    if (entering && last==ribs.Count-1) join=crest[^1];
                    if (!entering && first==0 && join.HasValue) Debug.Assert(crest[0]==join.Value);
                }
            }
        }

        // One continuous cross section from the damp wall behind the boards
        // through the broken lip to a toe buried in the surrounding ground.
        // Seed each section at its crest so adjoining chunks meet exactly.
        void Bank(int first,int last,float spill)
        {
            crest.Clear();
            for (int i = first; i <= last; ++i)
            {
                bool joint = i == first || i == last;
                var (at,outwards) = ribs[i];
                var normal = outwards.World(0).normalized;
                var rim = at+outwards*LipHalf;
                var up = Landscape.BedNormal(field,rim);
                int key = (int)Hash(rim);
                float grain = Roll(seed,key,761);
                var earth = soil*(.68f+grain*.64f);
                int k = positions.Count;
                Point(FloorHalf-.03f,-Depth-.04f,up*.4f-normal,.19f);
                Point(TopHalf-.08f+Roll(seed,key,762)*.08f,Roll(seed,key,763)*.12f-.09f,up-normal,.62f);
                Point(CrestOuter-Roll(seed,key,764)*.09f,LipRise+(Roll(seed,key,765)-.5f)*.12f,up,1.22f);
                crest.Add(positions[^1]);
                // Loose soil spreads between joints. Bury the shared edge at
                // the same radius even where the next cut has less room.
                float loose = joint ? 0 : spill*Roll(seed,key,766);
                // A parallel cut can take just the outer foot of an intact bank.
                if (loose>0 && !ClearRim(at+outwards*(LipHalf+loose))) loose=0;
                Point(LipHalf+loose,-.08f,up+normal*.6f,.52f);

                void Point(float width, float height, Vector3 facing, float light)
                {
                    positions.Add(Surface(at+outwards*width,height));
                    normals.Add(facing.normalized);
                    colors.Add(earth*light);
                    grains.Add(new Vector2(grain+width,3));
                }

                // The neighbouring half of an arc can itself be cut away.
                if (joint)
                {
                    var next=ribs[i==first ? i+1 : i-1];
                    Quad(k,k+1,k+2,k+3,(rim-next.at-next.edge*LipHalf).World(0));
                }
                if (i == first) continue;
                // The outer slope can be much wider at one end. Split it
                // across the short diagonal to avoid a twisted sliver.
                Slope(k-4,k,k+1,k-3);
                Slope(k-3,k+1,k+2,k-2);
                if ((positions[k-2]-positions[k+3]).sqrMagnitude > (positions[k+2]-positions[k-1]).sqrMagnitude)
                    Slope(k+2,k+3,k-1,k-2);
                else Slope(k-2,k+2,k+3,k-1);
            }

            void Slope(int a,int b,int c,int d)
            {
                // Quad winds both triangles together. A fold hides the second one.
                var diagonal=positions[c]-positions[a];
                Debug.Assert(Vector3.Cross(positions[b]-positions[a],diagonal).y*
                    Vector3.Cross(diagonal,positions[d]-positions[a]).y>=0);
                Quad(a,b,c,d,Vector3.up);
            }
        }

        static Vector2 Rotate(Vector2 v, float radians)
        {
            float c = Mathf.Cos(radians), s = Mathf.Sin(radians);
            return new Vector2(v.x*c-v.y*s,v.x*s+v.y*c);
        }

        // A box from its centre and three half-extent vectors.
        void Block(Vector3 c, Vector3 x, Vector3 y, Vector3 z, Color32 tint, int kind)
        {
            Face(c+x,y,z,x,tint,kind);
            Face(c-x,y,z,-x,tint,kind);
            Face(c+y,x,z,y,tint,kind);
            Face(c-y,x,z,-y,tint,kind);
            Face(c+z,x,y,z,tint,kind);
            Face(c-z,x,y,-z,tint,kind);
        }

        // Each end of a course has its own slope and mitre. Its six faces
        // still use the box grain, but their normals come from the cut edges.
        void Course(Vector3 a, Vector3 b, Vector3 upA, Vector3 upB, Vector3 depthA, Vector3 depthB,
            Color32 bottom, Color32 top, int kind)
        {
            var a0 = a-upA-depthA; var a1 = a+upA-depthA;
            var a2 = a+upA+depthA; var a3 = a-upA+depthA;
            var b0 = b-upB-depthB; var b1 = b+upB-depthB;
            var b2 = b+upB+depthB; var b3 = b-upB+depthB;
            Side(a0,a1,a2,a3,a-b,bottom,top);
            Side(b0,b1,b2,b3,b-a,bottom,top);
            Side(a0,a1,b1,b0,-depthA-depthB,bottom,top);
            Side(a3,a2,b2,b3,depthA+depthB,bottom,top);
            Side(a1,a2,b2,b1,upA+upB,top,top);
            Side(a0,a3,b3,b0,-upA-upB,bottom,bottom);

            void Side(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 facing, Color32 low, Color32 high)
            {
                var n = Vector3.Cross(r-p,s-q).normalized;
                if (Vector3.Dot(n,facing)<0) n = -n;
                int k = positions.Count;
                positions.Add(p); positions.Add(q); positions.Add(r); positions.Add(s);
                FinishFace(k,(s-p)*.5f,(q-p)*.5f,n,low,high,kind);
            }
        }

        void Face(Vector3 c, Vector3 u, Vector3 v, Vector3 facing, Color32 tint, int kind)
        {
            int k = positions.Count;
            positions.Add(c-u-v); positions.Add(c-u+v); positions.Add(c+u+v); positions.Add(c+u-v);
            FinishFace(k,u,v,facing.normalized,tint,tint,kind);
        }

        void FinishFace(int k, Vector3 u, Vector3 v, Vector3 n, Color32 low, Color32 high, int kind)
        {
            for (int j = 0; j < 4; ++j) normals.Add(n);
            colors.Add(low); colors.Add(high); colors.Add(high); colors.Add(low);
            // Grain lines run along the longer side, so the pattern varies across the shorter one.
            float g = Roll(seed,piece,17)*3;
            if (u.sqrMagnitude >= v.sqrMagnitude)
            {
                float span = v.magnitude;
                grains.Add(new Vector2(g-span,kind)); grains.Add(new Vector2(g+span,kind));
                grains.Add(new Vector2(g+span,kind)); grains.Add(new Vector2(g-span,kind));
            }
            else
            {
                float span = u.magnitude;
                grains.Add(new Vector2(g-span,kind)); grains.Add(new Vector2(g-span,kind));
                grains.Add(new Vector2(g+span,kind)); grains.Add(new Vector2(g+span,kind));
            }
            Quad(k,k+1,k+2,k+3,n);
        }

        void Panel(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color32 tint, Vector2 g0, Vector2 g1, Color32? top = null)
        {
            int k = positions.Count;
            var n = Vector3.Cross(p1-p0,p3-p0).normalized;
            positions.Add(p0); positions.Add(p1); positions.Add(p2); positions.Add(p3);
            colors.Add(tint); colors.Add(tint); colors.Add(top ?? tint); colors.Add(top ?? tint);
            grains.Add(g0); grains.Add(g1); grains.Add(g1); grains.Add(g0);
            for (int j = 0; j < 4; ++j) normals.Add(n);
            // Thin sheet: draw both faces, each lit from its own side.
            Quad(k,k+1,k+2,k+3,n);
            Quad(k,k+3,k+2,k+1,-n,true);
        }

        // Two triangles wound to face `n`.
        void Quad(int a, int b, int c, int d, Vector3 n, bool backface = false)
        {
            if (backface)
            {
                // A second, reversed copy so thin sheet reads from both sides.
                int k = positions.Count;
                positions.Add(positions[a]); positions.Add(positions[b]); positions.Add(positions[c]); positions.Add(positions[d]);
                colors.Add(colors[a]); colors.Add(colors[b]); colors.Add(colors[c]); colors.Add(colors[d]);
                for (int j = 0; j < 4; ++j) { normals.Add(n); grains.Add(grains[a]); }
                a = k; b = k+1; c = k+2; d = k+3;
            }
            var normal = Vector3.Cross(positions[b]-positions[a],positions[c]-positions[a]);
            if (Vector3.Dot(normal,n) >= 0)
            {
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                triangles.Add(a); triangles.Add(c); triangles.Add(d);
            }
            else
            {
                triangles.Add(a); triangles.Add(c); triangles.Add(b);
                triangles.Add(a); triangles.Add(d); triangles.Add(c);
            }
        }

        // The stitching keeps the ends narrow. The middle bulges at the
        // seam and the cloth above it settles unevenly into the fill.
        static readonly Vector2[] seam =
        {
            new(1,.6f), new(.57f,1), new(-.57f,1), new(-1,.6f),
            new(-1,-.6f), new(-.57f,-1), new(.57f,-1), new(1,-.6f)
        };

        void Bag(Vector3 c, Vector3 along, Vector3 up, Vector3 across, Color tint)
        {
            int k = positions.Count;
            var ax = along.normalized; var az = across.normalized;
            var ay = Vector3.Cross(az,ax);
            float lx = along.magnitude, ly = up.magnitude, lz = across.magnitude;
            float slump = (Roll(seed,piece,18)-.5f)*.34f;
            for (int r = 0; r < 3; ++r)
                for (int j = 0; j < 8; ++j)
                {
                    var p = seam[j];
                    float fold = r == 2 ? Roll(seed,piece,20+j) : 0;
                    float cx = p.x*(r == 1 ? 1 : .9f);
                    float cz = p.y*(r == 1 ? 1 : .9f-.17f*fold);
                    float cy = r == 0 ? -1 : r == 1 ? -.1f : .95f-.42f*Mathf.Abs(p.x)+slump*p.x+.16f*fold;
                    positions.Add(c+along*cx+up*cy+across*cz);
                    normals.Add((ax*cx/lx+ay*cy*1.4f/ly+az*cz/lz).normalized);
                    colors.Add(tint*(r == 0 ? .33f : r == 1 ? .65f : .78f+.28f*fold));
                    grains.Add(new Vector2(cx*lx,1));
                }
            int top = positions.Count;
            positions.Add(c+up); normals.Add(ay); colors.Add(tint); grains.Add(new Vector2(0,1));
            int bottom = positions.Count;
            positions.Add(c-up); normals.Add(-ay); colors.Add(tint*.33f); grains.Add(new Vector2(0,1));
            for (int r = 0; r < 2; ++r)
                for (int j = 0; j < 8; ++j)
                {
                    int p = k+r*8+j, q = k+r*8+(j+1)%8, s = k+(r+1)*8+j, t = k+(r+1)*8+(j+1)%8;
                    var n = (normals[p]+normals[q]+normals[s]+normals[t]).normalized;
                    Quad(p,q,t,s,n);
                }
            for (int j = 0; j < 8; ++j)
            {
                Tri(top,k+16+j,k+16+(j+1)%8,ay);
                Tri(bottom,k+(j+1)%8,k+j,-ay);
            }
        }

        void Tri(int a, int b, int c, Vector3 n)
        {
            var normal = Vector3.Cross(positions[b]-positions[a],positions[c]-positions[a]);
            if (Vector3.Dot(normal,n) >= 0) { triangles.Add(a); triangles.Add(b); triangles.Add(c); }
            else { triangles.Add(a); triangles.Add(c); triangles.Add(b); }
        }
    }
}
