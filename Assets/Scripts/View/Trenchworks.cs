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
        // Each metre of a job becomes one straight cut. A planned bend may
        // be up to half a metre from the chord that eventually spans it.
        const float JoinRadius = .501f;
        const int ChunkCuts = 10;
        internal const float LandingHalfWidth = .57f;

        enum Revetment { Planks, Sheet, Wattle, Earth }

        sealed class Run
        {
            public readonly List<Vector2> Points = new List<Vector2>();
            public readonly List<(int bay,float reach)> Cuts = new();
            public readonly List<Mesh> Meshes = new List<Mesh>();
            public readonly List<List<Vector2>> BagPositions = new();
            public readonly List<bool> Dirty = new List<bool>();
            public readonly List<(Vector2 at,Vector2 toward)> Openings = new();
            public Vector2 Mid;
            public float Reach;
            public readonly List<(int chunk,Vector2 foot,Vector2 sill)> Steps = new();
            public uint Seed;
            public int Front;
            public int Waiting;
            public bool Ring;

            // Record the area tested by this cut, even before its first
            // junction. An opening there can change what the mesh contains.
            public bool Open(Vector2 p, float reach, Vector2 side = default)
            {
                Reach = Mathf.Max(Reach,(p-Mid).magnitude+reach);
                foreach (var (at,toward) in Openings)
                    if ((at-p).sqrMagnitude < reach*reach && (side == default || Vector2.Dot(side,toward) > .25f)) return true;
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
                foreach (var mesh in run.Meshes) Object.Destroy(mesh);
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
                if ((r.Points[r.Points.Count-1]-a).sqrMagnitude < 1e-4f) { run = r; break; }
            if (run == null)
            {
                run = new Run { Seed = Hash(a) };
                run.Points.Add(a);
                // Sandbags go on the side that faces the other side's main FOB.
                var mid = (a+b)*.5f;
                var enemy = (mid-field.Yard).sqrMagnitude < (mid-field.Opposite).sqrMagnitude ? field.Opposite : field.Yard;
                run.Front = Vector2.Dot(Vector2.Perpendicular(b-a),enemy-mid) >= 0 ? 1 : -1;
                runs.Add(run);
                Touch(a,(b-a).normalized,run);
            }
            int cut = run.Points.Count-1;
            var heading = b-a;
            int bay = 0;
            if (cut > 0)
            {
                var before = run.Points[cut]-run.Points[cut-1];
                bay = run.Cuts[cut-1].bay+(Vector2.Angle(before,heading) > 12 ? 1 : 0);
            }
            run.Points.Add(b);
            run.Cuts.Add((bay,0));
            int chunk = cut/ChunkCuts;
            while (run.Meshes.Count <= chunk)
            {
                var mesh = new Mesh { name = "Trench works" };
                mesh.MarkDynamic();
                var body = new GameObject("Trench works",typeof(MeshFilter),typeof(MeshRenderer));
                body.transform.SetParent(parent,false);
                body.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = body.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                run.Meshes.Add(mesh);
                run.BagPositions.Add(new List<Vector2>(32));
                run.Dirty.Add(false);
            }
            Mark(run,chunk);
            // The cap at the old end comes off.
            if (chunk > 0 && cut%ChunkCuts == 0) Mark(run,chunk-1);
            if (run.Points[0]==b)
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
                        Opening(run,foot,-hub.Normal(0));
                        run.Steps.Add((0,foot,hub.Center+hub.Normal(0)*1.1f));
                        for (int c=0;c<run.Meshes.Count;c++) Mark(run,c);
                        break;
                    }
            }
            Touch(b,(a-b).normalized,run);
            // A branch may have been dug first. Its tip can fall between the
            // two metre samples of the trunk, on the opposite side of its wall.
            foreach (var other in runs)
            {
                if (other==run) continue;
                int end=other.Points.Count-1;
                Branch(0,1);
                Branch(end,end-1);
                void Branch(int tip,int next)
                {
                    var p=other.Points[tip];
                    Join(other,p,(other.Points[next]-p).normalized,run,a,b);
                }
            }
            for (int i=0;i<knownHubs;i++) Connect(field.TrenchHubs[i],run,cut);
        }

        // A junction opens the trunk towards the branch, and the branch
        // towards each arm of the trunk that actually continues past the join.
        void Join(Run branch, Vector2 p, Vector2 toward, Run trunk, Vector2 a, Vector2 b)
        {
            var q = Battlefield.NearestOnLine(p,a,b);
            if ((p-q).sqrMagnitude > JoinRadius*JoinRadius) return;
            Opening(trunk,p,toward);
            if (a != q) Opening(branch,p,(a-q).normalized);
            if (b != q) Opening(branch,p,(b-q).normalized);
        }

        void Opening(Run run, Vector2 at, Vector2 toward)
        {
            if (run.Openings.Contains((at,toward))) return;
            run.Openings.Add((at,toward));
            for (int i=0;i<run.Cuts.Count;i++)
            {
                float reach = run.Cuts[i].reach;
                var mid = (run.Points[i]+run.Points[i+1])*.5f;
                if ((at-mid).sqrMagnitude < reach*reach) Mark(run,i/ChunkCuts);
            }
        }

        // Only a real cut touching a finished foundation gets steps. Either job
        // may finish first; a cancelled plan never opens a hole in a wall.
        void Connect(TrenchHub hub,Run run,int cut)
        {
            // Outposts connect at floor level with a real continuation of the cut.
            if (hub.Plan.Type==Works.Outpost) return;
            var a=run.Points[cut];
            float reach=hub.Plan.Radius+4;
            if ((hub.Center-a).sqrMagnitude>reach*reach || !hub.Active) return;
            for (int face=0;face<4;face++)
            {
                var port=hub.Port(face);
                if (Battlefield.DistanceToLine(port,a,run.Points[cut+1])>JoinRadius || !landings.Add(port)) continue;
                Opening(run,port,-hub.Normal(face));
                run.Steps.Add((cut/ChunkCuts,port,hub.Sill(face)));
                Mark(run,cut/ChunkCuts);
            }
        }

        void Mark(Run run, int chunk)
        {
            if (run.Dirty[chunk]) return;
            run.Dirty[chunk] = true;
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
                foreach (var run in runs)
                    for (int i=0;i<run.Cuts.Count;i++) Connect(hub,run,i);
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
                    for (int c = 0; c < run.Meshes.Count; ++c)
                    {
                        if (!run.Dirty[c]) continue;
                        float d = camera == null ? 0 : (run.Points[Mathf.Min(c*ChunkCuts,run.Points.Count-1)]-eye).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        nearest = run;
                        chunk = c;
                    }
                }
                nearest.Dirty[chunk] = false;
                --nearest.Waiting;
                --waiting;
                Build(nearest,chunk);
            }
            while (waiting > 0 && (camera == null || clock.Elapsed.TotalMilliseconds < FrameMs));
        }

        // A trench that starts on, or reaches, another one opens a gap in it.
        void Touch(Vector2 p, Vector2 toward, Run self)
        {
            foreach (var other in runs)
            {
                if (other == self) continue;
                for (int i = 1; i < other.Points.Count; ++i)
                    Join(self,p,toward,other,other.Points[i-1],other.Points[i]);
            }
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
            positions.Clear(); normals.Clear(); colors.Clear(); grains.Clear(); triangles.Clear();
            // A new junction can remove part of a parapet. Retire the old
            // contacts together with the mesh, including its upper course.
            laying=run.BagPositions[chunk];
            foreach (var point in laying)
            {
                var cell=parapets[Vector2Int.FloorToInt(point)];
                for (int i=cell.Count-1;i>=0;i--)
                    if (cell[i].At.Equals(point)) { cell.RemoveAt(i); break; }
            }
            laying.Clear();
            seed = run.Seed;
            int cuts = run.Points.Count-1;
            int from = chunk*ChunkCuts, to = Mathf.Min(cuts,from+ChunkCuts);
            var start = Joint(run,from);
            for (int i = from; i < to; ++i)
            {
                var end = Joint(run,i+1);
                Segment(run,i,cuts,start,end);
                start = end;
            }
            foreach (var step in run.Steps)
                if (step.chunk==chunk) Landing(step.foot,step.sill,run.Ring);
            var mesh = run.Meshes[chunk];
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

        Vector3 Surface(Vector2 p, float offset) => p.World(field.Natural(p)+offset);

        // Intersect the two offset lines at each turn. The same vector
        // gives every width its own join, including the last/first ring seam.
        // A mitre past either adjacent cut has no bank to sit on. End square there.
        const float WallInset = .06f;
        static Vector2 Joint(Run run, int j)
        {
            var points = run.Points;
            int last = points.Count-1;
            if ((j == 0 || j == last) && points[0] != points[last]) return default;
            var back = points[j]-points[j == 0 ? last-1 : j-1];
            var next = points[j == last ? 1 : j+1]-points[j];
            var u = back.normalized;
            var v = next.normalized;
            // The required run is width * tan(turn/2) = width * |u-v| / |u+v|.
            float scale = (u+v).sqrMagnitude;
            const float width = TopHalf-WallInset;
            if (width*width*(u-v).sqrMagnitude >= Mathf.Min(back.sqrMagnitude,next.sqrMagnitude)*scale) return default;
            return Vector2.Perpendicular(u+v)*(2/scale);
        }

        // The long edges of slats and end boards follow the local grade.
        void Board(Vector2 a, Vector2 b, float offset, float height, float width, Color32 tint, int kind = 0)
        {
            var start = Surface(a,offset);
            var end = Surface(b,offset);
            var span = (end-start)*.5f;
            var side = Vector3.Cross(span,Vector3.up).normalized;
            Block((start+end)*.5f,span,Vector3.Cross(side,span).normalized*height,side*width,tint,kind);
        }

        // One dug metre: its stretch of floor, both walls, the parapet and, at
        // a closed end, a revetted cap.
        void Segment(Run run, int i, int cuts, Vector2 start, Vector2 end)
        {
            var a = run.Points[i];
            var b = run.Points[i+1];
            float length = (b-a).magnitude;
            var dir = (b-a)/length;
            var left = Vector2.Perpendicular(dir);
            if (start == default) start = left;
            if (end == default) end = left;
            run.Mid = (a+b)*.5f;
            run.Reach = 0;
            piece = i*977;
            int bay = run.Cuts[i].bay;
            bool bayStart = i == 0 || run.Cuts[i-1].bay != bay;
            var style = run.Ring ? Revetment.Planks : Style(run.Seed,bay);

            // Duckboards on two runners, a few slats missing or knocked askew.
            for (int side = -1; side <= 1; side += 2)
            {
                var p = Surface(a+start*(side*.3f),.035f-Depth);
                var q = Surface(b+end*(side*.3f),.035f-Depth);
                Course(p,q,Vector3.up*.03f,Vector3.up*.03f,start.World(0)*.04f,end.World(0)*.04f,Tone(boards,0),0);
            }
            int slats = Mathf.Max(1,Mathf.RoundToInt(length/.25f));
            for (int s = 0; s < slats; ++s)
            {
                if (Roll(seed,i,200+s) < .05f) continue;
                float t = (s+.5f)/slats;
                var at = Vector2.Lerp(a,b,t);
                float skew = (Roll(seed,i,300+s)-.5f)*.1f;
                var across = (Vector2.Lerp(start,end,t)+dir*skew)*(FloorHalf-.08f);
                Board(at-across,at+across,.075f-Depth+Roll(seed,i,400+s)*.012f,.016f,.055f,Tone(boards,0));
            }

            for (int side = -1; side <= 1; side += 2)
            {
                var outward = left*side;
                bool front = side == run.Front;
                // Leave junctions open on the side the other trench comes in.
                if (run.Open(run.Mid,1.5f,outward)) continue;
                // Two turns can consume the inside crest of a short chord.
                // Leave that bank bare instead of folding the wall back.
                if (length+Vector2.Dot(end-start,dir)*side*(TopHalf-WallInset) <= 0) continue;
                // Missing pieces on one side must not re-seed the other.
                piece = (int)Hash(run.Mid+outward*FloorHalf);
                Wall(a,b,start*side,end*side,style,i,side);
                if (bayStart || i%2 == 0) Post(a+start*(side*(FloorHalf-.1f)),start*side);
                if (run.Ring && front) RingRim(run,a,b,outward,i);
                else Parapet(run,a,b,outward,front,i,side);
            }
            if (bayStart && (!run.Ring || i%(Skirmish.PostRingSides/4)==1) && !run.Open(a,1.6f)) Props(run,i,a,dir,left);
            if (run.Points[0]!=run.Points[cuts])
            {
                if (i == 0 && !run.Open(a,.6f)) Cap(a,-dir,style);
                if (i == cuts-1 && !run.Open(b,.6f)) Cap(b,dir,style);
            }
            run.Cuts[i] = (bay,run.Reach);
        }

        // The floor and crest have different runs around a bend. Interpolate
        // between their four actual heights, never a single slope for both ends.
        void Wall(Vector2 a, Vector2 b, Vector2 start, Vector2 end, Revetment style, int i, int side)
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
                        Course(p,q,slopeA*(.47f/rows),slopeB*(.47f/rows),inA*.022f,inB*.022f,
                            Tone(timber,(p.y+q.y)*.5f,floor),0);
                    }
                    break;
                }
                case Revetment.Sheet:
                {
                    // Whole waves meet in a trough at both ends of every sheet.
                    var tint = Tone(sheets,floor+.6f,floor,.06f);
                    int ridges = 2*Mathf.Max(1,Mathf.RoundToInt(length/.15f));
                    var p = lowA+inA*.03f;
                    var q = p+slopeA*.97f;
                    for (int k = 1; k <= ridges; ++k)
                    {
                        float t = (float)k/ridges;
                        var shift = Vector3.Lerp(inA,inB,t)*(k%2 == 0 ? .03f : .058f);
                        var next = Vector3.Lerp(lowA,lowB,t)+shift;
                        var top = next+Vector3.Lerp(slopeA,slopeB,t)*.97f;
                        Panel(p,next,top,q,tint,new Vector2((k-1)*length/ridges,2),new Vector2(t*length,2));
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
                        Course(p,q,slopeA*.045f,slopeB*.045f,inA*.02f,inB*.02f,Tone(withies,(p.y+q.y)*.5f,floor,.16f),3);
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
            var axis = head-foot;
            var across = Vector3.Cross(axis.normalized,Vector3.up).normalized;
            Block((foot+head)*.5f,axis*.5f,across*.05f,Vector3.Cross(axis.normalized,across).normalized*.05f,Tone(post,.6f),0);
        }

        // Three staggered courses on the same four arcs as the preview.
        // Follow the crest, keeping the landing axes free even before a spur arrives.
        void RingRim(Run run,Vector2 a,Vector2 b,Vector2 outward,int i)
        {
            const int quarter=Skirmish.PostRingSides/4;
            if (i%quarter>=quarter-2) return;
            var dir=(b-a).normalized;
            for (int row=0;row<3;row++)
            for (int k=0;k<2;k++)
            {
                float t=.25f+k*.5f-(row%2)*.15f;
                float lip=LipHalf-.035f*row;
                var spot=(a+b)*.5f+(b-a)*((t-.5f)*(1+lip/Skirmish.PostRadius))+outward*lip;
                if (run.Open(spot,1.15f)) continue;
                piece = (int)Hash(spot);
                float y=field.Elevation(spot)+.064f+row*.146f;
                var along=Rotate(dir,(Roll(seed,i,220+row*2+k)-.5f)*.12f);
                Bag(spot.World(y),along.World(0)*.34f,Vector3.up*.081f,Vector2.Perpendicular(along).World(0)*.205f,
                    Tone(bags));
            }
        }

        // Bags in one or two courses along the front lip; a few loose ones and
        // spoil behind.
        void Parapet(Run run, Vector2 a, Vector2 b, Vector2 outward, bool front, int i, int side)
        {
            float length = (b-a).magnitude;
            var dir = (b-a)/length;
            int count = front ? Mathf.Max(1,Mathf.RoundToInt(length/.52f)) : 1;
            for (int k = 0; k < count; ++k)
            {
                float gap = Roll(seed,i*5+side,700+k);
                if (front ? gap < .07f : gap < .55f) continue;
                float t = front ? (k+.5f)/count : Roll(seed,i,710+side);
                var spot = Vector2.Lerp(a,b,t)+outward*(LipHalf+(Roll(seed,i,720+k)-.5f)*.14f);
                if (run.Open(spot,1.4f)) continue;
                piece = (int)Hash(spot);
                float yaw = (Roll(seed,i,730+k)-.5f)*.35f;
                var along = Rotate(dir,yaw);
                LayBag(Surface(spot,LipRise+.06f),along,.27f,.065f,.15f,Tone(bags));
                if (!front || Roll(seed,i,740+k) < .38f) continue;
                // A second course sits across the joints of the first.
                var upper = spot+dir*.25f+outward*.04f;
                if (run.Open(upper,1.4f)) continue;
                along = Rotate(dir,(Roll(seed,i,750+k)-.5f)*.3f);
                LayBag(Surface(upper,LipRise+.18f),along,.26f,.062f,.145f,Tone(bags));
            }
            if (!front && Roll(seed,i,760+side) < .45f)
            {
                // Lumps of spoil thrown up on the parados.
                for (int k = 0; k < 3; ++k)
                {
                    var spot = Vector2.Lerp(a,b,Roll(seed,i,770+k))+outward*(LipHalf+.15f+Roll(seed,i,780+k)*.35f);
                    piece = (int)Hash(spot);
                    float size = .12f+Roll(seed,i,790+k)*.16f;
                    var along = Rotate(dir,Roll(seed,i,795+k)*3);
                    Bag(Surface(spot,LipRise*.5f-size*.12f),along.World(0)*size*1.4f,Vector3.up*size*.5f,Vector2.Perpendicular(along).World(0)*size,
                        Tone(soil),3);
                }
            }
        }

        void LayBag(Vector3 at,Vector2 along,float half,float rise,float width,Color32 color)
        {
            Bag(at,along.World(0)*half,Vector3.up*rise,Vector2.Perpendicular(along).World(0)*width,color);
            var p=at.Ground();
            var key=Vector2Int.FloorToInt(p);
            if (!parapets.TryGetValue(key,out var cell)) parapets.Add(key,cell=new());
            cell.Add(new FieldView.ContactShape { At=p, Along=along, Half=half-width*.5f, Radius=width, Top=at.y+rise });
            laying.Add(p);
        }

        // Ease the toe onto the actual filled bags. Gaps, open junctions
        // and the bare back of the cut keep the ordinary earth height.
        internal float Support(Vector2 at,float floor)
        {
            float height=floor;
            for (int y=(int)(at.y-.6f);y<=(int)(at.y+.6f);y++)
            for (int x=(int)(at.x-.6f);x<=(int)(at.x+.6f);x++)
            {
                if (!parapets.TryGetValue(new Vector2Int(x,y),out var cell)) continue;
                foreach (var bag in cell)
                {
                    float d=(bag.Closest(at)-at).sqrMagnitude;
                    if (d>.16f || bag.Top<=height) continue;
                    float t=Mathf.InverseLerp(.4f,bag.Radius,Mathf.Sqrt(d));
                    height=Mathf.Max(height,Mathf.SmoothStep(floor,bag.Top,t));
                }
            }
            return height;
        }

        // Bits of trench life at the start of some bays: a ladder up the back
        // wall, an ammunition crate, a shovel left in the parados, spare bags.
        void Props(Run run, int i, Vector2 a, Vector2 dir, Vector2 left)
        {
            piece = (int)Hash(a);
            var back = left*-run.Front;
            var front = left*run.Front;
            var forward = dir.World(0);
            if (Roll(seed,i,900) < .25f)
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
            if (Roll(seed,i,901) < .2f)
            {
                var along = Rotate(dir,(Roll(seed,i,903)-.5f)*.5f);
                var c = Surface(a+dir*(.4f+Roll(seed,i,902)*.4f)+front*(FloorHalf-.32f),.27f-Depth);
                var side = Vector2.Perpendicular(along).World(0);
                Block(c,along.World(0)*.28f,Vector3.up*.17f,side*.17f,Tone(Rgb(84,90,62),.27f,0,.06f),0);
                Block(c+Vector3.up*.17f,along.World(0)*.29f,Vector3.up*.012f,side*.18f,Tone(Rgb(70,76,52),.27f,0,.04f),0);
            }
            if (Roll(seed,i,904) < .14f)
            {
                var spot = a+dir*.3f+back*(LipHalf-.1f);
                var lean = (Vector3.up+back.World(0)*.35f).normalized;
                var flat = Vector3.Cross(lean,forward).normalized;
                var blade = Surface(spot,LipRise+.05f);
                Block(blade+lean*.08f,lean*.14f,forward*.11f,flat*.01f,Tone(Rgb(92,94,92),vary:.05f),2);
                Block(blade+lean*.62f,lean*.42f,forward*.018f,flat*.018f,Tone(Rgb(132,104,70),vary:.05f),0);
            }
            if (Roll(seed,i,905) < .16f)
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
            float floor=field.Elevation(foot);
            float last=floor+.08f;
            float deck=station ? StationBase(field,foot+d.normalized*Skirmish.PostRadius,d.normalized)+.13f : 0;
            for (int i=0;i<count;i++)
            {
                var p=foot+d*((i+.5f)/count);
                float y=Mathf.Max(field.Elevation(p),field.Elevation(p+along.Ground()))+.05f;
                if (station) y=Mathf.Max(y,Mathf.Lerp(floor+.08f,deck,(i+1f)/count));
                if (Mathf.Abs(y-last)>.1f)
                    Block(p.World((last+y)*.5f)-along,across,Vector3.up*(Mathf.Abs(y-last)*.5f),
                        along*.2f,Tone(timber,y,floor),0);
                Block(p.World(y),across,Vector3.up*.047f,along,Tone(boards,y,floor),0);
                last=y;
            }
        }

        // A closed end: planks across, wider towards the top like the walls.
        void Cap(Vector2 end, Vector2 dir, Revetment style)
        {
            piece = (int)Hash(end);
            var across = Vector2.Perpendicular(dir);
            var tones = style == Revetment.Sheet ? sheets : style == Revetment.Wattle ? withies : timber;
            for (int r = 0; r < 4; ++r)
            {
                float t = (r+.5f)/4;
                float half = Mathf.Lerp(FloorHalf,TopHalf,t)-.05f;
                var c = end+dir*Mathf.Lerp(.12f,.6f,t);
                float rise = (Depth-.03f)*t;
                Board(c-across*half,c+across*half,rise-Depth,Depth/8*.92f,.022f,
                    Tone(tones,rise),style == Revetment.Sheet ? 2 : 0);
            }
            for (int s = -1; s <= 1; s += 2)
                Post(end+across*(s*(FloorHalf-.12f))+dir*.02f,dir);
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
        void Course(Vector3 a, Vector3 b, Vector3 upA, Vector3 upB, Vector3 depthA, Vector3 depthB, Color32 tint, int kind)
        {
            var a0 = a-upA-depthA; var a1 = a+upA-depthA;
            var a2 = a+upA+depthA; var a3 = a-upA+depthA;
            var b0 = b-upB-depthB; var b1 = b+upB-depthB;
            var b2 = b+upB+depthB; var b3 = b-upB+depthB;
            Side(a0,a1,a2,a3,a-b);
            Side(b0,b1,b2,b3,b-a);
            Side(a0,a1,b1,b0,-depthA-depthB);
            Side(a3,a2,b2,b3,depthA+depthB);
            Side(a1,a2,b2,b1,upA+upB);
            Side(a0,a3,b3,b0,-upA-upB);

            void Side(Vector3 p, Vector3 q, Vector3 r, Vector3 s, Vector3 facing)
            {
                var n = Vector3.Cross(r-p,s-q).normalized;
                if (Vector3.Dot(n,facing)<0) n = -n;
                int k = positions.Count;
                positions.Add(p); positions.Add(q); positions.Add(r); positions.Add(s);
                FinishFace(k,(s-p)*.5f,(q-p)*.5f,n,tint,kind);
            }
        }

        void Face(Vector3 c, Vector3 u, Vector3 v, Vector3 facing, Color32 tint, int kind)
        {
            int k = positions.Count;
            positions.Add(c-u-v); positions.Add(c-u+v); positions.Add(c+u+v); positions.Add(c+u-v);
            FinishFace(k,u,v,facing.normalized,tint,kind);
        }

        void FinishFace(int k, Vector3 u, Vector3 v, Vector3 n, Color32 tint, int kind)
        {
            for (int j = 0; j < 4; ++j)
            {
                normals.Add(n);
                colors.Add(tint);
            }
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

        void Panel(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color32 tint, Vector2 g0, Vector2 g1)
        {
            int k = positions.Count;
            var n = Vector3.Cross(p1-p0,p3-p0).normalized;
            positions.Add(p0); positions.Add(p1); positions.Add(p2); positions.Add(p3);
            for (int j = 0; j < 4; ++j) colors.Add(tint);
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
                for (int j = 0; j < 4; ++j) { normals.Add(n); colors.Add(colors[a]); grains.Add(grains[a]); }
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

        // A soft, rounded sandbag: three rings of a squared ellipse and two caps.
        static readonly Vector3[] bagProfile = Profile(.32f), spoilProfile = Profile(1);

        static Vector3[] Profile(float round)
        {
            var profile = new Vector3[24];
            float[] heights = { -1, -.1f, .66f };
            float[] scales = { .9f, 1, .86f };
            for (int j = 0; j < 8; ++j)
            {
                float angle = (j+.5f)*Mathf.PI/4;
                float x = Mathf.Cos(angle), z = Mathf.Sin(angle);
                x = Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x),round);
                z = Mathf.Sign(z)*Mathf.Pow(Mathf.Abs(z),round);
                for (int r = 0; r < 3; ++r)
                    profile[r*8+j] = new Vector3(x*scales[r],heights[r],z*scales[r]);
            }
            return profile;
        }

        void Bag(Vector3 c, Vector3 along, Vector3 up, Vector3 across, Color32 tint, int kind = 1)
        {
            int k = positions.Count;
            var profile = kind == 3 ? spoilProfile : bagProfile;
            var ax = along.normalized; var ay = up.normalized; var az = across.normalized;
            float lx = along.magnitude, ly = up.magnitude, lz = across.magnitude;
            for (int r = 0; r < 3; ++r)
                for (int j = 0; j < 8; ++j)
                {
                    var p = profile[r*8+j];
                    float cx = p.x, cy = p.y, cz = p.z;
                    positions.Add(c+along*cx+up*cy+across*cz);
                    normals.Add((ax*cx/lx+ay*cy*1.4f/ly+az*cz/lz).normalized);
                    colors.Add(tint);
                    grains.Add(new Vector2(j*.08f+r*.03f,kind));
                }
            int top = positions.Count;
            positions.Add(c+up*.92f); normals.Add(ay); colors.Add(tint); grains.Add(new Vector2(0,kind));
            int bottom = positions.Count;
            positions.Add(c-up); normals.Add(-ay); colors.Add(tint); grains.Add(new Vector2(0,kind));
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
