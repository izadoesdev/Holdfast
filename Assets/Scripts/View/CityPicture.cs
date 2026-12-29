using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // Draws the houses of a surveyed city. Blocks of 64 m are one mesh each, laid out on other threads: every window near the
    // camera, walls without frames from above the street, whole walls with panes on them from above the quarter, and from above
    // the city sixteen blocks at once. Only the last is kept for all of it. How large a metre is on the screen decides, whatever lens looks at it. A house that somebody
    // looks into or that is damaged leaves its block and stands on its own. It only reads what the rules know of a house.
    internal sealed class CityPicture
    {
        const int Side=64, Wide=4;
        // Metres to a pixel from which on a window frame, then how deep a window sits in its wall (11.4 cm, HouseMesh.Fit), and
        // then a whole window can no longer be told. Below that a triangle is smaller than what the chip works on at once.
        internal const float Frames=.05f, Reveals=.114f;
        const float Windows=.4f;
        // The edge of a shadow is this many texels wide either way (TownShadows.Clearance), so it shows nothing smaller.
        const float Soft=2.5f;
        const int Texels=128, Holes=32;

        sealed class Drawn
        {
            internal Mesh Mesh;
            internal CityPieces Pieces; // Nothing for a house on its own.
            internal Work Work;
            internal bool Laid; // As it stands, if only to nothing: until something changes nobody lays it out again.
            internal bool Before; // This battle has laid it out already.
            internal bool Passing; // One of the near levels, let go of when others need the room.
            internal int Seen, Size; // The last picture that asked for it, and its corners if it may be let go of.
            internal bool Stays; // The city from above.
            internal bool Moves; // A falling house: the next pictures write into it.
        }

        // On the battlefield, along its edge, or beyond that (CityAround). It also says how finely it can be laid.
        enum Place : byte { Inside=CityMasonry.Level.Near, Edge=CityMasonry.Level.Middle, Beyond=CityMasonry.Level.Far }

        sealed class Block
        {
            internal readonly List<int> Houses=new(), Yards=new();
            internal Bounds Bounds;
            internal Place Place;
            internal readonly Drawn[] Close={ new() { Passing=true },new() { Passing=true },new() { Passing=true } }; // All levels but the far one.
            internal int Part; // Its piece of the quarter's mesh.
            internal CityMasonry.Level Shown, Casts; // What is seen of it and what throws its shadow.
        }

        sealed class Quarter
        {
            internal readonly List<Block> Blocks=new();
            internal readonly Drawn Far=new() { Stays=true };
            internal Bounds Bounds;
        }

        // One mesh in the making.
        sealed class Work
        {
            internal CityMasonry.Sheet Sheet;
            internal CityPieces Pieces;
            internal IEnumerator<bool> Steps;
            internal Exception Fault;
            internal volatile bool Done;
        }

        // A house that stands on its own.
        sealed class Lone
        {
            internal readonly Drawn Drawn=new();
            internal readonly MaterialPropertyBlock Look=new();
            internal readonly float[] Low=new float[5];
            internal CityFall Fall; // Once it gave way.
            internal float Ends=float.PositiveInfinity; // How high its walls last stood.
            internal List<Structure.WallHit> Hits=new(); // The holes it is drawn with.
            internal bool Stands, Settled; // Drawn in every picture; as Show would leave it again, with nobody looking in.
            internal int Known=-1; // Which of its hits were counted.
            internal bool Seen; // It stood a moment before it gave way.
            internal (int revision,int stage) Hurt=(-1,-1);
            internal Bounds Bounds;
            internal float Since; // The tick of this picture, while it falls.
        }

        readonly Battlefield map;
        readonly Structure[] houses;
        readonly CityAround around; // null where the survey ends with the battlefield
        readonly int first;
        readonly Quarter[] quarters;
        readonly (Quarter quarter,Block block)[] walls;
        readonly Dictionary<int,Lone> lone=new();
        readonly Material whole, pierced;
        readonly Texture2D homes;
        readonly Vector4[] states;
        readonly ConcurrentBag<CityMasonry> masons=new();
        readonly ConcurrentBag<CityMasonry.Sheet> sheets=new();
        readonly ConcurrentBag<CityFall.Desk> desks=new();
        readonly Plane[] planes=new Plane[6];
        readonly List<Drawn> kept=new();
        readonly Vector4[] holes=new Vector4[2*Holes], low=new Vector4[2];
        readonly Dictionary<int,List<CityMasonry.Lamp>> lamps;
        readonly Dictionary<(int,int),(List<int> yards,List<int> houses)> near;
        int[] corners=Array.Empty<int>();
        int underway, uploaded, size, most, waiting;
        bool stale=true;

#if UNITY_WEBGL && !UNITY_EDITOR
        // A browser gives the game one thread. It lays out a few houses in every frame.
        const int Hands=1;
#else
        // Behind the loading page nearly every core lays bricks. In play two do, on what the picture itself leaves over.
        static readonly int Hands=Mathf.Clamp(SystemInfo.processorCount-2,1,8), Few=Mathf.Min(Hands,2);
#endif

        // The city from above as the last battle found it. The title shows the land the next battle is fought on, so it is
        // laid out once for both.
        sealed class City
        {
            internal (District land,int armies,int first) Of;
            internal Quarter[] Quarters;
            internal (Quarter quarter,Block block)[] Walls;
            internal Dictionary<int,List<CityMasonry.Lamp>> Lamps;
            internal Dictionary<(int,int),(List<int> yards,List<int> houses)> Near;
        }
        static City laid;

        // The picture of a map's houses, or null where no survey put any.
        internal static CityPicture Of(Battlefield map,in Landscape.Country beyond)
        {
            var land=(map.Layout.Id,map.Layout.Armies,map.Structures.FindIndex(static s => s.City!=null));
            if (laid!=null && laid.Of!=land)
            {
                foreach (var quarter in laid.Quarters) UnityEngine.Object.Destroy(quarter.Far.Mesh);
                laid=null;
            }
            return map.Layout.houses is { Length:>0 } ? new(map,beyond,land) : null;
        }

        CityPicture(Battlefield map,in Landscape.Country beyond,(District,int,int first) land)
        {
            this.map=map;
            first=land.first;
            houses=new Structure[map.Layout.houses.Length];
            for (int i=0;i<houses.Length;i++) houses[i]=map.Structures[first+i];
            around=CityAround.Of(map,beyond,first+houses.Length);
            // Three houses that fall at once find their room ready. Clearing 30 MB in a battle would hold up a picture.
            System.Threading.Tasks.Parallel.For(0,3,_ => desks.Add(new CityFall.Desk(CityFall.Desk.Large)));
            var shader=Resources.Load<Shader>("Field/City");
            whole=new Material(shader) { name="City" };
            pierced=new Material(shader) { name="City alone" };
            pierced.EnableKeyword("_ALONE");
            pierced.SetFloat("_Cull",(float)CullMode.Off);
            foreach (string sheet in new[]{"CityColour","CityRelief"}) Shader.SetGlobalTexture("_"+sheet,Resources.Load<Texture2DArray>("Field/"+sheet));
            int rows=(first+houses.Length+(around?.Houses.Length ?? 0))/Texels+1;
            homes=new Texture2D(Texels,rows,TextureFormat.RGBAFloat,false,true) { name="City homes",filterMode=FilterMode.Point };
            states=new Vector4[Texels*rows];
            void Know(int id,Vector2 middle) => states[id]=new(middle.x,middle.y,0,CityMasonry.Number(id));
            foreach (var s in houses) Know(s.Id,s.Center);
            for (int i=0;i<around?.Houses.Length;i++) Know(around.First+i,around.Middle(i));
            laid??=Survey(land);
            (quarters,walls,lamps,near)=(laid.Quarters,laid.Walls,laid.Lamps,laid.Near);
            foreach (var quarter in quarters)
            {
                // Whatever the last battle was still laying out it keeps to itself.
                quarter.Far.Work=null;
                foreach (var block in quarter.Blocks)
                    foreach (var close in block.Close)
                        (close.Work,close.Laid,close.Before,close.Seen)=(null,close.Mesh,false,0);
                if (!quarter.Far.Mesh && Begin(quarter.Far,quarter.Blocks,CityMasonry.Level.Far)) waiting++;
            }
        }

        City Survey((District,int,int) land)
        {
            var blocks=new Dictionary<(int x,int z,Place place),Block>();
            Block At(Vector2 at,Place place=Place.Inside)
            {
                var key=(Mathf.FloorToInt(at.x/Side),Mathf.FloorToInt(at.y/Side),place);
                if (!blocks.TryGetValue(key,out var block)) blocks.Add(key,block=new Block { Place=place,Shown=CityMasonry.Level.Far });
                return block;
            }
            for (int i=0;i<houses.Length;i++) At(houses[i].Center).Houses.Add(i);
            var yards=map.Layout.yards;
            for (int i=0;i<yards.Length;i++) if (yards[i].path.Length>=4) At(new(yards[i].path[0],yards[i].path[1])).Yards.Add(i);
            for (int i=0;i<around?.Houses.Length;i++) At(around.Middle(i),i<around.Near ? Place.Edge : Place.Beyond).Houses.Add(i);
            for (int i=0;i<around?.Yards.Length;i++) At(new(around.Yards[i].path[0],around.Yards[i].path[1]),Place.Edge).Yards.Add(i);
            var owners=new (Quarter quarter,Block block)[yards.Length];
            var all=new Dictionary<(int,int),Quarter>();
            foreach (var ((x,z,place),block) in blocks)
            {
                // Good enough to choose with until the masonry says how far it goes.
                var middle=new Vector2(x+.5f,z+.5f)*Side;
                block.Bounds=new Bounds(middle.World((place==Place.Inside ? map.Natural(middle) : around.Ground(middle))+5),new(Side+30,24,Side+30));
                var key=(Mathf.FloorToInt((float)x/Wide),Mathf.FloorToInt((float)z/Wide));
                if (!all.TryGetValue(key,out var quarter)) all.Add(key,quarter=new Quarter { Bounds=block.Bounds });
                block.Part=quarter.Blocks.Count;
                quarter.Blocks.Add(block);
                quarter.Bounds.Encapsulate(block.Bounds);
                if (place==Place.Inside) foreach (int yard in block.Yards) owners[yard]=(quarter,block);
            }
            var list=new Quarter[all.Count];
            all.Values.CopyTo(list,0);
            // Which walls and houses the light of a window at a place can reach.
            var close=new Dictionary<(int,int),(List<int> yards,List<int> houses)>();
            IEnumerable<(List<int> yards,List<int> houses)> Round(Vector2 low,Vector2 high)
            {
                for (int z=Mathf.FloorToInt((low.y-LampReach)/Lot);z<=Mathf.FloorToInt((high.y+LampReach)/Lot);z++)
                for (int x=Mathf.FloorToInt((low.x-LampReach)/Lot);x<=Mathf.FloorToInt((high.x+LampReach)/Lot);x++)
                {
                    if (!close.TryGetValue((x,z),out var lot)) close.Add((x,z),lot=(new(),new()));
                    yield return lot;
                }
            }
            for (int i=0;i<yards.Length;i++)
            {
                Vector2 low=Vector2.positiveInfinity, high=Vector2.negativeInfinity;
                for (int j=0;j+1<yards[i].path.Length;j+=2)
                {
                    var p=new Vector2(yards[i].path[j],yards[i].path[j+1]);
                    (low,high)=(Vector2.Min(low,p),Vector2.Max(high,p));
                }
                if (low.x<=high.x) foreach (var lot in Round(low,high)) lot.yards.Add(i);
            }
            for (int i=0;i<houses.Length;i++)
            {
                var reach=Vector2.one*houses[i].Half.magnitude;
                foreach (var lot in Round(houses[i].Center-reach,houses[i].Center+reach)) lot.houses.Add(i);
            }
            return new City { Of=land,Quarters=list,Walls=owners,Lamps=new(),Near=close };
        }
        // The light of a window is followed this far, and what stands round it is listed by lots this wide.
        const float LampReach=5;
        const int Lot=16;

        // Every block stands there, if only as seen from above the city.
        internal bool Ready => waiting==0;

        // Pieces begun since the last line in the play log: the four levels and houses on their own, each for the first time,
        // because something changed, or once more because it was let go of. With a still camera all of them come to rest.
        readonly int[,] begun=new int[Houses+1,3];
        const int Houses=(int)CityMasonry.Level.Far+1; // on their own
        internal int Begun { get; private set; }
        internal bool AtRest => underway==0;
        internal string Report()
        {
            var text=new System.Text.StringBuilder("City pieces begun (new, changed, again):");
            for (int k=0;k<=Houses;k++)
            {
                text.Append(k==0 ? " " : ", ").Append(k==Houses ? "alone" : ((CityMasonry.Level)k).ToString()).Append(' ')
                    .Append(begun[k,0]).Append(' ').Append(begun[k,1]).Append(' ').Append(begun[k,2]);
            }
            Array.Clear(begun,0,begun.Length);
            return text.Append("; ").Append(underway).Append(" under way, ").Append(size/1000).Append(" k corners kept, at most ")
                .Append(most/1000).Append(" k in one picture, ").Append(lone.Count).Append(" houses alone").ToString();
        }

        bool Begin(Drawn into,List<Block> blocks,CityMasonry.Level level) => Begin(into,(int)level,(mason,work) => Lay(mason,work,blocks,level));
        bool Begin(Drawn into,int kind,Func<CityMasonry,Work,IEnumerable<bool>> lay)
        {
            if (into.Work!=null) return false;
            Begun++;
            begun[kind,into.Laid ? 1 : into.Before ? 2 : 0]++;
            if (!sheets.TryTake(out var sheet)) sheet=new();
            sheet.Clear();
            var work=into.Work=new Work { Sheet=sheet };
            IEnumerable<bool> Run()
            {
                if (!masons.TryTake(out var mason)) mason=new();
                foreach (bool step in lay(mason,work)) yield return step;
                sheet.Close();
                masons.Add(mason);
            }
            work.Steps=Run().GetEnumerator();
            underway++;
            busy.Add((into,work));
#if !UNITY_WEBGL || UNITY_EDITOR
            due.Enqueue(work);
            Interlocked.MemoryBarrier();
            if (hands<(Ready ? Few : Hands))
            {
                Interlocked.Increment(ref hands);
                Task.Run(Toil);
            }
#endif
            return true;
        }

        // Each hand takes the next piece as soon as it is done with the last, whatever the drawing thread is at.
        readonly ConcurrentQueue<Work> due=new();
        int hands;
        void Toil()
        {
            var thread=Thread.CurrentThread;
            thread.Priority=System.Threading.ThreadPriority.BelowNormal;
            try { Labour(); }
            finally { thread.Priority=System.Threading.ThreadPriority.Normal; } // The pool gives him other work next.
        }
        void Labour()
        {
            while (true)
            {
                while (due.TryDequeue(out var work))
                {
                    try { while (work.Steps.MoveNext()) { } }
                    catch (Exception fault) { work.Fault=fault; }
                    work.Done=true;
                }
                Interlocked.Decrement(ref hands);
                // Something may have come in just before he left.
                if (due.IsEmpty) return;
                Interlocked.Increment(ref hands);
            }
        }
        readonly List<(Drawn into,Work work)> busy=new();

        IEnumerable<bool> Lay(CityMasonry mason,Work work,List<Block> blocks,CityMasonry.Level level)
        {
            var gaps=torn;
            // From above the city each block is a piece. Nearer by it is the houses round one corner of it.
            int part=0;
            void Mark(Vector2 at) => work.Sheet.Marks.Add((work.Sheet.Points.Count,level==CityMasonry.Level.Far ? part :
                (Mathf.FloorToInt(at.y/CityPieces.Side)&3)*4+(Mathf.FloorToInt(at.x/CityPieces.Side)&3)));
            for (;part<blocks.Count;part++)
            {
                var block=blocks[part];
                bool inside=block.Place==Place.Inside;
                var yards=inside ? map.Layout.yards : around.Yards;
                System.Func<Vector2,float> land=inside ? map.Natural : around.Ground;
                foreach (int i in block.Houses)
                {
                    int known=work.Sheet.Lamps.Count;
                    if (inside)
                    {
                        Mark(houses[i].Center);
                        mason.House(houses[i],level,false,work.Sheet);
                    }
                    else if (level==CityMasonry.Level.Far && around.Houses[i].kind!="mosque")
                    {
                        // Nobody ever looks into it, and nothing more can be told from up here. Domes and minarets can.
                        var middle=around.Middle(i);
                        Mark(middle);
                        mason.Outline(around.Houses[i],(ushort)(around.First+i),around.Ground(middle),work.Sheet);
                    }
                    else
                    {
                        var plan=around.Plan(i);
                        Mark(plan.Center);
                        mason.House(plan,around.First+i,around.Ground(plan.Center),level,false,work.Sheet);
                    }
                    for (;known<work.Sheet.Lamps.Count;known++)
                    {
                        var lamp=work.Sheet.Lamps[known];
                        lamp.Clear=Clear(lamp.House,lamp.At.Ground(),lamp.Outward.Ground().normalized);
                        work.Sheet.Lamps[known]=lamp;
                    }
                    yield return true;
                }
                foreach (int i in block.Yards)
                {
                    Mark(new(yards[i].path[0],yards[i].path[1]));
                    mason.Yard(yards[i],i,(ushort)((inside ? first : around.First)+yards[i].house),land,level,work.Sheet,inside && gaps.TryGetValue(i,out var open) ? open : null);
                }
                yield return true;
            }
            work.Pieces=new(work.Sheet,level==CityMasonry.Level.Far ? blocks.Count : 16);
        }

        // Where a wall was breached its block is laid out again, at every distance. Until then it stands as it was.
        void Breaches()
        {
            if (breached<map.YardGaps.Count)
            {
                // The masons may still read the old list.
                var next=new Dictionary<int,Battlefield.YardGap[]>(torn);
                for (;breached<map.YardGaps.Count;breached++)
                {
                    var gap=map.YardGaps[breached];
                    var all=next.TryGetValue(gap.Yard,out var before) ? new List<Battlefield.YardGap>(before) : new();
                    all.Add(gap);
                    next[gap.Yard]=all.ToArray();
                    var (quarter,block)=walls[gap.Yard];
                    if (block==null) continue;
                    again.Add((quarter.Far,quarter.Blocks,CityMasonry.Level.Far));
                    for (int k=0;k<block.Close.Length;k++) again.Add((block.Close[k],new List<Block> { block },(CityMasonry.Level)k));
                }
                torn=next;
            }
            for (int i=again.Count-1;i>=0;i--)
            {
                var (into,blocks,level)=again[i];
                if (into.Work!=null) continue;
                again.RemoveAt(i);
                if (again.Exists(a => a.into==into) || !into.Laid) continue;
                // What nobody looks at waits until somebody does.
                if (!into.Stays && into.Seen<drawn) { Drop(into); continue; }
                Begin(into,blocks,level);
                if (into.Stays) waiting++;
            }
        }
        Dictionary<int,Battlefield.YardGap[]> torn=new();
        readonly List<(Drawn into,List<Block> blocks,CityMasonry.Level level)> again=new();
        int breached;

        // How far light or bricks get from a wall before a garden wall or another house stands in their way, 5 m at most.
        float Clear(int house,Vector2 from,Vector2 way)
        {
            const float most=LampReach;
            float clear=most;
            var to=from+most*way;
            if (!near.TryGetValue((Mathf.FloorToInt(from.x/Lot),Mathf.FloorToInt(from.y/Lot)),out var lot)) return clear;
            var yards=map.Layout.yards;
            foreach (int i in lot.yards)
            {
                var path=yards[i].path;
                for (int j=0;j+3<path.Length;j+=2)
                {
                    Vector2 a=new Vector2(path[j],path[j+1])-from, b=new Vector2(path[j+2],path[j+3])-from;
                    float sideA=way.x*a.y-way.y*a.x, sideB=way.x*b.y-way.y*b.x;
                    if (sideA*sideB>0 || sideA==sideB) continue;
                    float off=Vector2.Dot(Vector2.Lerp(a,b,sideA/(sideA-sideB)),way);
                    if (off>0) clear=Mathf.Min(clear,off);
                }
            }
            foreach (int i in lot.houses)
            {
                var other=houses[i];
                if (other.Id==house || (other.Center-from).sqrMagnitude>(most+other.Half.magnitude)*(most+other.Half.magnitude)) continue;
                Vector2 start=other.ToLocal(from), along=other.ToLocal(to)-start;
                float enter=0, leave=1;
                for (int k=0;k<2;k++)
                {
                    if (Mathf.Abs(along[k])<1e-4f) { if (Mathf.Abs(start[k])>other.Half[k]) leave=-1; continue; }
                    float p=(-other.Half[k]-start[k])/along[k], q=(other.Half[k]-start[k])/along[k];
                    (enter,leave)=(Mathf.Max(enter,Mathf.Min(p,q)),Mathf.Min(leave,Mathf.Max(p,q)));
                }
                if (enter<leave) clear=Mathf.Min(clear,most*enter);
            }
            return clear;
        }

        // The windows of a house that throw lamplight on the ground.
        internal List<CityMasonry.Lamp> Lamps(int house) => lamps.GetValueOrDefault(house);

        // Starts what is waiting and brings what is done to the graphics card, a little in every frame.
        internal void Advance()
        {
            uploaded=0;
            Breaches();
#if UNITY_WEBGL && !UNITY_EDITOR
            int span=Ready ? 3 : 12;
#else
            // Behind the loading page as much goes to the card as fits into the step, in play a millisecond's worth in every
            // frame, and one piece at least.
            int span=Ready ? 1 : FieldGame.LoadStep;
#endif
            long until=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency*span/1000;
            for (int i=0;i<busy.Count;i++)
            {
                var (into,work)=busy[i];
#if UNITY_WEBGL && !UNITY_EDITOR
                bool more=true;
                while (System.Diagnostics.Stopwatch.GetTimestamp()<until && (more=work.Steps.MoveNext())) { }
                if (more) break;
#else
                if (!work.Done) continue;
                if (uploaded>0 && System.Diagnostics.Stopwatch.GetTimestamp()>=until) break;
                // A fault in the masonry is told once and leaves that block as it was.
                if (work.Fault!=null) Debug.LogException(work.Fault);
                else
#endif
                    Upload(into,work);
                into.Laid=into.Before=true;
                busy.RemoveAt(i--);
                underway--;
                into.Work=null;
                if (into.Stays) waiting--;
                sheets.Add(work.Sheet);
            }
        }

        static readonly VertexAttributeDescriptor[] layout={
            new(VertexAttribute.Position,VertexAttributeFormat.Float32,3), new(VertexAttribute.Normal,VertexAttributeFormat.SNorm8,4),
            new(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4), new(VertexAttribute.TexCoord0,VertexAttributeFormat.SNorm16,2),
            new(VertexAttribute.TexCoord1,VertexAttributeFormat.UNorm16,2), new(VertexAttribute.TexCoord2,VertexAttributeFormat.UNorm8,4)
        };
        internal static readonly MeshUpdateFlags Plain=MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        void Upload(Drawn into,Work work)
        {
            var points=work.Sheet.Points;
            Drop(into);
            int house=-1;
            foreach (var lamp in work.Sheet.Lamps)
            {
                if (lamp.House!=house) lamps[house=lamp.House]=new();
                lamps[house].Add(lamp);
            }
            if (points.Count==0) return;
            var mesh=into.Mesh=new Mesh { name="City block",hideFlags=HideFlags.HideAndDontSave };
            mesh.SetVertexBufferParams(points.Count,layout);
            mesh.SetVertexBufferData(points,0,0,points.Count,0,Plain);
            // All faces as they lie, piece by piece and what is pierced last. Then what is solid once more, as it is sorted when
            // the whole mesh is drawn at once.
            var pieces=into.Pieces=work.Pieces;
            var order=work.Sheet.Order;
            int once=points.Count/4*6, solid=pieces==null ? 0 : work.Sheet.Solid/4*6;
            if (corners.Length<Mathf.Max(once,solid))
            {
                int from=corners.Length;
                Array.Resize(ref corners,Mathf.Max(once,from*3/2)/6*6);
                for (int i=from;i<corners.Length;i++) corners[i]=i/6*4+quad[i%6];
            }
            mesh.SetIndexBufferParams(once+solid,IndexFormat.UInt32);
            mesh.SetIndexBufferData(corners,0,0,once,Plain);
            SubMeshDescriptor Part(int from,int count,Bounds bounds,int start=0) =>
                new(start+from*6,count*6) { bounds=bounds,firstVertex=start>0 ? 0 : 4*from,vertexCount=start>0 ? work.Sheet.Solid : 4*count };
            var (Low,High)=(work.Sheet.Low,work.Sheet.High);
            var bounds=new Bounds((Low+High)*.5f,High-Low);
            var last=Part(work.Sheet.Solid/4,(points.Count-work.Sheet.Solid)/4,bounds);
            if (pieces==null)
            {
                mesh.subMeshCount=2;
                mesh.SetSubMesh(0,Part(0,work.Sheet.Solid/4,bounds),Plain);
                mesh.SetSubMesh(1,last,Plain);
            }
            else
            {
                if (turned.Length<solid) turned=new int[solid*3/2/6*6];
                for (int i=0;i<solid;i++) turned[i]=order[i/6]*4+quad[i%6];
                mesh.SetIndexBufferData(turned,0,once,solid,Plain);
                parts.Clear();
                void Cut(CityPieces.Piece piece,int start)
                {
                    var room=piece.Empty ? default : piece.Bounds;
                    for (int g=0;g<piece.Start.Length-1;g++)
                    for (int h=g;h<piece.Start.Length-1;h++) parts.Add(Part(piece.Start[g],piece.Start[h+1]-piece.Start[g],room,start));
                }
                Cut(pieces.Whole,once);
                parts.Add(last);
                foreach (var piece in pieces.Pieces) Cut(piece,0);
                mesh.SetSubMeshes(parts,Plain);
            }
            mesh.bounds=bounds;
            if (into.Moves) mesh.MarkDynamic();
            mesh.UploadMeshData(!into.Moves);
            uploaded+=points.Count;
            if (!into.Passing) return;
            into.Seen=drawn;
            into.Size=points.Count;
            size+=points.Count;
            kept.Add(into);
        }
        static readonly int[] quad={ 0,1,2,0,2,3 };
        int[] turned=Array.Empty<int>();
        readonly List<SubMeshDescriptor> parts=new();

        void Drop(Drawn drawn)
        {
            drawn.Laid=false;
            if (!drawn.Mesh) return;
            UnityEngine.Object.Destroy(drawn.Mesh);
            drawn.Mesh=null;
            if (kept.Remove(drawn)) size-=drawn.Size;
        }

        // What the shader reads of each house (City.shader, Read).
        const int Apart=1, Dark=2;
        internal bool Changed(int id) => ((int)states[id].z&Apart)!=0 || lone.ContainsKey(id);
        void Mark(int id,int flag,bool on)
        {
            int now=(int)states[id].z, next=on ? now|flag : now&~flag;
            if (now==next) return;
            states[id].z=next;
            stale=true;
        }
        // People near a fight put out the light (FieldView.Hush).
        internal void Hush(int id,bool dark) => Mark(id,Dark,dark);

        readonly List<Rect> facing=new(), standing=new();

        // How far a wall goes on around a mark on it, in metres, or 0 where there is none. The walls are the blocks that stop
        // the shot, so a breach ends them here too. Who asks needs to know it no further than `within`, and only what stands
        // that near is looked at: the whole front of a large house, for all its marks, took a tenth of a second at every hit.
        internal float Clearance(Structure s,Vector3 at,Vector3 normal,float within)
        {
            var outward=s.ToLocal(at.Ground()+normal.Ground())-s.ToLocal(at.Ground());
            int across=Mathf.Abs(outward.x)>.999f ? 0 : 2;
            if (Mathf.Abs(across==0 ? outward.x : outward.y)<=.999f) return 0; // No wall stands askew in its house.
            bool high=(across==0 ? outward.x : outward.y)>0;
            var here=s.ToLocal(at.Ground());
            float plane=across==0 ? here.x : here.y;
            var mark=new Vector2(across==0 ? here.y : here.x,at.y-s.Foundation);
            facing.Clear();
            standing.Clear();
            var blocks=s.WallBlocks;
            within+=.01f; // More than any of the tolerances below.
            for (int i=0;i<blocks.Length;i+=6)
            {
                if (blocks[i+1]>mark.y+within || blocks[i+4]<mark.y-within ||
                    blocks[i+2-across]>mark.x+within || blocks[i+5-across]<mark.x-within) continue;
                float face=blocks[i+across+(high ? 3 : 0)], back=blocks[i+across+(high ? 0 : 3)];
                float past=high ? face-plane : plane-face, behind=high ? back-plane : plane-back;
                var side=Rect.MinMaxRect(blocks[i+2-across],blocks[i+1],blocks[i+5-across],blocks[i+4]);
                if (Mathf.Abs(past)<.002f) facing.Add(side);
                else if (past>0 && behind<.002f) standing.Add(side); // Another wall comes out of this one here.
            }
            float nearest=float.MaxValue;
            bool held=false;
            foreach (var wall in facing)
            {
                held|=wall.Contains(mark);
                Edge(true,wall.xMin-.003f,wall.xMin,wall.yMin,wall.yMax,0);
                Edge(true,wall.xMax+.003f,wall.xMax,wall.yMin,wall.yMax,0);
                Edge(false,wall.yMin-.003f,wall.yMin,wall.xMin,wall.xMax,0);
                Edge(false,wall.yMax+.003f,wall.yMax,wall.xMin,wall.xMax,0);
            }
            if (!held) return 0;
            foreach (var wall in standing) Near(wall);
            return Mathf.Max(0,Mathf.Sqrt(nearest)-.002f);

            void Near(Rect r) => nearest=Mathf.Min(nearest,(Vector2.Max(r.min,Vector2.Min(r.max,mark))-mark).sqrMagnitude);

            // What no other block goes on from is an edge of the wall. `beside` lies just past it.
            void Edge(bool upright,float beside,float line,float from,float to,int next)
            {
                for (;next<facing.Count && to-from>.004f;next++)
                {
                    var r=facing[next];
                    var (low,top)=upright ? (r.xMin,r.xMax) : (r.yMin,r.yMax);
                    if (beside<low || beside>top) continue;
                    var (begins,ends)=upright ? (r.yMin,r.yMax) : (r.xMin,r.xMax);
                    if (ends<=from || begins>=to) continue;
                    if (begins>from) Edge(upright,beside,line,from,begins,next+1);
                    from=ends;
                }
                if (to-from>.004f) Near(upright ? Rect.MinMaxRect(line,from,line,to) : Rect.MinMaxRect(from,line,to,line));
            }
        }

        // Draws a house on its own: `level` is the storey looked into, below 0 when its roof is on. `seen` says that it stood
        // a moment ago if it lies in ruins now. Returns the fall in the picture that lets go of it.
        internal CityFall Show(Structure s,int level,Vector2 look,float dt,bool seen,float tick)
        {
            if (s.Cleared)
            {
                Mark(s.Id,Apart,true);
                Leave(s.Id);
                return null;
            }
            bool needed=level>=0 || s.Collapsed || s.Stage>0 || s.FractureCount>0;
            float full=s.Height+2;
            if (!lone.TryGetValue(s.Id,out var own))
            {
                if (!needed) return null;
                lone.Add(s.Id,own=new Lone());
                Array.Fill(own.Low,full);
            }
            if (s.Collapsed) return Down(own,s,seen,tick);
            own.Seen=false;
            if (own.Fall!=null || own.Known!=s.FractureRevision)
            {
                var hits=new List<Structure.WallHit>();
                for (int i=0;i<s.FractureCount;i++) if (s.Fracture(i).Opened) hits.Add(s.Fracture(i));
                if (own.Known>=0 && own.Fall==null && own.Hits.Count==hits.Count) own.Known=s.FractureRevision;
                else
                {
                    var decks=s.FloorBlocks;
                    if (Begin(own.Drawn,Houses,(mason,work) => Alone(mason,work,s,hits,decks))) (own.Fall,own.Hits,own.Known,own.Drawn.Moves)=(null,hits,s.FractureRevision,false);
                }
            }
            bool still=true;
            float floor=HousePlan.Plinth+level*HousePlan.Pitch;
            for (int k=0;k<own.Low.Length;k++)
            {
                float goal=full;
                if (level>=0)
                {
                    // Walls the camera sees from within stay up, as in the houses of a town (FieldView.StandWalls).
                    var outward=k switch { 1 => Vector2.down, 2 => Vector2.up, 3 => Vector2.left, _ => Vector2.right };
                    bool stands=k>0 && Vector2.Dot(look,s.ToWorld(outward)-s.Center)>(own.Low[k]>floor+2 ? .09f : .26f);
                    goal=floor+(k==0 ? FieldView.CutRoom : stands ? HousePlan.Pitch-HousePlan.Slab-.02f : FieldView.CutSill);
                }
                own.Low[k]=Mathf.MoveTowards(own.Low[k],goal,dt*Mathf.Max(12,5.5f*(full-goal)));
                still&=own.Low[k]==goal;
            }
            if (!needed && still)
            {
                // Closed and whole again, it goes back into its block.
                Mark(s.Id,Apart,false);
                Leave(s.Id);
                return null;
            }
            if (!own.Drawn.Mesh) return null;
            Mark(s.Id,Apart,true);
            own.Stands=true;
            Describe(own,s);
            own.Settled=still && level<0 && own.Drawn.Work==null && Stays(own,s);
            return null;
        }

        // A house that gave way. What stood stands until the first picture of its fall is laid out.
        CityFall Down(Lone own,Structure s,bool seen,float tick)
        {
            own.Settled=false;
            own.Since=tick;
            own.Seen|=seen;
            if (own.Fall==null)
            {
                if (own.Drawn.Work!=null) return null;
                var (next,hits,decks)=(new CityFall(s,map,own.Seen,own.Ends,own.Hits,desks),own.Hits,s.FloorBlocks);
                if (Begin(own.Drawn,Houses,(mason,work) => Falls(mason,work,s,next,hits,decks))) (own.Fall,own.Drawn.Moves)=(next,own.Seen);
                return null;
            }
            var fall=own.Fall;
            if (own.Drawn.Work!=null) return null;
            bool begins=fall.Began==null;
            if (begins)
            {
                fall.LetGo(tick);
                Mark(s.Id,Apart,true);
                own.Stands=true;
                Describe(own,s);
                fall.Settled=!fall.Seen;
            }
            else if (fall.Lies) fall.Settled=true;
            else if (!fall.Settled && (tick-fall.Began.Value)*Skirmish.Step>=fall.End &&
                Begin(own.Drawn,Houses,(_,work) => { fall.Rest(work.Sheet); return Array.Empty<bool>(); }))
            {
                fall.Lies=true;
                own.Drawn.Moves=false;
            }
            own.Settled=Stays(own,s);
            return begins && fall.Seen ? fall : null;
        }

        // The house that fell in front of the player, or fell before anybody looked.
        internal CityFall Fall(int id) => lone.TryGetValue(id,out var own) ? own.Fall : null;

        // Once nobody is laying it out any more.
        void Leave(int id)
        {
            if (!lone.TryGetValue(id,out var own)) return;
            own.Stands=own.Settled=false;
            if (own.Drawn.Work!=null) return;
            Drop(own.Drawn);
            lone.Remove(id);
        }

        static bool Stays(Lone own,Structure s) =>
            !s.Cleared && (s.Collapsed ? own.Fall is { Settled:true } : own.Fall==null && own.Known==s.FractureRevision && own.Hurt==(s.FractureRevision,s.Stage));

        // Whether Show has something to do for a house nobody looks into. A settled one stays in the picture without it.
        internal bool NeedsShow(Structure s) => lone.TryGetValue(s.Id,out var own) ? !own.Settled || !Stays(own,s) :
            s.Cleared ? ((int)states[s.Id].z&Apart)==0 : s.Collapsed || s.Stage>0 || s.FractureCount>0;

        IEnumerable<bool> Falls(CityMasonry mason,Work work,Structure s,CityFall fall,List<Structure.WallHit> hits,float[] decks)
        {
            foreach (bool step in Alone(mason,work,s,hits,decks)) yield return step;
            fall.Break(mason,work.Sheet);
        }

        IEnumerable<bool> Alone(CityMasonry mason,Work work,Structure s,List<Structure.WallHit> hits,float[] decks)
        {
            mason.House(s,CityMasonry.Level.Near,true,work.Sheet);
            yield return true;
            foreach (var hit in hits)
            {
                var from=s.ToWorld(hit.Point.Ground());
                mason.Breach(s,hit,decks,map,hit.OnRoof ? 0 : Clear(s.Id,from,s.ToWorld(hit.Point.Ground()+hit.Normal)-from),work.Sheet);
                yield return true;
            }
        }

        void Describe(Lone own,Structure s)
        {
            var axis=s.ToWorld(Vector2.right)-s.Center;
            if (own.Hurt!=(s.FractureRevision,s.Stage) || own.Bounds.size==Vector3.zero)
            {
                own.Hurt=(s.FractureRevision,s.Stage);
                int count=0;
                // The last ones count if there are more than the picture can hold.
                if (!s.Collapsed)
                    for (int i=s.FractureCount-1;i>=0 && count<Holes;i--)
                    {
                        var hit=s.Fracture(i);
                        if (!hit.Opened) continue;
                        var hole=hit.Opening(s);
                        holes[2*count]=hole.center;
                        holes[2*count+1]=new(hole.extents.x,hole.extents.y,hole.extents.z,hit.OnRoof ? 1 : 0);
                        count++;
                    }
                own.Look.SetVector("_House",new(s.Center.x,s.Center.y,axis.x,axis.y));
                own.Look.SetVector("_Broken",new(s.Foundation,count,s.Collapsed ? 1 : s.Stage/3f,s.Collapsed ? 99 : Mathf.Min(99,s.BrokenOff)));
                own.Look.SetVectorArray("_Holes",holes);
                float reach=2*s.Half.magnitude+5;
                own.Bounds=new Bounds(s.Center.World(s.Foundation+.5f*s.Height),new(reach,s.Height+8,reach));
            }
            own.Ends=s.BrokenOff;
            if (s.Collapsed) own.Bounds=own.Fall.Room;
            low[0]=s.Collapsed ? new(99,99,99,99) : new(own.Low[0],0,0,0);
            low[1]=s.Collapsed ? low[0] : new(own.Low[1],own.Low[2],own.Low[3],own.Low[4]);
            own.Look.SetVectorArray("_Low",low);
        }

        internal static float Pixel(Camera camera) =>
            2f/camera.pixelHeight*(camera.orthographic ? camera.orthographicSize : Mathf.Tan(.5f*camera.fieldOfView*Mathf.Deg2Rad));

        internal static CityMasonry.Level Level(float metres) =>
            metres<Frames ? CityMasonry.Level.Near : metres<Reveals ? CityMasonry.Level.Middle : metres<Windows ? CityMasonry.Level.Flush : CityMasonry.Level.Far;

        internal void Draw(Camera camera)
        {
            Advance();
            if (stale)
            {
                stale=false;
                homes.SetPixelData(states,0);
                homes.Apply(false);
                Shader.SetGlobalTexture("_CityHomes",homes);
            }
            GeometryUtility.CalculateFrustumPlanes(camera,planes);
            var eye=camera.transform.position;
            float pixel=Pixel(camera);
            // What stands beyond the edge of the picture still throws its shadow into it.
            var ray=Landscape.LightRay;
            var shade=new Vector3(ray.x,0,ray.z)*(12/Mathf.Max(.15f,-ray.y));
            int now=drawn+1;
            Corners=default;
            // A lens without perspective looks from far away.
            if (camera.orthographic) eye-=1e5f*camera.transform.forward;
            var draw=new RenderParams(whole) { camera=camera,shadowCastingMode=ShadowCastingMode.Off,receiveShadows=true };
            var shadow=Level(Soft*FieldView.TownShadows.Texel(camera));
            // Whole walls throw the shadow of walls built up round their windows: nobody lays them out for that alone.
            if (shadow==CityMasonry.Level.Flush) shadow=CityMasonry.Level.Middle;

            float Metres(Bounds bounds) => pixel*(camera.orthographic ? 1 : Mathf.Sqrt(bounds.SqrDistance(eye)));

            // What there is of the block at this level. Until it is laid out the nearest other one does, or the far one.
            CityMasonry.Level Laid(Block block,CityMasonry.Level wanted)
            {
                wanted=(CityMasonry.Level)Mathf.Max((int)wanted,(int)block.Place);
                if (wanted==CityMasonry.Level.Far) return wanted;
                var close=block.Close[(int)wanted];
                close.Seen=now;
                if (close.Mesh) return wanted;
                if (!close.Laid && underway<2*Hands) Begin(close,new List<Block> { block },wanted);
                for (int off=1;off<block.Close.Length;off++)
                    for (int side=-1;side<=1;side+=2)
                    {
                        int other=(int)wanted+side*off;
                        if (other<0 || other>=block.Close.Length || !block.Close[other].Mesh) continue;
                        block.Close[other].Seen=now;
                        return (CityMasonry.Level)other;
                    }
                return CityMasonry.Level.Far;
            }

            bool Seen(Bounds bounds)
            {
                bounds.Encapsulate(new Bounds(bounds.center+shade,bounds.size));
                return GeometryUtility.TestPlanesAABB(planes,bounds);
            }

            foreach (var quarter in quarters)
            {
                if (!Seen(quarter.Bounds)) continue;
                bool all=quarter.Far.Mesh;
                // Where the nearest corner of it is far away all of it is.
                if (!all || Level(Metres(quarter.Bounds))!=CityMasonry.Level.Far)
                foreach (var block in quarter.Blocks)
                {
                    block.Shown=CityMasonry.Level.Far;
                    if (!Seen(block.Bounds)) continue;
                    block.Shown=Laid(block,Level(Metres(block.Bounds)));
                    block.Casts=shadow>block.Shown ? Laid(block,shadow) : block.Shown;
                    all&=block.Shown==CityMasonry.Level.Far;
                }
                if (all)
                {
                    Show(draw,quarter.Far,eye);
                    Cast(draw,quarter.Far.Mesh,quarter.Far.Pieces.Whole);
                    continue;
                }
                foreach (var block in quarter.Blocks)
                {
                    if (!Seen(block.Bounds)) continue;
                    if (block.Shown!=CityMasonry.Level.Far) Show(draw,block.Close[(int)block.Shown],eye);
                    else if (quarter.Far.Mesh) Show(draw,quarter.Far.Mesh,quarter.Far.Pieces.Pieces[block.Part],eye);
                    if (block.Casts!=CityMasonry.Level.Far) Cast(draw,block.Close[(int)block.Casts].Mesh,block.Close[(int)block.Casts].Pieces.Whole);
                    else if (quarter.Far.Mesh) Cast(draw,quarter.Far.Mesh,quarter.Far.Pieces.Pieces[block.Part]);
                }
            }
            foreach (var own in lone.Values)
            {
                if (!own.Stands || !Seen(own.Bounds)) continue;
                if (own.Drawn.Moves && own.Fall?.Began is float began && own.Drawn.Work==null) own.Fall.Move(own.Drawn.Mesh,(own.Since-began)*Skirmish.Step);
                var alone=draw;
                alone.shadowCastingMode=ShadowCastingMode.On;
                (alone.material,alone.matProps,alone.worldBounds)=(pierced,own.Look,own.Bounds);
                for (int i=0;i<own.Drawn.Mesh.subMeshCount;i++) Graphics.RenderMesh(alone,own.Drawn.Mesh,i,Matrix4x4.identity);
            }
            Forget(now);
            drawn=now;
        }
        int drawn; // The last picture. The city counts its own.

        // What the last picture gave the graphics chip of the blocks: corners to look at, and corners that throw a shadow.
        internal (int seen,int cast) Corners { get; private set; }

        // What this lens sees of a mesh: some ways of all of it, or some of the ways of some of its pieces, whichever is less.
        void Show(in RenderParams draw,Drawn drawn,Vector3 eye)
        {
            runs.Clear();
            spare.Clear();
            var (triangles,price)=CityPieces.See(drawn.Pieces.Whole,eye,planes,runs);
            var (some,least)=(0,0);
            foreach (var piece in drawn.Pieces.Pieces)
            {
                var (more,dear)=CityPieces.See(piece,eye,planes,spare);
                (some,least)=(some+more,least+dear);
            }
            Submit(draw,drawn.Mesh,drawn.Pieces.Whole.Bounds,least<price ? spare : runs,least<price ? some : triangles);
            var last=drawn.Mesh.GetSubMesh(drawn.Pieces.Pierced);
            if (last.vertexCount==0) return;
            var open=draw;
            (open.material,open.worldBounds)=(pierced,last.bounds);
            Graphics.RenderMesh(open,drawn.Mesh,drawn.Pieces.Pierced,Matrix4x4.identity);
            Corners=(Corners.seen+last.vertexCount,Corners.cast);
        }
        void Show(in RenderParams draw,Mesh mesh,CityPieces.Piece piece,Vector3 eye)
        {
            runs.Clear();
            Submit(draw,mesh,piece.Bounds,runs,CityPieces.See(piece,eye,planes,runs).triangles);
        }
        readonly List<int> runs=new(), spare=new();

        void Submit(RenderParams draw,Mesh mesh,Bounds bounds,List<int> these,int triangles)
        {
            draw.worldBounds=bounds;
            foreach (int run in these) Graphics.RenderMesh(draw,mesh,run,Matrix4x4.identity);
            Corners=(Corners.seen+2*triangles,Corners.cast);
        }

        // Its shadow. The sun sees other walls than the lens does.
        void Cast(RenderParams draw,Mesh mesh,CityPieces.Piece piece)
        {
            if (piece.Empty) return;
            draw.worldBounds=piece.Bounds;
            draw.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
            Cast(draw,mesh,piece.All);
            if (piece.First>0) return; // Only a block nearby has pierced parts, and it casts them with the rest of it.
            int last=piece.Runs;
            if (mesh.GetSubMesh(last).vertexCount==0) return;
            draw.material=pierced;
            Cast(draw,mesh,last);
        }
        void Cast(RenderParams draw,Mesh mesh,int part)
        {
            Graphics.RenderMesh(draw,mesh,part,Matrix4x4.identity);
            Corners=(Corners.seen,Corners.cast+mesh.GetSubMesh(part).indexCount/6*4);
        }

        // Room for twice the corners that the fullest picture of this battle needed: whoever moves on by a whole picture and
        // back again finds everything still there. Whatever was seen longest ago goes first.
        void Forget(int now)
        {
            if (size<=2*most) return;
            int needed=0;
            foreach (var drawn in kept) if (drawn.Seen==now) needed+=drawn.Size;
            most=Mathf.Max(most,needed);
            while (size>2*most)
            {
                Drawn oldest=null;
                foreach (var drawn in kept)
                    if (drawn.Seen<now && (oldest==null || drawn.Seen<oldest.Seen)) oldest=drawn;
                if (oldest==null) return;
                Drop(oldest);
            }
        }

        internal void Dispose()
        {
            due.Clear();
            foreach (var own in lone.Values) Drop(own.Drawn);
            foreach (var drawn in new List<Drawn>(kept)) Drop(drawn);
            // The next battle finds every wall standing.
            foreach (var quarter in quarters)
                if (quarter.Blocks.Exists(b => b.Yards.Exists(torn.ContainsKey))) Drop(quarter.Far);
            foreach (var thing in new UnityEngine.Object[]{ whole,pierced,homes }) UnityEngine.Object.Destroy(thing);
        }
    }
}
