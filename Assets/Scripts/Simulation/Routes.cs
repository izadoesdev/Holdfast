using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Travel : byte { Foot = 1, Wheel = 2 }

    // Single-threaded scratch space reused for every formation's search.
    public sealed partial class Routes
    {
        internal readonly FieldSize Size;
        readonly int Width, Height;
        readonly byte[] blocked;
        // Trees and fence samples can overlap each other and permanent objects.
        // Keep the hot path on the combined byte mask, even after clearing.
        readonly byte[] fixedMask;
        // Only store extra claims. A cleared footprint must leave overlapping obstacles intact.
        readonly Dictionary<int,int> overlaps=new();
        // Paths use cell centres. Actual bodies can stand closer to the wall
        // than a whole cell, especially when it lies exactly on a grid line.
        const byte NearWall=4, WallCenter=8;
        // A trench never closes the ground to wheels. Crossing one costs a
        // vehicle about twenty-five metres of road, so it goes round an end
        // that is near and straight over a cut that is long.
        const byte Ditch=16, TrackBlock=32, Crater=64, TightWheel=128;
        // Roads, flags and decks, where a vehicle keeps its road speed, and how many of a block's cells they cover.
        readonly byte[] road;
        bool Road(int cell) => (road[cell>>3]&(1<<(cell&7)))!=0;
        [LanLocal("Immutable gradient and soil survey rebuilt from the map and bridge decks.")]
        readonly Laws.Ground[] terrain;
        [LanLocal("Owner of the immutable soil survey")] readonly Battlefield field;
        readonly byte[] roadCells;
        const int DitchCost=50;
        const float Clearance=.64f, WallReach=Clearance+.708f;
        const float GoodsRoom=.5f; // Half a grid square. Test the whole square against upright cargo.
        const int PassageReach=3;
        readonly bool[] checkPassage;
        internal sealed class WallSpan
        {
            internal readonly int Id;
            internal readonly Vector2 a;
            internal Vector2 b;
            internal readonly float Height, Thickness;
            internal readonly CoverMaterial Material;
            internal readonly bool Growth;

            internal WallSpan(int id,Vector2 start,Vector2 end,float height,float thickness,CoverMaterial material,bool growth)
            {
                Id=id;
                a=start;
                b=end;
                Height=height;
                Thickness=thickness;
                Material=material;
                Growth=growth;
            }

            internal bool Low => Height>0 && Height<=1.25f && Thickness<=.7f;
        }

        int nextWall;
        readonly List<WallSpan>[] walls;
        static int GridMask(Travel mode) => mode==Travel.Foot ? (int)mode|WallCenter : (int)mode;
        // One byte holds the usual overlapping obstacle counts. Keep the full counts for crowded cells.
        readonly byte[] scenery;
        [LanLocal("Overflow of the derived obstacle grid")]
        readonly Dictionary<int,(ushort foot,ushort wheel,ushort goods)> crowdedCells=new();
        readonly Dictionary<int,BridgeSpan> crossings=new();
        readonly bool[] bridgeBlocks;
        // Whatever stops a hull, as the box it fills: a house, a stall, a fence, a trunk, the cut beside a
        // deck. Each block lists all that a hull with its middle in that block can touch. The wheel grid is
        // these same boxes with room for half a truck, so a road never leads where a box forbids.
        internal const float WheelRoom=1.68f;
        internal const float HullReach=5.3f;
        // Adjacent blocks index the same obstacle, including its full hull clearance.
        sealed class Solid
        {
            internal readonly Strip Box;
            internal Solid(Strip box) => Box=box;
        }
        readonly List<Solid>[] solids;
        [LanLocal("Copy ownership of the derived hull index")] bool[] sharedSolids;
        Frontier immediate, foot, review;
        Frontier Immediate => immediate ??= new Frontier(this,Math.Max(layers[0].weight.Length,layers[1].weight.Length));
        readonly int[] modeRevision = { 0, 0 };
        // Foot and wheel ground in blocks (see Pieces): which areas connect, and
        // the way round obstacles that steers a long search.
        Pieces[] layers;
        int spent;
        public int Revision { get; private set; }

        public Routes(FieldSize size=default) : this(size,null,null,out _) {}

        internal Routes(FieldSize size,Routes source,List<BridgeSpan> spans,out WallSpan[] copies,Battlefield field=null)
        {
            Size=size;
            Walkers=new RoadGrid(size);
            Width=size.Width;
            Height=size.Height;
            Across=Width/Side;
            Down=Height/Side;
            Blocks=Across*Down;
            // Cardinal edges, then the four corners in Diagonals order (east pair first).
            neighbour=new[] { 1, Across, -1, -Across, 1+Across, 1-Across, -1+Across, -1-Across };
            int count=Width*Height;
            blocked=new byte[count];
            fixedMask=new byte[count];
            road=new byte[count/8];
            this.field=field;
            terrain=source?.terrain ?? new Laws.Ground[count];
            roadCells=new byte[Blocks];
            checkPassage=new bool[Blocks];
            bridgeBlocks=new bool[Blocks];
            narrow=new ulong[Blocks];
            narrowReady=new bool[Blocks];
            walls=new List<WallSpan>[Blocks];
            solids=new List<Solid>[Blocks];
            layers=new[] { new Pieces(this,GridMask(Travel.Foot),source?.layers[0]), new Pieces(this,(int)Travel.Wheel,source?.layers[1]) };
            copies=null;
            if (source==null)
            {
                scenery=new byte[count];
                return;
            }

            // Before delivery lanes are reserved. Keep the original road distances when the live grid replaces its table.
            toRoad=source.toRoad;
            source.road.CopyTo(road,0);
            source.roadCells.CopyTo(roadCells,0);
            source.blocked.CopyTo(blocked,0);
            source.fixedMask.CopyTo(fixedMask,0);
            source.checkPassage.CopyTo(checkPassage,0);
            source.bridgeBlocks.CopyTo(bridgeBlocks,0);
            source.modeRevision.CopyTo(modeRevision,0);
            Revision=source.Revision;
            overlaps=new(source.overlaps);
            scenery=(byte[])source.scenery.Clone();
            crowdedCells=new(source.crowdedCells);
            source.sharedSolids??=new bool[Blocks];
            sharedSolids=new bool[Blocks];
            foreach (var pair in source.crossings) crossings.Add(pair.Key,spans[pair.Value.Id]);

            // An extended wall changes its end in every block that contains it, on this map alone.
            nextWall=source.nextWall;
            copies=new WallSpan[nextWall];
            for (int i=0;i<Blocks;i++)
            {
                solids[i]=source.solids[i];
                sharedSolids[i]=source.sharedSolids[i]=solids[i]!=null;
                if (source.walls[i] is not {} lines) continue;
                var list=walls[i]=new(lines.Count);
                foreach (var w in lines)
                    list.Add(copies[w.Id]??=new WallSpan(w.Id,w.a,w.b,w.Height,w.Thickness,w.Material,w.Growth));
            }
        }
        // Count cells and guide pieces, never elapsed time, so peers resume the same orders.
        public const int Budget = 16_384;
        public bool Spare => spent < Budget;
        internal void Charge(int work) => spent+=work;
        internal bool DetourSpare => Spare;
        // One in-flight search, not a map-sized heap per walker. Previews and
        // vehicles can use the immediate frontier while this one is suspended.
        internal const int FootBudget = Budget/4;
        internal int WalkSlice => FootBudget;
        bool crowded;
        internal int FootSpent { get; private set; }
        // A review can take many ticks. Keep its frontier while a new order goes first.
        readonly Queue<(Person walker,int request,Battlefield map,int? supplyTicket)> waiting = new(), moving = new();
        // A review traces through reported fire. At the measured cost of those rays
        // one walk slice took over 15 ms, so leave three quarters for new orders.
        const int ReviewSlice=FootBudget/4;
        // While somebody's long walk is being looked for, a new order with a short one still sets off at once: a few cells
        // for him, and only so many in a tick for everybody who asks.
        const int QuickWalk=FootBudget/4, QuickWalks=FootBudget/2;
        [LanLocal("Reset every tick")] int quickSpent;
        // Warm search buffers on the live field. A reachability-only map needs none.
        internal void PrepareFoot()
        {
            _=Immediate;
            foot ??= new Frontier(this,layers[0].weight.Length);
            _=Turns;
        }

        public void NewTick(int tick=0,int participants=0)
        {
            Settle();
            // Crowds affect the long-drive heuristic, not the time a walker waits.
            crowded=participants>=128;
            spent = FootSpent = quickSpent = 0;
            now = tick;
            Landings.Clear();
            Largest = default;
            Resume(waiting,foot,WalkSlice);
            Resume(moving,review,ReviewSlice);

            void Resume(Queue<(Person walker,int request,Battlefield map,int? supplyTicket)> queue,Frontier work,int slice)
            {
                while (queue.Count!=0 && FootSpent<slice)
                {
                    var (walker,request,map,supplyTicket)=queue.Peek();
                    bool done=supplyTicket is int ticket ? walker.ReviewSupply(map,ticket,request) : walker.ResumeFoot(map,request,tick);
                    if (!done) break;
                    queue.Dequeue();
                    work.Bend=null;
                    work.Paused=false;
                }
            }
        }
        internal void QueueState(ref Skirmish.LanHash hash)
        {
            Record(ref hash,waiting,foot);
            Record(ref hash,moving,review);

            static void Record(ref Skirmish.LanHash h,Queue<(Person walker,int request,Battlefield map,int? supplyTicket)> queue,Frontier work)
            {
                h.Add(queue.Count);
                foreach (var item in queue) { h.Add(item.walker.Key); h.Add(item.request); h.Add(item.supplyTicket ?? -1); }
                if (queue.Count==0) return;
                if (work.Bend is { } bend)
                {
                    h.Add(bend.Revision); h.Exact(bend.Start); h.Add(bend.Spacing); h.Add(bend.Pass);
                    h.Add(bend.Bends.Count); foreach (bool active in bend.Bends) h.Add(active);
                    h.Add(bend.Stop.HasValue);
                    if (bend.Stop is { } stop) { h.Exact(stop.at); h.Exact(stop.heading); }
                    h.Add(bend.Wide.Count); foreach (var at in bend.Wide) h.Exact(at);
                    h.Add(bend.Line.Count); foreach (var at in bend.Line) h.Exact(at);
                }
                h.Add(work.Paused);
                if (!work.Paused) return;
                h.Add(work.Revision); h.Exact(work.Start); h.Exact(work.End); h.Add(work.Guided);
                h.Add(work.Cells.Open); h.Add(work.GuideOpen);
            }
        }
        // The search that expanded most cells this tick, for the load check's spike report.
        internal (int cells, Vector2 from, Vector2 to, Travel mode, bool found, bool around, int cost, int estimate) Largest;
        int lastCost, lastEstimate;
        // Tank traps invalidate wheel routes only. Both vehicles and infantry
        // cross trenches anywhere along the cut, so neither route changes.
        public int RevisionOf(Travel mode) => mode == Travel.Foot ? modeRevision[0] : mode == Travel.Wheel ? modeRevision[1] : 0;
        // Searches run and grid cells expanded, for the benchmark's cost report.
        public int Searches { get; private set; }
        public int Failures { get; private set; }
        public long Expanded { get; private set; }

        static int Octile(int a, int b) => a>b ? 10*a+4*b : 10*b+4*a;

        int Cell(Vector2 p) => Mathf.Clamp((int)p.y, 0, Height - 1) * Width
                                   + Mathf.Clamp((int)p.x, 0, Width - 1);
        Vector2 Center(int cell) => new Vector2(cell % Width + .5f, cell / Width + .5f);

        // A walker samples 2 m ahead and 1.65 m perpendicular to that leg.
        // Flag every block from which a probe could touch the changed cell.
        // Clearing scenery can leave an extra flag, never a missed obstacle.
        void MarkPassage(int x,int y)
        {
            int left=Mathf.Max(0,x-PassageReach)/Side, right=Mathf.Min(Width-1,x+PassageReach)/Side;
            int top=Mathf.Min(Height-1,y+PassageReach)/Side;
            for (int j=Mathf.Max(0,y-PassageReach)/Side;j<=top;j++)
            for (int i=left;i<=right;i++) checkPassage[j*Across+i]=true;
        }

        // Eight one-byte cells per row. Only a clear block needs the combined flags.
        const ulong Lanes=0x0101010101010101UL;
        bool ClearBlock(int first,int mask,out ulong flags)
        {
            ulong reject=Lanes*(uint)mask;
            flags=0;
            for (int i=first;i<first+Side*Width;i+=Width)
            {
                flags|=BinaryPrimitives.ReadUInt64LittleEndian(blocked.AsSpan(i));
                if ((flags&reject)!=0) return false;
            }
            return true;
        }

        // Wheel centres already have wall clearance baked in. Fewer than four
        // metres between centres leaves no space for two passing vehicles.
        readonly ulong[] narrow;
        readonly bool[] narrowReady;
        const int PinchReach=5;
        internal bool SingleTrack(Vector2 p)
        {
            if (!Size.Inside(p)) return false;
            int px=(int)p.x, py=(int)p.y, block=BlockOf(px,py);
            if (!narrowReady[block])
            {
                int x0=px/Side*Side, y0=py/Side*Side;
                // Every row and column of a clear block is wider than a pinch.
                if (ClearBlock(y0*Width+x0,(int)Travel.Wheel,out _))
                {
                    Debug.Assert(SpanWidth(py*Width+px,1,px,Width)>PinchReach &&
                        SpanWidth(py*Width+px,Width,py,Height)>PinchReach);
                    narrow[block]=0;
                    narrowReady[block]=true;
                    return false;
                }
                ulong mask=0;
                for (int y=0;y<Side;y++)
                for (int x=0;x<Side;x++)
                {
                    int at=(y+y0)*Width+x+x0;
                    if ((blocked[at]&(int)Travel.Wheel)!=0) continue;
                    // In a diagonal cut five cells on each grid axis leave
                    // only 3.54 m across the lane.
                    int east=SpanWidth(at,1,x+x0,Width);
                    if (east>4)
                    {
                        int north=SpanWidth(at,Width,y+y0,Height);
                        if (north>4 && (east!=5 || north!=5)) continue;
                    }
                    mask|=1UL<<(y*Side+x);
                }
                narrow[block]=mask;
                narrowReady[block]=true;
            }
            return (narrow[block] & (1UL<<(py%Side*Side+px%Side)))!=0;
        }

        int SpanWidth(int cell,int stride,int coordinate,int length)
        {
            int width=1;
            for (int i=1;i<=coordinate && (blocked[cell-i*stride]&(int)Travel.Wheel)==0;i++)
                if (++width>PinchReach) return width;
            for (int i=1;i<length-coordinate && (blocked[cell+i*stride]&(int)Travel.Wheel)==0;i++)
                if (++width>PinchReach) return width;
            return width;
        }

        // Each step is at most one metre. Include the two side cells when
        // the centre line passes precisely through a corner.
        internal bool CrossesPinch(Vector2 a,Vector2 b)
        {
            if (SingleTrack(b)) return true;
            if ((int)a.x==(int)b.x || (int)a.y==(int)b.y) return false;
            double dx=Math.Abs((double)b.x-a.x),dy=Math.Abs((double)b.y-a.y);
            double x=(b.x>a.x ? (int)b.x-a.x : a.x-(int)a.x)*dy;
            double y=(b.y>a.y ? (int)b.y-a.y : a.y-(int)a.y)*dx;
            return x<=y && SingleTrack(new Vector2(b.x,a.y)) || y<=x && SingleTrack(new Vector2(a.x,b.y));
        }

        internal bool ClearStrideArea(Vector2 at) => temporary.Count==0 && Size.Inside(at,PassageReach) &&
            !checkPassage[(int)at.y/Side*Across+(int)at.x/Side];

        bool UnmarkedPassage(int x,int y,int ex,int ey)
        {
            // Around reserves cells without marking the permanent passage grid.
            if (temporary.Count!=0) return false;
            int span=Math.Max(Math.Abs(ex-x),Math.Abs(ey-y));
            // MarkPassage includes every cell within a stride, even across a block edge.
            if (span<Side) return span<=PassageReach && !checkPassage[BlockOf(x,y)];
            int left=Math.Min(x,ex)/Side, right=Math.Max(x,ex)/Side;
            int bottom=Math.Min(y,ey)/Side, top=Math.Max(y,ey)/Side;
            // The box includes both sides of every corner. Walk long diagonals directly.
            if ((right-left+1)*(top-bottom+1)>=span) return false;
            for (int j=bottom;j<=top;j++)
            for (int i=left;i<=right;i++)
                if (checkPassage[j*Across+i]) return false;
            return true;
        }

        internal WallSpan Wall(Vector2 a,Vector2 b,float height=0,float thickness=0,CoverMaterial material=CoverMaterial.None,
            bool extend=false,bool growth=false)
        {
            Settle(changed:true);
            // Construction extends the same wall a little each tick. Every block
            // along the line references the same span, including its new end.
            WallSpan span=null;
            if (extend && walls[BlockOf(Cell(a))] is { } prior)
                foreach (var w in prior)
                    if (w.b==a && w.Material==material && w.Growth==growth && w.Height==height && w.Thickness==thickness &&
                        Vector2.Dot((a-w.a).normalized,(b-a).normalized)>.999999f)
                    { span=w; span.b=b; break; }
            span??=new WallSpan(nextWall++,a,b,height,thickness,material,growth);
            // A cardinal edge can pass up to half a metre closer to a round
            // end than either centre. Diagonals require both side cells too.
            const float edge2=Clearance*Clearance+.25f;
            var low=Vector2.Min(a,b)-Vector2.one*WallReach;
            var high=Vector2.Max(a,b)+Vector2.one*WallReach;
            int lo=BlockOf(Cell(low)), hi=BlockOf(Cell(high));
            for (int y=lo/Across;y<=hi/Across;y++)
            for (int x=lo%Across;x<=hi%Across;x++)
            {
                int block=y*Across+x;
                bool added=false;
                int right=Math.Min((x+1)*Side-1,(int)high.x), top=Math.Min((y+1)*Side-1,(int)high.y);
                for (int j=Math.Max(y*Side,(int)low.y);j<=top;j++)
                for (int i=Math.Max(x*Side,(int)low.x);i<=right;i++)
                {
                    int cell=j*Width+i;
                    float d=Distance2(new Vector2(i+.5f,j+.5f),a,b);
                    if (d>WallReach*WallReach) continue;
                    if (!added)
                    {
                        var spans=walls[block] ??= new();
                        if (!extend || !spans.Contains(span)) spans.Add(span);
                        added=true;
                    }
                    byte flags=NearWall;
                    if ((blocked[cell]&NearWall)==0) MarkPassage(i,j);
                    if (d<=edge2)
                    {
                        flags|=WallCenter;
                        if (!growth) fixedMask[cell]|=WallCenter;
                        if ((blocked[cell]&WallCenter)==0) layers[0].Touch(cell);
                    }
                    blocked[cell]|=flags;
                }
            }
            ++modeRevision[0];
            ++Revision;
            return span;
        }

        static float Distance2(Vector2 p,Vector2 a,Vector2 b) => (p-Battlefield.NearestOnLine(p,a,b)).sqrMagnitude;

        // The trough of a new cut. Routes already driven stay as they are:
        // only the next plan weighs the crossing.
        internal void Trench(Vector2 a,Vector2 b)
        {
            const float trough=1.7f;
            int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x)-trough)), x1=Mathf.Min(Width-1,Mathf.CeilToInt(Mathf.Max(a.x,b.x)+trough));
            int y0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y)-trough)), y1=Mathf.Min(Height-1,Mathf.CeilToInt(Mathf.Max(a.y,b.y)+trough));
            bool added=false;
            for (int y=y0;y<=y1;y++)
            for (int x=x0;x<=x1;x++)
            {
                int cell=x+y*Width;
                if ((blocked[cell]&Ditch)!=0 || Distance2(Center(cell),a,b)>trough*trough) continue;
                fixedMask[cell]|=Ditch;
                blocked[cell]|=Ditch;
                added=true;
            }
            if (!added) return;
            Settle(changed:true);
            for (int i=0;i<yardLegs.Length;i++) yardLegs[i].revision=-1;
        }

        // Blast pits exclude a dismount, but leave the road and sight grids alone.
        internal int ImpactHash { get; private set; }
        internal void MarkImpact(Vector2 point)
        {
            float radius=BlastCharge.Grenade.Core;
            int low=Cell(point-Vector2.one*radius), high=Cell(point+Vector2.one*radius);
            for (int y=low/Width;y<=high/Width;++y)
            for (int x=low%Width;x<=high%Width;++x)
            {
                int cell=y*Width+x;
                if ((blocked[cell]&Crater)!=0 || (Center(cell)-point).sqrMagnitude>radius*radius) continue;
                ImpactHash=unchecked(ImpactHash*16777619 ^ (cell+1));
                fixedMask[cell]|=Crater;
                blocked[cell]|=Crater;
            }
        }

        internal bool BadLanding(Vector2 p) => !Size.Inside(p) || (blocked[Cell(p)]&(Crater|Ditch))!=0;
        internal readonly List<Vector2> Landings=new(32);

        internal bool HitsLanding(Vector2 center,Vector2 axis,Vector2 half)
        {
            foreach (var p in Landings)
                if (Gap(half,axis,Vector2.one*(Skirmish.BodyGap*.5f),axis,center-p)<=0) return true;
            return false;
        }

        internal bool InTrench(Vector2 p) => Size.Inside(p) && (blocked[Cell(p)]&Ditch)!=0;

        // Only crossings override the surveyed road and paving masks.
        internal void SurveyRoads(byte[] roads,byte[] paved)
        {
            for (int i=0;i<road.Length;i++) road[i]=(byte)((roads?[i] ?? 0)|(paved?[i] ?? 0));
            foreach (int cell in crossings.Keys)
            {
                int bit=1<<(cell&7);
                if (field.Surfaced(Center(cell))) road[cell>>3]|=(byte)bit;
                else road[cell>>3]&=(byte)~bit;
            }
            // Slope and soil of every metre, now and not when the first driver asks: a road across the map read some
            // thousand of them in the picture in which the order arrived.
#if UNITY_WEBGL && !UNITY_EDITOR
            for (int y=0;y<Height;y++) SurveyRow(y);
#else
            System.Threading.Tasks.Parallel.For(0,Height,SurveyRow);
#endif
            void SurveyRow(int y)
            {
                for (int x=0;x<Width;x++) terrain[y*Width+x]=field.Grade(x,y);
            }
            // Every byte covers eight adjacent cells within the same block.
            for (int i=0;i<road.Length;i++)
            {
                int bits=road[i];
                if (bits==0) continue;
                ref byte count=ref roadCells[BlockOf(i*8)];
                while (bits!=0) { count++; bits&=bits-1; }
            }
        }

        // Not even a bridge that falls changes the surveyed grade.
        internal ref Laws.Ground GroundAt(int cell) => ref terrain[cell];

        internal void Survey(int x,int y,Laws.Ground ground)
        {
            GroundAt(y*Width+x)=ground;
            Reprice();
        }

        internal float FootGrade(Vector2 at,Vector2 direction,bool walking=true)
        {
            int cell=Cell(at);
            return GroundAt(cell).Walk(direction,Road(cell),walking);
        }

        // Delivery bays trucks are on their way to. A claim lapses unless its
        // truck keeps renewing it, so a wreck or a cancelled order frees the
        // bay without anyone having to remember to.
        const int BayLease=200;
        readonly List<(object truck,Vector2 bay,int until,Strip area,Vector2? turn)> claims=new(16);
        readonly Dictionary<Vector2,Vector2> faceNormals=new(64);
        int now;
        internal int Tick => now;

        // Keep the authored face even for an outer slot whose lateral offset
        // exceeds the depth of a narrow building.
        internal void MarkFace(Vector2 bay,Vector2 normal) => faceNormals[bay]=normal;
        internal bool Face(Vector2 bay,out Vector2 normal) => faceNormals.TryGetValue(bay,out normal);

        internal bool TurnFor(Vector2 bay,out Vector2 turn)
        {
            foreach (var claim in claims)
                if (claim.bay==bay && claim.until>=now && claim.turn is Vector2 held)
                { turn=held; return true; }
            turn=default;
            return false;
        }

        internal void HoldBay(object truck,Vector2 bay,Strip? area=null,Vector2? turn=null)
        {
            for (int i=0;i<claims.Count;i++)
            {
                var old=claims[i];
                if (old.truck!=truck) continue;
                if (!area.HasValue && old.bay==bay) { area=old.area; turn=old.turn; }
                claims[i]=(truck,bay,now+BayLease,area??default,turn);
                return;
            }
            claims.Add((truck,bay,now+BayLease,area??default,turn));
        }

        internal bool ApproachTaken(Strip area,object truck)
        {
            foreach (var claim in claims)
                if (claim.truck!=truck && claim.until>=now && claim.area.Half.x>0 &&
                    area.Touches(claim.area)) return true;
            return false;
        }

        internal bool WaitApron(object owner,RoadUser driver,Vector2 from,Vector2 site,out Vector2 stop,
            Skirmish game=null,Section assigned=null)
        {
            float radius=WreckSize(Role.Hauler).magnitude;
            var outward=(from-site).normalized;
            if (outward==Vector2.zero) outward=Vector2.right;
            for (int i=0;i<9;++i)
            {
                // A clear pickup is already a good place to wait. A driver
                // displaced near a busy delivery face must clear the approach.
                stop=i==0 ? from : site+outward*34+Vector2.Perpendicular(outward)*
                    ((i%2==0 ? -1 : 1)*((i+1)/2)*10);
                if ((stop-site).sqrMagnitude<26*26 || !Free(stop,Travel.Wheel) || SingleTrack(stop) ||
                    InTrench(stop) || BayTaken(stop,owner,driver)) continue;
                var area=new Strip(stop,stop,radius,radius);
                if (ApproachTaken(area,owner)) continue;
                bool taken=false;
                foreach (var other in Traffic)
                    if (other!=driver && area.Touches(other.At,other.Facing,other.Half))
                    { taken=true; break; }
                foreach (var street in Streets)
                    if (street!=driver && street.StreetBlocks(stop,area.Axis,area.Half)) { taken=true; break; }
                if (taken || game!=null && !game.ApronClear(assigned,area) ||
                    stop!=from && !Reachable(from,stop,Travel.Wheel)) continue;
                HoldBay(owner,stop,area);
                return true;
            }
            stop=default;
            return false;
        }

        internal void LeaveBay(object truck)
        {
            for (int i=claims.Count-1;i>=0;--i)
                if (claims[i].truck==truck) claims.RemoveAt(i);
        }

        // Promised to another truck, or a vehicle is parked in it.
        internal bool BayTaken(Vector2 bay,object truck,RoadUser driver=null)
        {
            for (int i=claims.Count-1;i>=0;--i)
            {
                if (claims[i].until<now) { claims.RemoveAt(i); continue; }
                var claim=claims[i];
                if (claim.truck!=truck && ((claim.bay-bay).sqrMagnitude<7*7 ||
                    claim.area.Half.x>0 && claim.area.Touches(bay,Vector2.right,Vector2.zero))) return true;
            }
            foreach (var user in Traffic)
                if (user!=driver && !user.Moving &&
                    (user.At-bay).sqrMagnitude<(user.Wreck ? 9*9 : 7*7)) return true;
            return false;
        }

        // Take one stretch down and judge the ground around it by the walls still standing.
        internal void OpenWall(WallSpan span) => OpenWall(span.a,span.b,span);
        internal void OpenWall(Vector2 a,Vector2 b,WallSpan span=null,bool growth=false)
        {
            Settle(changed:true);
            const float edge2=Clearance*Clearance+.25f;
            int lo=BlockOf(Cell(Vector2.Min(a,b)-Vector2.one*2));
            int hi=BlockOf(Cell(Vector2.Max(a,b)+Vector2.one*2));
            for (int y=lo/Across;y<=hi/Across;y++)
            for (int x=lo%Across;x<=hi%Across;x++)
            {
                var spans=walls[y*Across+x];
                if (spans==null || (span!=null ? !spans.Remove(span) :
                    spans.RemoveAll(w=>w.Growth==growth && Distance2(w.a,a,b)<1e-5f && Distance2(w.b,a,b)<1e-5f)==0)) continue;
                for (int j=y*Side;j<(y+1)*Side;j++)
                for (int i=x*Side;i<(x+1)*Side;i++)
                {
                    int cell=j*Width+i;
                    byte old=(byte)(blocked[cell]&(NearWall|WallCenter));
                    if (old==0) continue;
                    byte flags=0,permanent=0;
                    foreach (var wall in spans)
                    {
                        float d=Distance2(Center(cell),wall.a,wall.b);
                        if (d<=WallReach*WallReach) flags|=NearWall;
                        if (d>edge2) continue;
                        flags|=WallCenter;
                        if (!wall.Growth) permanent=WallCenter;
                    }
                    // A fence and a permanent wall can close the very same cell.
                    fixedMask[cell]=(byte)(fixedMask[cell]&~WallCenter|permanent);
                    if (old==flags) continue;
                    blocked[cell]=(byte)(blocked[cell]&~(NearWall|WallCenter)|flags);
                    MarkPassage(i,j);
                    if (((old^flags)&WallCenter)!=0) layers[0].Touch(cell);
                }
            }
            ++Revision;
            ++modeRevision[0];
        }

        internal bool ByWall(Vector2 p) => Size.Inside(p) && (blocked[Cell(p)]&NearWall)!=0;

        // A metre-grid sample near a wall represents a place alongside it.
        // Project onto a single row, including when the sample is in the wall.
        internal Vector2 WallSlot(Vector2 p,Vector2 from)
        {
            if (!ByWall(p)) return p;
            var slot=p;
            float best=1.35f*1.35f;
            foreach (var wall in walls[BlockOf(Cell(p))])
            {
                var foot=Battlefield.NearestOnLine(p,wall.a,wall.b);
                var axis=wall.b-wall.a;
                float d=(p-foot).sqrMagnitude;
                if (d>=best || foot==wall.a || foot==wall.b) continue;
                var normal=Vector2.Perpendicular(axis).normalized;
                float side=Vector2.Dot((d<.0001f ? from : p)-foot,normal);
                slot=foot+normal*(Mathf.Sign(side)*.95f);
                best=d;
            }
            return slot;
        }

        public bool Free(Vector2 p, Travel mode) => Size.Inside(p) && FreeInside(p,mode);

        // Callers probing several points can check the whole footprint once.
        internal bool FreeInside(Vector2 p,Travel mode)
        {
            int x=(int)p.x, y=(int)p.y;
            int mask=blocked[y*Width+x];
            if ((mask&(int)mode)!=0) return false;
            if (mode==Travel.Foot && (mask&NearWall)!=0)
                foreach (var wall in walls[BlockOf(x,y)])
                    if (Distance2(p,wall.a,wall.b)<Clearance*Clearance) return false;
            return true;
        }

        // Test the whole stride once per touched block, including both caps.
        // The closest points of two disjoint segments include an endpoint.
        bool ClearWalls(int cell,Vector2 a,Vector2 b,ref int last,ref WallSpan crossing)
        {
            int block=BlockOf(cell);
            if (block==last) return true;
            last=block;
            var normal=Vector2.Perpendicular(b-a);
            foreach (var wall in walls[block])
            {
                if (wall==crossing) continue;
                var across=Vector2.Perpendicular(wall.b-wall.a);
                if (Vector2.Dot(a-wall.a,across)*Vector2.Dot(b-wall.a,across)<0 &&
                    Vector2.Dot(wall.a-a,normal)*Vector2.Dot(wall.b-a,normal)<0 ||
                    Distance2(a,wall.a,wall.b)<Clearance*Clearance ||
                    Distance2(b,wall.a,wall.b)<Clearance*Clearance ||
                    Distance2(wall.a,a,b)<Clearance*Clearance ||
                    Distance2(wall.b,a,b)<Clearance*Clearance)
                { crossing=wall; return false; }
            }
            return true;
        }

        // Supercover grid traversal. A swept segment cannot skip a one-cell
        // obstacle or squeeze diagonally through a closed corner.
        public bool OpenSegment(Vector2 a, Vector2 b, Travel mode,bool avoidTrench=false,bool tracked=false)
        {
            WallSpan hit=null;
            return OpenSegment(a,b,mode,avoidTrench,ref hit,tracked) || mode==Travel.Wheel && Leaves(a,b,avoidTrench);
        }

        // The grid closes the cells beside a wall, and a hull can stand there. From such a cell a line is open as long as it
        // comes no nearer to anything solid than where it starts, until it reaches open ground.
        bool Leaves(Vector2 a,Vector2 b,bool avoidTrench)
        {
            const float piece=.5f;
            if (!Size.Inside(a) || !Size.Inside(b) || Free(a,Travel.Wheel)) return false;
            float room=WheelRoom*WheelRoom, length=(b-a).magnitude;
            if (solids[BlockOf(Cell(a))] is { } near)
                foreach (var solid in near) room=Mathf.Min(room,solid.Box.Away(a));
            avoidTrench&=!InTrench(a);
            var open=b;
            for (float at=piece;at<length && open==b;at+=piece)
            {
                var p=Vector2.Lerp(a,b,at/length);
                if (avoidTrench && InTrench(p)) return false;
                if (Free(p,Travel.Wheel)) open=p;
            }
            WallSpan hit=null;
            return Pinch(a,open,Mathf.Sqrt(room)-.05f)==null && (open==b || OpenSegment(open,b,Travel.Wheel,avoidTrench,ref hit));
        }

        bool OpenSegment(Vector2 a,Vector2 b,Travel mode,bool avoidTrench,ref WallSpan crossing,bool tracked=false,bool groundOnly=false)
        {
            var cells=groundOnly ? fixedMask : blocked;
            int mask=RouteMask(mode,tracked) | (avoidTrench && mode==Travel.Wheel ? Ditch : 0);
            if (!Size.Inside(a) || !Size.Inside(b)) return false;
            int x = (int)a.x, y = (int)a.y, ex = (int)b.x, ey = (int)b.y;
            int cell=x+y*Width, end=ex+ey*Width, last=-1;
            int near=mode==Travel.Foot ? NearWall : 0;
            if (((cells[cell]|cells[end])&mask)!=0 ||
                (cells[cell]&near)!=0 && !ClearWalls(cell,a,b,ref last,ref crossing)) return false;
            if (x == ex && y == ey) return true;
            // Both ends are clear. A wheel ray within one row or column
            // needs only the intervening cells, with no crossing arithmetic.
            if (mode==Travel.Wheel && (x==ex || y==ey))
            {
                int step=x==ex ? Width : 1;
                int stop=Math.Max(cell,end);
                for (int i=Math.Min(cell,end)+step;i<stop;i+=step)
                    if ((cells[i]&mask)!=0) return false;
                return true;
            }
            if (mode==Travel.Foot && UnmarkedPassage(x,y,ex,ey)) return true;
            int stepX = b.x >= a.x ? 1 : -1, stepY = b.y >= a.y ? 1 : -1;
            // Rounding each crossing to a float can split an exact corner
            // into two steps, skipping one of the two neighbouring cells.
            double dx = Math.Abs((double)b.x-a.x), dy = Math.Abs((double)b.y-a.y);
            double toX = (stepX > 0 ? x+1d-a.x : (double)a.x-x) * dy;
            double toY = (stepY > 0 ? y+1d-a.y : (double)a.y-y) * dx;
            int row=stepY*Width;
            while (x != ex && y != ey)
            {
                if (toX<toY) { x+=stepX; cell+=stepX; toX+=dy; }
                else if (toY<toX) { y+=stepY; cell+=row; toY+=dx; }
                else
                {
                    if (((cells[cell+stepX]|cells[cell+row])&mask)!=0) return false;
                    x+=stepX; y+=stepY; cell+=stepX+row;
                    toX+=dy; toY+=dx;
                }
                if ((cells[cell] & mask)!=0 ||
                    (cells[cell]&near)!=0 && !ClearWalls(cell,a,b,ref last,ref crossing)) return false;
            }
            // Once either axis arrives, only a straight run remains.
            int stride=x==ex ? row : stepX;
            while (cell!=end)
            {
                cell+=stride;
                if ((cells[cell] & mask)!=0 ||
                    (cells[cell]&near)!=0 && !ClearWalls(cell,a,b,ref last,ref crossing)) return false;
            }
            return true;
        }

        internal bool Buildable(Vector2 p) => Size.Inside(p) && (fixedMask[Cell(p)] & GridMask(Travel.Foot))==0 &&
            Crossing(p)==null;

        // A line that joins a wall ends inside the ground that wall closes.
        internal bool BuildableAtWall(Vector2 p,bool wire) => Size.Inside(p) && Crossing(p)==null &&
            (wire || (fixedMask[Cell(p)] & (int)Travel.Foot)==0);

        // Survey only, before either route layer has been built.
        internal void RiverBank(int start,int end,int row)
        {
            for (int x=start;x<end;x++)
            {
                int cell=row*Width+x;
                fixedMask[cell]|=(byte)Travel.Foot;
                blocked[cell]|=(byte)Travel.Foot;
                // Or a long straight walk takes the water for open ground.
                MarkPassage(x,row);
            }
        }

        // Reserve the banks for both spans. A missing deck uses the same counted
        // obstacles as removable scenery, so replacing it cannot open a second obstacle.
        internal void BridgeCell(int x,int y,BridgeSpan span,float across,bool cut)
        {
            int cell=y*Width+x;
            if (span.River!=null && crossings.ContainsKey(cell)) return;
            crossings.Add(cell,span);
            bridgeBlocks[BlockOf(cell)]=true;
            if (!cut) return;
            var point=Center(cell);
            if (across>span.HalfWidth-.8f) Block(point,0,Travel.Foot);
            else
            {
                span.Lanes.Add(point);
                if (!span.Open) Scenery(point,0,Travel.Foot,false);
            }
        }

        internal BridgeSpan Crossing(Vector2 p)
        {
            int x=(int)p.x,y=(int)p.y;
            if ((uint)x>=Width || (uint)y>=Height || !bridgeBlocks[BlockOf(x,y)] ||
                !crossings.TryGetValue(y*Width+x,out var span)) return null;
            // A metre cell can straddle two bearings. A wheel belongs to the span beneath
            // its actual contact, even when the cell centre belongs to the adjacent span.
            if (span.River==null || span.Contains(p,span.HalfWidth)) return span;
            var next=p+span.Axis*Mathf.Sign(span.Along(p));
            return crossings.TryGetValue(Cell(next),out var adjacent) && adjacent.River==span.River &&
                adjacent.Contains(p,adjacent.HalfWidth) ? adjacent : span;
        }

        BridgeSpan RuinedDeck(Vector2 at) =>
            Crossing(at) is { Ruined:true } span && span.Contains(at,span.HalfWidth) ? span : null;

        internal bool NeedsBank(Vector2 at) => RuinedDeck(at)!=null && !Free(at,Travel.Wheel);

        public void Block(Vector2 at, float radius, Travel modes,bool remove=false) =>
            Mark(new Strip(at,Vector2.right,Vector2.zero),radius,modes,0,remove);

        internal void Scenery(Vector2 at,float radius,Travel mode,bool remove) =>
            Mark(new Strip(at,Vector2.right,Vector2.zero),radius,mode,remove ? -1 : 1);

        // Put a solid thing on the field, or take it away again.
        internal void Stand(Strip box,bool remove=false)
        {
            Settle(changed:true);
            if (remove)
            {
                // A wall that was never finished is measured again from its new end. Clear what really stood there.
                var here=solids[BlockOf(Cell(box.Center))];
                int i=here==null ? -1 : Find(here,box,.01f);
                if (i<0) return;
                box=here[i].Box;
            }
            var solid=remove ? null : new Solid(box);
            var reach=box.Extent+Vector2.one*HullReach;
            int right=Mathf.Min(Across-1,(int)(box.Center.x+reach.x)/Side), top=Mathf.Min(Down-1,(int)(box.Center.y+reach.y)/Side);
            for (int y=Mathf.Max(0,(int)(box.Center.y-reach.y)/Side);y<=top;y++)
            for (int x=Mathf.Max(0,(int)(box.Center.x-reach.x)/Side);x<=right;x++)
            {
                int index=y*Across+x;
                ref var block=ref solids[index];
                if (sharedSolids!=null && sharedSolids[index])
                {
                    block=new(block);
                    sharedSolids[index]=false;
                }
                if (remove) block.RemoveAt(Find(block,box,0));
                else (block??=new(4)).Add(solid);
            }
            if (box.Kind==Strip.Obstacle.Goods) Mark(box,GoodsRoom,Travel.Foot,remove ? -1 : 1);
            Mark(box,WheelRoom,Travel.Wheel,remove ? -1 : 1);

            static int Find(List<Solid> list,in Strip box,float slack)
            {
                for (int i=0;i<list.Count;i++)
                    if (list[i].Box.Kind==box.Kind && (list[i].Box.Center-box.Center).sqrMagnitude<=slack*slack &&
                        (list[i].Box.Axis-box.Axis).sqrMagnitude<=slack*slack &&
                        (list[i].Box.Half-box.Half).sqrMagnitude<=slack*slack) return i;
                return -1;
            }
        }

        // Where a line comes closest to something solid, if that is nearer than wanted. Its two ends don't count.
        internal Vector2? Pinch(Vector2 from,Vector2 to,float room,float lead=0,float tail=0,bool tracked=false)
        {
            float length=Vector2.Distance(from,to);
            if (length<=lead+tail) return null;
            var way=length>0 ? (to-from)/length : default;
            float best=room*room;
            var center=(from+to)*.5f;
            Vector2? spot=null;
            int pieces=Mathf.Max(1,Mathf.CeilToInt(length*.25f)), last=-1;
            // Each block lists whatever stands within HullReach of it.
            for (int i=0;i<=pieces;i++)
            {
                int block=BlockOf(Cell(Vector2.Lerp(from,to,(float)i/pieces)));
                if (block==last) continue;
                last=block;
                if (solids[block] is not { } near) continue;
                foreach (var solid in near)
                {
                    ref readonly var box=ref solid.Box;
                    if (!box.Stops(tracked) || !box.Within(center,length*.5f+room)) continue;
                    var along=box.Axis*box.Half.x;
                    var across=Vector2.Perpendicular(box.Axis)*box.Half.y;
                    // The nearest point of a line to a box is an end of the line or beside a corner of the box.
                    Try(lead,box);
                    Try(length-tail,box);
                    Try(Vector2.Dot(box.Center+along+across-from,way),box);
                    Try(Vector2.Dot(box.Center+along-across-from,way),box);
                    Try(Vector2.Dot(box.Center-along+across-from,way),box);
                    Try(Vector2.Dot(box.Center-along-across-from,way),box);
                }
            }
            return spot;

            void Try(float at,in Strip box)
            {
                var p=from+way*Mathf.Clamp(at,lead,length-tail);
                float gap=box.Away(p);
                if (gap>=best) return;
                best=gap;
                spot=p;
            }
        }

        // The grid closes ground beside a wall that a hull still has room on. Whether one this wide can keep to a line.
        internal bool Fits(Vector2 from,Vector2 to,float half,bool tracked=false) =>
            OpenSegment(from,to,Travel.Wheel,tracked:tracked) || Size.Inside(from) && Size.Inside(to) && Pinch(from,to,half+.05f,tracked:tracked)==null;

        // The nearest place with this much room all round, or the middle of a gap that hasn't got it.
        internal Vector2 Clear(Vector2 at,float room,bool tracked=false)
        {
            for (int pass=0;pass<4;pass++)
            {
                if (solids[BlockOf(Cell(at))] is not { } near) break;
                Vector2 most=default, least=default;
                foreach (var solid in near)
                {
                    ref readonly var box=ref solid.Box;
                    if (!box.Stops(tracked) || !box.Within(at,room)) continue;
                    float gap=box.Away(at,out var normal);
                    if (gap>=room-.005f) continue;
                    normal*=room-gap;
                    most=Vector2.Max(most,normal);
                    least=Vector2.Min(least,normal);
                }
                if (most==Vector2.zero && least==Vector2.zero) break;
                // Pushed from both sides, he goes half the difference: that is the middle. All of it is the same place at the other wall.
                var push=most+least;
                if (most.x>0 && least.x<0) push.x*=.5f;
                if (most.y>0 && least.y<0) push.y*=.5f;
                at+=push;
            }
            return at;
        }

        // The grid fits a truck. Where a way brings this hull right beside something solid, it goes round by a point further off,
        // or through the middle.
        List<Vector2> eased=new(96);
        internal void Widen(Vector2 start,List<Vector2> path,float half,bool tracked=false)
        {
            if (path.Count==0 || Shaped(Step.Room,start,path,new Vector2(tracked ? 1 : 0,half))) return;
            float near=half+.15f, room=half+.6f;
            eased.Clear();
            var from=start;
            for (int i=0;i<path.Count;i++)
            {
                var to=path[i];
                if (i<path.Count-1)
                {
                    var better=Clear(to,room,tracked);
                    if (OpenSegment(from,better,Travel.Wheel,tracked:tracked) && OpenSegment(better,path[i+1],Travel.Wheel,tracked:tracked)) to=better;
                }
                Ease(from,to,i==0 ? 3 : .75f,0);
                eased.Add(to);
                from=to;
            }
            Take(path,eased);
            Learn(path);

            void Ease(Vector2 a,Vector2 b,float lead,int depth)
            {
                if (depth==6 || Pinch(a,b,near,lead,.75f,tracked) is not Vector2 spot) return;
                var via=Clear(spot,room,tracked);
                bool moved=(via-spot).sqrMagnitude>.01f && OpenSegment(a,via,Travel.Wheel,tracked:tracked) && OpenSegment(via,b,Travel.Wheel,tracked:tracked);
                if (!moved) via=spot;
                Ease(a,via,lead,depth+1);
                if (moved) eased.Add(via);
                Ease(via,b,.75f,depth+1);
            }
        }

        // Whether a hull this size, standing here, would be inside something solid.
        // On the way out, a wall the hull grazes already is in its way only where it would go in deeper.
        internal bool Hits(Vector2 at,Vector2 facing,Vector2 half,bool overRubble=false,bool tracked=false,(Vector2 at,Vector2 facing)? leaving=null)
        {
            if (solids[BlockOf(Cell(at))] is not { } near) return false;
            float radius=half.magnitude;
            foreach (var solid in near)
                if (solid.Box.Within(at,radius) && !(overRubble && solid.Box.Kind==Strip.Obstacle.Rubble) && solid.Box.Stops(tracked) &&
                    solid.Box.Gap(at,facing,half) is var gap && gap<=0 &&
                    (leaving is not { } own || gap<Mathf.Min(0,solid.Box.Gap(own.at,own.facing,half)))) return true;
            return false;
        }

        internal bool SweepsWall(Vector2 at,Vector2 facing,Vector2 to,Vector2 heading,Vector2 half,bool tracked=false) =>
            Hits(to,heading,half,tracked:tracked) || Swings(new Swing(at,facing,to,heading),half,tracked);

        // Whether a corner of the hull swings over something solid on the way.
        internal bool Swings(in Swing way,Vector2 half,bool tracked=false)
        {
            var middle=(way.At+way.To)*.5f;
            if (!way.Turns || solids[BlockOf(Cell(middle))] is not { } near) return false;
            float reach=half.magnitude+(way.To-way.At).magnitude*.5f;
            foreach (var solid in near)
                if (solid.Box.Within(middle,reach) && solid.Box.Stops(tracked))
                    for (int i=0;i<4;i++)
                        if (solid.Box.Corner(i) is var corner && (corner-middle).sqrMagnitude<reach*reach && way.Past(corner,half)<0) return true;
            return false;
        }

        // Room for a hull to come right round.
        internal bool Open(Vector2 at,float radius)
        {
            if (solids[BlockOf(Cell(at))] is { } near)
                foreach (var solid in near)
                    if (solid.Box.Away(at)<radius*radius) return false;
            return true;
        }

        // Whether a hull has room here, whichever way it points.
        internal bool HasRoom(Vector2 at,Vector2 half)
        {
            half+=Vector2.one*.1f;
            for (int i=0;i<8;i++) if (!Hits(at,Around(i),half)) return true;
            return false;
        }

        // Follows a way from three turning circles before its end to where the end is the next point he steers for.
        static void LastBend(in AxleLayout axles,ref Vector2 at,ref Vector2 facing,List<Vector2> path)
        {
            float sight=Mathf.Max(axles.Radius,3.6f), back=3*sight;
            var start=at;
            int last=path.Count-1, next=last;
            at=path[last];
            while (true)
            {
                var before=next>0 ? path[next-1] : start;
                float leg=(before-at).magnitude;
                at=Vector2.MoveTowards(at,before,back);
                back-=leg;
                if (back<=0 || next==0) break;
                next--;
            }
            for (int metre=0;metre<96;metre++)
            {
                while (next<last && (path[next]-at).sqrMagnitude<sight*sight) next++;
                // Nobody comes from so far away on the bearing he starts on.
                if (metre==0 && back<=0) facing=(path[next]-at).normalized;
                if (next==last) return;
                at=WheelSteer.Toward(axles,at,facing,path[next],1,out facing);
            }
        }

        // From there to a place at the end of it. Where that takes more than one stroke he comes straight at it. No bearing if a
        // hull given with it touches something solid on its last length.
        static Vector2 RollIn(in AxleLayout axles,Vector2 from,Vector2 facing,Vector2 end,Routes nav=null,Vector2 half=default)
        {
            var at=from;
            var heading=facing;
            for (int metre=0;metre<64 && (end-at).sqrMagnitude>=.0025f && Vector2.Dot(end-at,heading)>0;metre++)
            {
                at=WheelSteer.Toward(axles,at,heading,end,1,out heading);
                if (nav!=null && (at-end).sqrMagnitude<4*half.x*half.x && nav.Hits(at,heading,half)) return default;
            }
            if ((at-end).sqrMagnitude<.0025f) return heading;
            var way=end-from;
            return way.sqrMagnitude>1 ? way.normalized : facing;
        }

        internal List<Structure> Houses=new();
        // Knows where everybody was sent.
        internal Skirmish Game;
        // On a doorstep, or in the way of somebody who asked to be let past.
        internal bool AtDoor(Vector2 at,Vector2 facing,Vector2 half,IPasser passer=null)
        {
            foreach (var house in Houses)
                if ((house.Door-at).sqrMagnitude<144 && !house.Collapsed && house.Threshold.Touches(at,facing,half)) return true;
            return passer!=null && passer.Meets(at,facing,half);
        }

        // Whether a hull would stand in the way of somebody who needs that much room on either side of him.
        internal static bool InWay(Vector2 at,List<Vector2> path,int next,float room,float reach,Vector2 hull,Vector2 facing,Vector2 half)
        {
            var from=at;
            for (int i=next;i<path.Count && (from-at).sqrMagnitude<reach*reach;from=path[i++])
                if (new Strip(from,path[i],room).Touches(hull,facing,half)) return true;
            return false;
        }

        // Where a hull at the end of this way stands clear of walls, doors and wrecks, as it comes in and in the bearing it is
        // to take there: the end itself, or the nearest place to the one asked for with an open way and nobody parked. Where
        // all of those are taken, whoever stands there may have left by the time he comes. Also how he stands there when he comes in.
        // The place counts before the bearing: for room to turn he goes on by half his length at most, and otherwise stays as he came.
        // For a driver whose road ends here: only what is nearer than he is by half his length, in view and with room on the way.
        // Where he stands if there is nothing.
        internal Vector2 Fit(Vector2 half,AxleLayout axles,Vector2 start,Vector2 facing,List<Vector2> path,Vector2 asked,Vector2 bearing,
            out Vector2 arrival,float near=0,IPasser passer=null,Section unit=null,RoadUser inView=null)
        {
            arrival=facing;
            int last=path.Count-1;
            if (last<0) return start;
            var end=path[last];
            var before=last>0 ? path[last-1] : start;
            var hull=half;
            var bend=start;
            LastBend(axles,ref bend,ref facing,path);
            half+=Vector2.one*.1f;
            Vector2 comes=default;
            bool turns=false;
            if (inView==null && Stands(end,false,unit) && turns) { arrival=comes; return end; }
            // On the side he comes from first, so that he crosses no lane without need.
            int side=0;
            for (int k=1;k<16;k++) if (Vector2.Dot(Around(k),before-asked)>Vector2.Dot(Around(side),before-asked)) side=k;
            float left=(start-asked).magnitude-hull.x;
            for (int taken=1;taken>=(inView==null ? 0 : 1);taken--)
            {
                Vector2? place=null;
                float reach=inView!=null ? left : taken>0 && unit!=null && near==0 ? 24 : 8;
                for (float ring=near;ring<=reach;ring+=.5f)
                    for (int k=0;k<(ring==0 ? 1 : 16);k++)
                    {
                        var at=asked+Around(side+Production.Spread(k))*ring;
                        if (Free(at,Travel.Wheel) && OpenSegment(before,at,Travel.Wheel) &&
                            Pinch(before,at,half.y,.75f,.75f)==null && Stands(at,taken>0,taken>0 ? unit : null))
                        {
                            path[last]=at;
                            if (inView!=null && !Turns.Drives(this,inView,start,path)) continue;
                            if (turns) { arrival=comes; return at; }
                            if (place!=null) continue;
                            (place,arrival,reach)=(at,comes,Mathf.Min(reach,ring+hull.x));
                        }
                    }
                if (place!=null) return path[last]=place.Value;
            }
            if (inView!=null) return start;
            arrival=RollIn(axles,bend,facing,end);
            return end;

            bool Stands(Vector2 at,bool others,Section unit)
            {
                comes=RollIn(axles,bend,facing,at,this,hull);
                turns=bearing==default;
                if (comes==default || !Room(comes)) return false;
                if (turns) return true;
                // Tracks come round on the spot, and need the room for all of it.
                float round=axles.Wheelbase==0 ? BattleMath.SignedAngle(comes,bearing) : 0;
                for (float turned=15;turned<Mathf.Abs(round);turned+=15)
                    if (!Room(Person.Rotate(comes,Mathf.Sign(round)*turned))) return true;
                turns=Room(bearing);
                return true;

                bool Room(Vector2 heading) => ParkingRoom(at,heading,half,start,others) && !AtDoor(at,heading,half,passer) &&
                    (unit==null || Game?.Taken(unit,new Strip(at,heading,half))!=true);
            }
        }

        internal static Vector2 Around(int sixteenth) => new(BattleMath.Cos(sixteenth*Mathf.PI/8),BattleMath.Sin(sixteenth*Mathf.PI/8));

        // Ground was built over with this hull on it. The nearest place where it fits as it stands.
        internal bool OutFrom(Vector2 at,Vector2 facing,Vector2 half,out Vector2 free)
        {
            free=at;
            if (!Hits(at,facing,half)) return false;
            for (float ring=.25f;ring<=8;ring+=.25f)
                for (int k=0;k<16;k++)
                {
                    free=at+Around(k)*ring;
                    if (Free(free,Travel.Wheel) && ParkingRoom(free,facing,half+Vector2.one*.05f,at,true)) return true;
                }
            return false;
        }

        // A hull between solid things gets away if it can roll its own length, on or back. Tracks may come round on the spot first.
        internal bool RollsOut(Vector2 at,Vector2 facing,Vector2 half,bool turns)
        {
            if (RollsOut(at,facing,half)) return true;
            for (int side=-1;turns && side<2;side+=2)
                for (int turn=10;turn<90 && Person.Rotate(facing,side*turn) is var heading && !Hits(at,heading,half);turn+=10)
                    if (RollsOut(at,heading,half)) return true;
            return false;
        }

        bool RollsOut(Vector2 at,Vector2 facing,Vector2 half)
        {
            bool on=true, back=true;
            for (float roll=0;roll<=2*half.x && (on || back);roll+=.5f)
            {
                on=on && !Hits(at+facing*roll,facing,half);
                back=back && !Hits(at-facing*roll,facing,half);
            }
            return on || back;
        }

        internal bool ParkingRoom(Vector2 at,Vector2 heading,Vector2 half,Vector2 own,bool others)
        {
            return Size.Inside(at) && !Hits(at,heading,half) && HullRoom(at,heading,half,own,others);
        }

        // Room beside the hulls that stand there. On the way out from between them, one that stood closer already may stay as close.
        internal bool HullRoom(Vector2 at,Vector2 heading,Vector2 half,Vector2 own,bool others,bool leaving=false)
        {
            foreach (var other in Traffic)
                if ((other.Immobile || others && other.Parked) && other.At!=own &&
                    Near(other,at,.25f) && (!leaving || !Near(other,own,.25f) || Near(other,at,0))) return false;
            return true;

            bool Near(RoadUser other,Vector2 place,float gap) =>
                Overlap(half+Vector2.one*gap,place,heading,other.Half,other.At,other.Facing);
        }

        // How far a hull rolls on, or back if that is nearer, to stand clear of the door it blocks. Zero if it can't.
        // One still on his way there can stop anywhere before it.
        internal float LeaveDoor(Vector2 half,Vector2 at,Vector2 facing,bool coming,IPasser passer=null)
        {
            bool on=true, back=true;
            for (float roll=.5f;roll<=10 && (on || back);roll+=.5f)
            {
                if (on && Free(roll,ref on)) return roll;
                if (back && Free(-roll,ref back)) return -roll;
                back|=coming;
            }
            return 0;

            bool Free(float roll,ref bool way)
            {
                var to=at+facing*roll;
                way=ParkingRoom(to,facing,half,at,true);
                return way && !AtDoor(to,facing,half+Vector2.one*.25f,passer);
            }
        }

        // A hull keeps off solid things. Where its next step would take it into one it goes by instead: a little to the side under
        // way, whichever way is free on the spot. One that already leans on something may still move, as long as it gets no deeper.
        // Between two walls as far apart as it is wide it brushes along both.
        readonly List<(Strip box,RoadUser user)> around=new(32);
        internal bool KeepOff(RoadUser driver,Vector2 from,Vector2 facing,ref Vector2 to,Vector2 heading,out RoadUser body)
        {
            var half=driver.Half;
            float radius=half.magnitude, travel=(to-from).magnitude;
            body=null;
            if (!Size.Inside(to)) return false;
            around.Clear();
            if (solids[BlockOf(Cell(to))] is { } near)
                foreach (var solid in near)
                    if (solid.Box.Within(to,radius+.2f) && solid.Box.Stops(driver.Tracked)) around.Add((solid.Box,null));
            foreach (var other in Traffic)
            {
                if (other==driver || other.Wreck) continue;
                var box=new Strip(other.Here,other.Pointing,other.Half+Vector2.one*.05f);
                if (box.Within(to,radius+.2f)) around.Add((box,other));
            }
            // The way he came is known to fit him. In a straight line from mark to mark he only comes a little closer to things.
            float give=driver.Returning ? .05f : .03f;
            if (around.Count==0 || driver.Returning && Rests(to,out body)) return true;
            var side=Vector2.Perpendicular(heading);
            var start=to;
            float aside=travel>.001f ? .01f+.3f*travel : .05f;
            if (driver.Tracked) aside=Mathf.Max(aside,.05f);
            for (int pass=0;pass<3;pass++)
            {
                Vector2 most=default, least=default;
                foreach (var (box,user) in around)
                {
                    var off=to-box.Center;
                    float gap=Gap(box.Half,box.Axis,half,heading,off,out var normal);
                    if (gap>=0) continue;
                    if (Vector2.Dot(normal,off)<0) normal=-normal;
                    if (travel>.001f)
                    {
                        float lean=Vector2.Dot(normal,side);
                        if (Mathf.Abs(lean)<.5f)
                        {
                            // Square on, it stops.
                            if (gap>=-.002f || gap>=Before(box)) continue;
                            body=user;
                            return false;
                        }
                        normal=side/lean;
                    }
                    normal*=.001f-gap;
                    most=Vector2.Max(most,normal);
                    least=Vector2.Min(least,normal);
                }
                if (most==Vector2.zero && least==Vector2.zero) break;
                to=start+Vector2.ClampMagnitude(to+most+least-start,aside);
            }
            // Nor over the edge of the map, where no road begins.
            if (Size.Inside(to) && Rests(to,out body)) return true;
            to=start;
            return Rests(to,out body);

            bool Rests(Vector2 at,out RoadUser against)
            {
                against=null;
                foreach (var (box,user) in around)
                {
                    float gap=Gap(box.Half,box.Axis,half,heading,at-box.Center);
                    if (gap>=-give || gap>=Before(box)) continue;
                    against=user;
                    return false;
                }
                return true;
            }
            float Before(in Strip box) => Gap(box.Half,box.Axis,half,facing,from-box.Center);
        }

        void Claim(int cell,Travel mode,bool remove)
        {
            int key=cell*2+(mode==Travel.Foot ? 0 : 1);
            if (remove)
            {
                if (!overlaps.TryGetValue(key,out int extra)) fixedMask[cell]&=(byte)~mode;
                else if (extra==1) overlaps.Remove(key);
                else overlaps[key]=extra-1;
            }
            else if ((fixedMask[cell]&(byte)mode)==0) fixedMask[cell]|=(byte)mode;
            else
            {
                overlaps.TryGetValue(key,out int extra);
                overlaps[key]=extra+1;
            }
        }

        // An object may take space along a wall, never the gap between two walls. Every
        // open neighbour of its footprint must still lead to every other one around it.
        internal bool RoomForGoods(Strip box,Battlefield field) =>
            LeavesWay(box,Travel.Foot,GoodsRoom,field) && LeavesWay(box,Travel.Wheel,WheelRoom,field);

        bool LeavesWay(Strip box,Travel mode,float margin,Battlefield field)
        {
            var reach=box.Extent+Vector2.one*(margin+1);
            int x0=Math.Max(0,(int)(box.Center.x-reach.x)), y0=Math.Max(0,(int)(box.Center.y-reach.y));
            int w=Math.Min(Width,1+(int)(box.Center.x+reach.x))-x0, h=Math.Min(Height,1+(int)(box.Center.y+reach.y))-y0;
            int mask=GridMask(mode), seed=-1;
            Span<byte> area=stackalloc byte[w*h];
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                int i=(y0+y)*Width+x0+x;
                bool open=(blocked[i]&mask)==0;
                bool taken=open && box.Closes(Center(i),mode,margin);
                // Preserve both lanes and the shoulders needed for passing. Paved yards are not roads.
                if (taken && mode==Travel.Wheel && field.OnRoad(Center(i))) return false;
                if (taken) seed=y*w+x;
                area[y*w+x]=(byte)(taken ? 2 : open ? 1 : 0);
            }
            if (seed<0) return true;
            Span<int> queue=stackalloc int[w*h];
            int count=0, rim=0;
            for (int i=0;i<area.Length;i++)
                if (area[i]==1 && (i>=w && area[i-w]==2 || i+w<area.Length && area[i+w]==2 ||
                    i%w>0 && area[i-1]==2 || i%w<w-1 && area[i+1]==2))
                {
                    area[i]=3;
                    seed=i;
                    rim++;
                }
            if (rim<2) return true;
            queue[count++]=seed;
            area[seed]=0;
            for (int k=0;k<count;k++)
            {
                int i=queue[k];
                for (int d=0;d<4;d++)
                {
                    int j=d==0 ? i-w : d==1 ? i+w : d==2 ? i-1 : i+1;
                    if ((uint)j>=area.Length || d>=2 && j/w!=i/w || (area[j]&1)==0) continue;
                    if (area[j]==3 && --rim==1) return true;
                    area[j]=0;
                    queue[count++]=j;
                }
            }
            return false;
        }

        // Every cell with its middle within a margin of a box. Something round is a box without a size.
        void Mark(in Strip box,float margin,Travel modes,int change,bool remove=false)
        {
            Settle(changed:true);
            // The house survey already enumerates exact cell centres.
            bool point=margin==0 && box.Half.x==0 && box.Half.y==0;
            int x0,x1,y0,y1;
            if (point)
            {
                x0=x1=(int)box.Center.x;
                y0=y1=(int)box.Center.y;
                if ((uint)x0>=Width || (uint)y0>=Height || box.Center.x!=x0+.5f || box.Center.y!=y0+.5f) return;
            }
            else
            {
                var extent=box.Extent;
                x0=Math.Max(0,(int)(box.Center.x-extent.x-margin));
                x1=Math.Min(Width-1,(int)(box.Center.x+extent.x+margin));
                y0=Math.Max(0,(int)(box.Center.y-extent.y-margin));
                y1=Math.Min(Height-1,(int)(box.Center.y+extent.y+margin));
            }
            bool changed = false, foot = false, wheel = false;
            for (int y = y0; y <= y1; ++y)
            for (int x = x0; x <= x1; ++x)
            {
                int i = x + y * Width;
                if (!point && !box.Closes(new Vector2(x+.5f,y+.5f),modes,margin)) continue;
                var old = blocked[i];
                if (change==0)
                {
                    if ((modes&Travel.Foot)!=0) Claim(i,Travel.Foot,remove);
                    if ((modes&Travel.Wheel)!=0) Claim(i,Travel.Wheel,remove);
                    if (!remove) blocked[i]|=(byte)((int)modes | ((modes&Travel.Wheel)!=0 ? TrackBlock : 0));
                }
                if (change!=0 || remove)
                {
                    int packed=scenery[i];
                    (ushort foot,ushort wheel,ushort goods) count=packed==255 ? crowdedCells[i] :
                        ((ushort)(packed&3),(ushort)((packed>>2)&15),(ushort)(packed>>6));
                    if (change!=0)
                    {
                        if (modes==Travel.Foot) count.foot=checked((ushort)(count.foot+change));
                        else if (box.Kind==Strip.Obstacle.Goods) count.goods=checked((ushort)(count.goods+change));
                        else count.wheel=checked((ushort)(count.wheel+change));
                        int value=count.foot | count.wheel<<2 | count.goods<<6;
                        if (count.foot<4 && count.wheel<16 && value<255)
                        {
                            scenery[i]=(byte)value;
                            if (packed==255) crowdedCells.Remove(i);
                        }
                        else
                        {
                            scenery[i]=255;
                            crowdedCells[i]=count;
                        }
                    }
                    // Wall and OpenWall own the span flags, even on removable scenery.
                    blocked[i]=(byte)((old&(TightWheel|NearWall|WallCenter)) | fixedMask[i] | (count.foot>0 ? (int)Travel.Foot : 0) |
                        (count.wheel>0 || count.goods>0 ? (int)Travel.Wheel : 0) |
                        (count.wheel>0 || (fixedMask[i]&(int)Travel.Wheel)!=0 ? TrackBlock : 0));
                }
                changed |= old != blocked[i];
                if (((old ^ blocked[i]) & (int)Travel.Foot) != 0)
                {
                    foot = true;
                    layers[0].Touch(i);
                    if ((blocked[i]&(int)Travel.Foot)!=0) MarkPassage(x,y);
                }
                if (((old ^ blocked[i]) & (int)Travel.Wheel) != 0) { wheel = true; layers[1].Touch(i); }
            }
            if (changed) ++Revision;
            if (foot) ++modeRevision[0];
            if (wheel)
            {
                ++modeRevision[1];
                // SpanWidth can read five cells past a block edge. A deck change
                // should leave every more distant driver's lane samples warm.
                int left=Math.Max(0,x0-PinchReach)/Side, right=Math.Min(Width-1,x1+PinchReach)/Side;
                int top=Math.Min(Height-1,y1+PinchReach)/Side;
                for (int j=Math.Max(0,y0-PinchReach)/Side;j<=top;j++)
                for (int i=left;i<=right;i++) narrowReady[j*Across+i]=false;
            }
        }

        // In a narrow gate the closest centre can be on the wrong side.
        // Keep all visible neighbours, trying the closest one first.
        int Anchors(Vector2 at,Travel mode,Span<int> cells,bool leaving=false)
        {
            int cx=(int)at.x, cy=(int)at.y, cell=cy*Width+cx;
            if (!leaving && (mode!=Travel.Foot || (blocked[cell]&NearWall)==0))
            {
                cells[0]=cell;
                return 1;
            }
            int mask=GridMask(mode);
            int count=0, nearest=0;
            float best=float.MaxValue;
            int right=Mathf.Min(Width-1,cx+1), top=Mathf.Min(Height-1,cy+1);
            for (int y=Mathf.Max(0,cy-1);y<=top;y++)
            for (int x=Mathf.Max(0,cx-1);x<=right;x++)
            {
                int i=y*Width+x;
                if (leaving && i==cell || (blocked[i]&mask)!=0) continue;
                var point=new Vector2(x+.5f,y+.5f);
                float d=(point-at).sqrMagnitude;
                if (!OpenSegment(at,point,mode)) continue;
                if (d<best || d==best && i==cell)
                {
                    nearest=count;
                    best=d;
                }
                cells[count++]=i;
            }
            if (nearest!=0) (cells[0],cells[nearest])=(cells[nearest],cells[0]);
            return count;
        }

        // A gap between wall ends can be narrower than a row of centres.
        // Look for a single opening near either endpoint, on its true axis.
        readonly List<WallSpan> nearbyWalls=new();
        bool FootPassage(Vector2 from,Vector2 to,List<Vector2> path)
        {
            bool Open(Vector2 a,Vector2 b) => OpenSegment(a,b,Travel.Foot);
            if (Open(from,to)) return true;
            nearbyWalls.Clear();
            Gather(from);
            Gather(to);
            foreach (var span in nearbyWalls)
            foreach (var other in nearbyWalls)
                if (span!=other && (GapAt(span.a,other) || GapAt(span.b,other))) return true;
            return false;

            void Gather(Vector2 at)
            {
                int block=BlockOf(Cell(at));
                for (int y=Mathf.Max(0,block/Across-1);y<=Mathf.Min(Down-1,block/Across+1);y++)
                for (int x=Mathf.Max(0,block%Across-1);x<=Mathf.Min(Across-1,block%Across+1);x++)
                {
                    var spans=walls[y*Across+x];
                    if (spans==null) continue;
                    foreach (var wall in spans)
                        if (!nearbyWalls.Contains(wall)) nearbyWalls.Add(wall);
                }
            }

            bool GapAt(Vector2 cap,WallSpan wall)
            {
                var across=Battlefield.NearestOnLine(cap,wall.a,wall.b)-cap;
                float width2=across.sqrMagnitude;
                if (width2<4*Clearance*Clearance || width2>4*WallReach*WallReach) return false;
                var mid=cap+across*.5f;
                if (!Free(mid,Travel.Foot)) return false;
                var axis=Vector2.Perpendicular(across).normalized;
                return Cross(mid,axis) || Cross(mid,-axis);
            }

            bool Join(Vector2 at,Vector2 mid,Vector2 axis,out Vector2 turn)
            {
                turn=mid;
                for (int i=0;i<=Side*2;i++)
                {
                    turn=mid+axis*(i*.5f);
                    if (i>0 && !Open(mid,turn)) break;
                    if (Open(at,turn)) return true;
                }
                return false;
            }

            bool Cross(Vector2 mid,Vector2 axis)
            {
                if (!Join(from,mid,-axis,out var enter) || !Join(to,mid,axis,out var leave) ||
                    !Open(enter,leave)) return false;
                if (path==null) return true;
                if (Open(from,leave)) path.Add(leave);
                else
                {
                    path.Add(enter);
                    if (!Open(enter,to)) path.Add(leave);
                }
                return true;
            }
        }

        enum Connection { Closed, Local, Grid }

        Connection Connect(Vector2 a,Vector2 b,Travel mode,Pieces layer,out int first,out int last,List<Vector2> path=null,bool flood=false)
        {
            // Only wall slots have multiple anchors. Temporary reservations can
            // split a permanent area and still need their own flood.
            int ax=(int)a.x, ay=(int)a.y, bx=(int)b.x, by=(int)b.y;
            first=ay*Width+ax;
            last=by*Width+bx;
            if (!flood && (mode!=Travel.Foot || ((blocked[first]|blocked[last])&NearWall)==0))
            {
                if (layer.Area(first,ax,ay)==layer.Area(last,bx,by)) return Connection.Grid;
                first=last=-1;
            }
            else
            {
                Span<int> starts=stackalloc int[9], ends=stackalloc int[9];
                int n=Anchors(a,mode,starts), m=Anchors(b,mode,ends);
                if (layer.Connected(starts.Slice(0,n),ends.Slice(0,m),flood,out first,out last))
                    return Connection.Grid;
            }
            return mode==Travel.Foot && FootPassage(a,b,path) ? Connection.Local : Connection.Closed;
        }

        public bool Reachable(Vector2 a, Vector2 b, Travel mode) =>
            Free(a,mode) && Free(b,mode) && Connect(a,b,mode,Layer(mode),out _,out _)!=Connection.Closed;

        internal void Prepare()
        {
            layers[0].Refresh();
            layers[1].Refresh();
            _=ToRoad;
        }

        Pieces Layer(Travel mode)
        {
            var layer = layers[mode == Travel.Foot ? 0 : 1];
            layer.Refresh();
            return layer;
        }

        // Only displacement sees live traffic. A ground click must not disclose a hidden driver.
        internal bool Recover(Vector2 at,Travel mode,out Vector2 result,RoadUser driver,Vector2 facing,int radius=12)
        {
            if (RuinedDeck(at) is { } span)
            {
                float along=span.Along(at);
                var outward=span.Axis*Mathf.Sign(along);
                var side=Vector2.Perpendicular(outward);
                float inset=mode==Travel.Wheel ? driver.HalfLength+.2f : .75f;
                var bank=at+outward*(span.Reach+inset-Mathf.Abs(along));
                // Keep the entire chassis on its own bank, trying either shoulder if occupied.
                for (int back=0;back<=8;back+=2)
                for (int i=0;i<=8;i++)
                {
                    result=bank+outward*back+side*(2*Production.Spread(i));
                    if (!Free(result,mode) || mode==Travel.Wheel && !Clear(result)) continue;
                    return true;
                }
                // Wait for a space on this bank instead of dropping the driver
                // onto live traffic or across an impassable cut.
                result=at;
                return false;
            }
            return mode==Travel.Foot ? Nearest(at,mode,out result,radius) : OutFrom(at,facing,driver.Half,out result);

            bool Clear(Vector2 point)
            {
                if (!WreckClear(driver,point,facing)) return false;
                foreach (var other in Traffic)
                    if (other!=driver && Overlap(driver.Half,point,facing,other.Half,other.Here,other.Facing))
                        return false;
                return true;
            }
        }

        // A click on a solid (e.g. the relay tower) means "stand alongside it".
        public bool Nearest(Vector2 at, Travel mode, out Vector2 result, int radius = 12)
        {
            result = Size.Clamp(at);
            if (Free(result, mode)) return true;
            int cell = Cell(result);
            // New construction may overlap a standing person. Project them
            // directly out on their own side, before considering other cells.
            if (mode==Travel.Foot && (blocked[cell]&NearWall)!=0)
            {
                foreach (var wall in walls[BlockOf(cell)])
                {
                    var foot=Battlefield.NearestOnLine(at,wall.a,wall.b);
                    var away=at-foot;
                    float distance2=away.sqrMagnitude;
                    if (distance2>=Clearance*Clearance) continue;
                    if (distance2<.000001f) away=Vector2.Perpendicular(wall.b-wall.a);
                    var edge=foot+away.normalized*(Clearance+.05f);
                    if (!Free(edge,mode)) continue;
                    result=edge;
                    return true;
                }
            }
            return NearestCenter(at,mode,cell,radius,ref result);
        }

        // Only the first unexamined ring survives a tick. Test today's ground and contacts on resumption.
        public sealed class RingSearch
        {
            public int First,Next;
            public float Reach;
            public Predicate<Vector2> Within;
        }

        // Rings enough to search the whole map, for an order far beyond a closed way.
        internal int WholeMap => Width+Height;

        // The reachable point nearest to a goal that lies beyond water, wire or
        // tank traps from the traveller: within the same connected area as the
        // start, searched ring by ring outwards from the goal.
        public bool NearestReachable(Vector2 from, Vector2 to, Travel mode, out Vector2 result, int radius = 48,
            Predicate<Vector2> accept=null,bool rangeEdge=false,Action<List<Vector2>> prepare=null,RingSearch scan=null)
        {
            result = Size.Clamp(to);
            if (!Nearest(from, mode, out var start, 8)) return false;
            var layer = Layer(mode);
            bool free=Free(result,mode);
            if (free && (accept==null || accept(result)) && Free(start,mode) &&
                Connect(start,result,mode,layer,out _,out _)!=Connection.Closed) return true;
            Span<int> homes=stackalloc int[9];
            int count=Anchors(start,mode,homes);
            // With no grid anchor the only way out is an exact passage.
            if (count==0) return !free && Nearest(to,mode,out result,radius) &&
                (accept==null || accept(result)) && Reachable(start,result,mode);
            for (int i=0;i<count;i++) homes[i]=layer.Area(homes[i]);
            // For a firing circle, 'to' is the near point on the circle. Rank by the trip from
            // the gun. Every other point inside adds at least its squared distance from that edge
            // to the squared minimum trip (the angle at the edge is obtuse).
            return NearestCenter(rangeEdge ? from : to,mode,Cell(result),radius,ref result,layer,homes.Slice(0,count),
                accept,rangeEdge ? (to-from).sqrMagnitude : 0,prepare,scan);
        }

        [LanLocal("Reachable places in ring order")] readonly List<Vector2> candidates=new();

        // A centre in ring r can be as close as r - .5 metres. On a tie,
        // displacement prefers row order and a station keeps the earlier ring.
        bool NearestCenter(Vector2 at,Travel mode,int cell,int radius,ref Vector2 result,Pieces layer=null,
            ReadOnlySpan<int> homes=default,Predicate<Vector2> accept=null,float minimumSquared=0,Action<List<Vector2>> prepare=null,RingSearch scan=null)
        {
            int cx = cell % Width, cy = cell / Width, mask=GridMask(mode), nearest=-1;
            bool batches=prepare!=null || scan!=null;
            if (batches) candidates.Clear();
            int first=scan?.First ?? 0;
            float best = float.PositiveInfinity;
            for (int r = first; r <= radius; ++r)
            {
                if (minimumSquared+(r-.5f)*(r-.5f)>best) break;
                for (int j = cy-r; j <= cy+r; ++j)
                {
                    if ((uint)j>=Height) continue;
                    int step = j == cy-r || j == cy+r ? 1 : 2*r;
                    for (int i = cx-r; i <= cx+r; i += step)
                    {
                        if ((uint)i>=Width) continue;
                        int index=i+j*Width;
                        if (layer==null)
                        {
                            if ((blocked[index]&mask)!=0) continue;
                        }
                        else
                        {
                            int area=layer.Area(index,i,j);
                            if (homes.Length==1 ? homes[0]!=area : homes.IndexOf(area)<0) continue;
                        }
                        var point=new Vector2(i+.5f,j+.5f);
                        float d=(point-at).sqrMagnitude;
                        if (d<best || layer==null && d==best && index<nearest)
                        {
                            // Check the close rings directly. On a long search prepare batches of sight lines,
                            // then still take the nearest acceptable centre in exactly the same order.
                            if (batches && r>=8 && nearest<0)
                            {
                                if (scan==null || scan.Within(point)) candidates.Add(point);
                                continue;
                            }
                            if (accept!=null && !accept(point)) continue;
                            best=d;
                            nearest=index;
                        }
                    }
                }
                if (batches && candidates.Count>0 && (r==radius || candidates.Count>=2048))
                {
                    prepare?.Invoke(candidates);
                    foreach (var point in candidates)
                    {
                        float d=(point-at).sqrMagnitude;
                        if (d>=best || !accept(point)) continue;
                        best=d;
                        nearest=Cell(point);
                    }
                    candidates.Clear();
                    // Once there is a contender, finish every ring that could beat it before returning.
                    if (scan!=null && nearest<0 && r<radius)
                    {
                        scan.Next=r+1;
                        return false;
                    }
                }
            }
            if (nearest<0) return false;
            result=Center(nearest);
            return true;
        }

        // Trucks revisit the same loading pads and unloading bays. Cache only
        // complete permanent-ground legs, never detours around moving bodies.
        readonly (Vector2 from,Vector2 to,VehicleSpec hull,int revision,List<Vector2> path,float cost)[] yardLegs = new (Vector2,Vector2,VehicleSpec,int,List<Vector2>,float)[16];
        int nextYardLeg;

        internal bool YardRoute(Vector2 from,Vector2 to,List<Vector2> path,VehicleSpec hull=null) => YardRoute(from,to,path,hull,out _);

        // The cost is in metres of road (see Ride). Once a usable bay is known,
        // all other bays together share one ordinary route slice.
        internal bool YardRoute(Vector2 from,Vector2 to,List<Vector2> path,VehicleSpec hull,out float cost,bool optional=false)
        {
            int revision=RevisionOf(Travel.Wheel);
            foreach (var leg in yardLegs)
                if (leg.path!=null && leg.revision==revision && leg.hull==hull && leg.from.Equals(from) && leg.to.Equals(to))
                {
                    path.Clear();
                    path.AddRange(leg.path);
                    cost=leg.cost;
                    return true;
                }
            cost=float.PositiveInfinity;
            lastCost=0;
            var travel=new Laws.GroundPace(hull,wheels:true);
            bool found=PlanExact(from,to,Travel.Wheel,path,Immediate,false,limit:optional ? WalkSlice : int.MaxValue,travel:travel)==true;
            if (!found) return false;
            cost=Paid(from,path,travel);
            var saved=yardLegs[nextYardLeg].path ?? new List<Vector2>(path.Count);
            saved.Clear();
            saved.AddRange(path);
            yardLegs[nextYardLeg]=(from,to,hull,revision,saved,cost);
            nextYardLeg=(nextYardLeg+1)%yardLegs.Length;
            return true;
        }

        // Keep the wheel search's trench, clearance and turn penalties after smoothing.
        float Paid(Vector2 from,List<Vector2> path,Laws.GroundPace travel) => Mathf.Max(Ride(from,path,0,travel),lastCost*.1f);

        // The same for whoever only wants to know how far it is. A preview asks too, so the army's searches keep their work.
        internal float RoadCost(Vector2 from,Vector2 to,VehicleSpec hull)
        {
            int before=spent;
            var travel=new Laws.GroundPace(hull,wheels:true);
            var road=RoadOf(from,to,travel);
            float cost=road.Found ? Paid(from,road.Way,travel) : float.PositiveInfinity;
            spent=before;
            return cost;
        }

        // How far it is on foot, for a ride or a lift that would spare the walk. The army's searches keep their work and the
        // same ground is searched once. With no search left to spend it is the straight line until its turn comes.
        internal bool TryWalk(Vector2 from,Vector2 to,ref int roads,out float metres)
        {
            var key=(from,to,edits,crowded);
            bool keep=temporary.Count==0;
            if (keep && walks.TryGetValue(key,out metres)) return true;
            metres=Vector2.Distance(from,to);
            if (roads<=0) return false;
            --roads;
            int before=spent;
            if (Plan(from,to,Travel.Foot,walkWay,false,null)) metres=WalkLength(from,walkWay);
            spent=before;
            if (walks.Count>=Walks) walks.Clear();
            if (keep) walks[key]=metres;
            return true;
        }
        const int Walks=256;
        [LanLocal("The same walks the search would find")] readonly Dictionary<(Vector2 from,Vector2 to,int edits,bool crowd),float> walks=new();
        [LanLocal("Scratch for one walk")] readonly List<Vector2> walkWay=new(96);

        Trip Told(Vector2 from,Vector2 to,Laws.GroundPace travel,float broad)
        {
            if (temporary.Count==0)
                foreach (var known in told)
                    if (known.Edits==edits && known.Crowd==crowded && known.Broad==broad && known.From.Equals(from) && known.To.Equals(to) && known.Travel.Same(travel)) return known;
            return Scouted?.Told(from,to,travel,broad);
        }

        internal bool KnowsRoad(Vector2 from,Vector2 to,VehicleSpec hull) => Told(from,to,new Laws.GroundPace(hull,wheels:true),0)!=null;

        // A commander thinks again before he has heard of anybody moving, and a driver under fire tries the same ways out until
        // one is open. On ground nobody has touched since they get the road they had, and it counts for as much work as it was.
        Trip RoadOf(Vector2 from,Vector2 to,Laws.GroundPace travel,float room=0)
        {
            if (Told(from,to,travel,room) is { } known)
            {
                spent+=known.Spent;
                RoundFire=false;
                (lastCost,lastEstimate)=(known.Cost,known.Estimate);
                return known;
            }
            if (told.Count<Remembered) told.Add(new Trip());
            var road=told[nextTold];
            nextTold=(nextTold+1)%Remembered;
            int before=spent;
            lastCost=0;
            broad=room;
            road.Found=PlanExact(from,to,Travel.Wheel,road.Way,Immediate,false,travel:travel)==true;
            broad=0;
            (road.From,road.To,road.Travel,road.Broad,road.Edits,road.Crowd)=(from,to,travel,room,temporary.Count==0 ? edits : -1,crowded);
            (road.Spent,road.Cost,road.Estimate)=(spent-before,lastCost,lastEstimate);
            return road;
        }
        // As many as a whole army asks for at once.
        const int Remembered=64;
        [LanLocal("The same roads the search would find")] List<Trip> told=new();
        [LanLocal("Which of them is the oldest")] int nextTold;

        // Back out of a single lane if necessary, then wait on its shoulder.
        internal bool PullOver(Vector2 at,Vector2 forward,out Vector2 turn,out Vector2 shoulder,int ahead=0)
        {
            turn=shoulder=at;
            for (int back=-ahead;back<=32;back=back<0 ? 0 : back+2)
            {
                turn=at-forward*back;
                if (!OpenSegment(at,turn,Travel.Wheel))
                {
                    if (back<0) continue;
                    break;
                }
                for (int side=-1;side<=1;side+=2)
                {
                    // A waiting truck is perpendicular to the passing lane.
                    // Allow for the long overhang, lane width and stopping error.
                    shoulder=turn+Vector2.Perpendicular(forward)*(side*7.25f);
                    if (OpenSegment(turn,shoulder,Travel.Wheel)) return true;
                }
            }
            return false;
        }

        // Largest fixed half extents across variants. The HMEE-I sets excavator length, the ZBL-08 IFV length, the Bradley width, the CTL-181A's winch
        // and body the ambulance, the PCL-181 with stowed jack and fixed mirrors the Sokol.
        internal static Vector2 WreckSize(Profile model) => model.WreckHalf;
        internal static Vector2 WreckSize(Role role) => Profile.Roster[(int)role].WreckHalf;

        // The one size of a unit's vehicle, for its driver, for boarding and for whoever checks them.
        // National trucks differ by a metre in length. All of their mirrors fit the class width. No two diggers are alike.
        internal static Vector2 WreckSize(Section unit) => WreckSize(unit.Stats,unit.Vehicle);
        internal static Vector2 WreckSize(Group unit) => WreckSize(unit.Stats,unit.Vehicle);
        internal static Vector2 WreckSize(Profile stats,VehicleSpec vehicle)
        {
            if (stats.Helicopter) return new Vector2(vehicle.Airframe.Length*.5f,vehicle.HalfTrack);
            if (vehicle.Half is Vector2 own) return own;
            var size=WreckSize(stats);
            if (stats.Family!=Role.Hauler || stats==Profile.FieldBus) return size;
            vehicle.LoadPlates();
            var chassis=vehicle.Plates.Envelope;
            return new Vector2(Mathf.Max(-chassis.min.x,chassis.max.x),size.y);
        }

        // Half extents enclosing both poses, including the overhang on reverse legs.
        internal static Vector2 Sweep(Role role,Vector2 axis,Vector2 leg) =>
            Sweep(WreckSize(role),axis,leg);

        internal static Vector2 Sweep(Vector2 half,Vector2 axis,Vector2 leg) =>
            half+.5f*new Vector2(Mathf.Abs(Vector2.Dot(axis,leg)),
                Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(axis),leg)));

        // A hull on its way from one pose to the next.
        internal readonly struct Swing
        {
            internal readonly Vector2 At, Facing, To, Heading;
            internal readonly bool Turns;

            internal Swing(Vector2 to,Vector2 heading) : this(to,heading,to,heading) { }
            internal Swing(Vector2 at,Vector2 facing,Vector2 to,Vector2 heading)
            {
                At=at;
                Facing=facing;
                To=to;
                Heading=heading;
                Turns=Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(facing),heading))>.005f;
            }

            // How near the hull comes to a point, negative where it goes over it. Seen from the hull the point moves past on a line
            // that is as good as straight. Between two places beside the hull only a corner can come nearer than at either of them.
            internal float Past(Vector2 point,Vector2 half)
            {
                var now=Seen(point-To,Heading);
                float gap=Off(now,half);
                if (!Turns) return gap;
                Vector2 was=Seen(point-At,Facing), path=now-was, middle=was+now;
                var corner=new Vector2(middle.x<0 ? -half.x : half.x,middle.y<0 ? -half.y : half.y);
                float share=Vector2.Dot(corner-was,path)/path.sqrMagnitude;
                return share>0 && share<1 ? Mathf.Min(gap,Off(was+path*share,half)) : gap;

                static Vector2 Seen(Vector2 offset,Vector2 forward) =>
                    new(Vector2.Dot(offset,forward),Vector2.Dot(offset,Vector2.Perpendicular(forward)));
                static float Off(Vector2 at,Vector2 half)
                {
                    float along=Mathf.Abs(at.x)-half.x, across=Mathf.Abs(at.y)-half.y;
                    // Off a corner it is farther away than from either side.
                    return along>0 && across>0 ? Mathf.Sqrt(along*along+across*across) : Mathf.Max(along,across);
                }
            }
        }

        internal readonly struct Strip
        {
            internal readonly Vector2 Center, Axis, Half;
            internal readonly float Radius;
            internal enum Obstacle : byte { Fixed, Rubble, Goods, Fragile }
            internal readonly Obstacle Kind;
            internal bool Stops(bool tracked) => !tracked || Kind is not (Obstacle.Goods or Obstacle.Fragile);

            internal Strip(Vector2 center,Vector2 axis,Vector2 half,bool loose=false,bool goods=false)
            {
                Kind=goods ? Obstacle.Goods : loose ? Obstacle.Rubble : Obstacle.Fixed;
                Center=center;
                Axis=axis;
                Half=half;
                Radius=half.magnitude;
            }

            internal Strip(Vector2 from,Vector2 to,float width,float end=0,bool fragile=false) :
                this(from,to,Vector2.Distance(from,to),width,end)
            {
                if (fragile) Kind=Obstacle.Fragile;
            }

            Strip(Vector2 from,Vector2 to,float length,float width,float end) :
                this((from+to)*.5f,length>.001f ? (to-from)/length : Vector2.right,new Vector2(length*.5f+end,width)) { }

            internal Vector2 Corner(int i) =>
                Center+Axis*((i&1)==0 ? Half.x : -Half.x)+Vector2.Perpendicular(Axis)*((i&2)==0 ? Half.y : -Half.y);

            internal float Gap(Vector2 at,Vector2 facing,Vector2 half) => Routes.Gap(Half,Axis,half,facing,Center-at);
            internal bool Touches(Vector2 at,Vector2 facing,Vector2 half) => Gap(at,facing,half)<=0;
            internal bool Closes(Vector2 at,Travel mode,float margin) =>
                Kind==Obstacle.Goods && mode==Travel.Foot ? Touches(at,Vector2.right,Vector2.one*margin) : Away(at)<=margin*margin;
            internal bool Touches(Strip other) => Touches(other.Center,other.Axis,other.Half);

            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            internal bool Within(Vector2 at,float reach)
            {
                reach+=Radius;
                float dx=Center.x-at.x, dy=Center.y-at.y;
                return dx*dx+dy*dy<reach*reach;
            }

            // How far it reaches east and north, and the square of its distance from a point.
            internal Vector2 Extent => new(Mathf.Abs(Axis.x)*Half.x+Mathf.Abs(Axis.y)*Half.y,
                Mathf.Abs(Axis.y)*Half.x+Mathf.Abs(Axis.x)*Half.y);
            // The distance from a point, negative inside, and the way out.
            internal float Away(Vector2 at,out Vector2 normal)
            {
                at-=Center;
                var side=Vector2.Perpendicular(Axis);
                float x=Vector2.Dot(at,Axis), y=Vector2.Dot(at,side);
                float over=Mathf.Abs(x)-Half.x, beside=Mathf.Abs(y)-Half.y;
                if (over<=0 || beside<=0)
                {
                    normal=over>beside ? Axis*Mathf.Sign(x) : side*Mathf.Sign(y);
                    return Mathf.Max(over,beside);
                }
                normal=Axis*(over*Mathf.Sign(x))+side*(beside*Mathf.Sign(y));
                float gap=normal.magnitude;
                normal/=gap;
                return gap;
            }
            internal float Away(Vector2 at)
            {
                float dx=at.x-Center.x, dy=at.y-Center.y;
                float x=Mathf.Max(0,Mathf.Abs(dx*Axis.x+dy*Axis.y)-Half.x);
                float y=Mathf.Max(0,Mathf.Abs(dx*-Axis.y+dy*Axis.x)-Half.y);
                return x*x+y*y;
            }
        }

        // Signed separation along the best of the four hull axes. A
        // negative gap also tells an already trapped driver which way is out.
        internal static float Gap(Vector2 a,Vector2 along,Vector2 b,Vector2 axis,Vector2 delta) =>
            Gap(a,along,b,axis,delta,out _);

        internal static float Gap(Vector2 a,Vector2 along,Vector2 b,Vector2 axis,Vector2 delta,out Vector2 normal)
        {
            float c=Mathf.Abs(Vector2.Dot(along,axis)), s=Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(along),axis));
            float Axes(Vector2 forward,Vector2 size,Vector2 other,out Vector2 best)
            {
                var side=Vector2.Perpendicular(forward);
                float x=Mathf.Abs(Vector2.Dot(delta,forward))-size.x-other.x*c-other.y*s;
                float y=Mathf.Abs(Vector2.Dot(delta,side))-size.y-other.x*s-other.y*c;
                best=x>y ? forward : side;
                return Mathf.Max(x,y);
            }
            float first=Axes(along,a,b,out var one), second=Axes(axis,b,a,out var two);
            normal=first>=second ? one : two;
            return Mathf.Max(first,second);
        }

        internal const int HullRange=11; // Two chassis half-diagonals, rounded out to whole metres.
        internal static bool Overlap(Role a,Vector2 at,Vector2 heading,Role b,Vector2 center,Vector2 direction) =>
            Overlap(WreckSize(a),at,heading,WreckSize(b),center,direction);

        internal static bool Overlap(Vector2 a,Vector2 at,Vector2 heading,Vector2 b,Vector2 center,Vector2 direction) =>
            (at-center).sqrMagnitude<=HullRange*HullRange && Gap(a,heading,b,direction,at-center)<=0;

        TurnSearch turns;
        internal TurnSearch Turns => turns ??= new();
        readonly List<(Vector2 at,Vector2 axis)> tight=new(4);
        readonly List<Vector2> shortest=new(64);
        // Another road for a hull that doesn't fit onto these: the first one it gets through in one go. A place that is too tight
        // for that on one of them is closed for the next as well. If they all have one he may still manage the shortest, with a
        // turn worked out where it gets tight.
        internal bool OtherRoad(RoadUser driver,Vector2 start,Vector2 goal,List<(Vector2 at,Vector2 axis)> shut,List<Vector2> result,bool anyway)
        {
            tight.Clear();
            tight.AddRange(shut);
            shortest.Clear();
            var (at,axis)=shut[shut.Count-1];
            bool Find(bool contactOnly) => Around(start,goal,at,axis,Travel.Wheel,result,driver:driver,closed:tight,contactOnly:contactOnly);
            while (tight.Count<shut.Count+4)
            {
                // If a wide berth cuts off the only exit, keep just the hull's clearance from the nose contact.
                if (!Find(false) && (tight.Count!=shut.Count || !Find(true))) break;
                Widen(start,result,driver.Half.y,driver.Tracked);
                if (result.Count==0 || Turns.Drives(this,driver,start,result)) return true;
                if (anyway && tight.Count==shut.Count) shortest.AddRange(result);
                tight.Add(Turns.Stuck);
            }
            result.Clear();
            result.AddRange(shortest);
            return result.Count>0;
        }

        internal readonly List<DeliverySchedule> Deliveries=new(4);
        internal readonly List<RoadUser> Streets=new(16);
        internal readonly List<RoadUser> Wrecks=new();
        internal readonly List<RoadUser> Traffic=new();
        internal List<Section> Residents=new();

        internal bool WreckClear(RoadUser driver,Vector2 at,Vector2 facing)
        {
            if (Hits(at,facing,driver.Half,tracked:driver.Tracked) || Landings.Count!=0 && HitsLanding(at,facing,driver.Half)) return false;
            foreach (var cab in Deliveries)
                if (Overlap(driver.Half,at,facing,WreckSize(Role.Hauler),cab.Position,cab.Direction)) return false;
            foreach (var wreck in Wrecks)
                if (driver!=wreck && Overlap(driver.Half,at,facing,wreck.Half,wreck.At,wreck.Facing)) return false;
            return true;
        }

        // Check movement as well as the planner. This catches reversing,
        // tight pivoting and a loss that happens after a road was chosen.
        // Whether a step takes a hull away from somebody it stands close to. A straight slide past a long flank can leave the
        // closest gap unchanged even after hull correction separates the two. Allow coordinate roundoff, but never slide back
        // into contact.
        static bool PartsFrom(float start,float end,Vector2 facing,Vector2 heading,Vector2 before,Vector2 after) => end>start ||
            (start<0 && end==start || (heading-facing).sqrMagnitude<1e-8f && end>=start-.0002f && (start<0 || end>0)) &&
            after.sqrMagnitude>before.sqrMagnitude;

        const float WreckGap=.08f;
        internal bool WreckStep(RoadUser driver,Vector2 from,Vector2 facing,ref Vector2 to,Vector2 heading) =>
            WreckStep(driver,from,facing,ref to,heading,out _);

        internal bool WreckStep(RoadUser driver,Vector2 from,Vector2 facing,ref Vector2 to,Vector2 heading,out bool delivery)
        {
            delivery=false;
            if (driver==null) return true;
            var half=driver.Half;
            RoadUser body=null;
            if (driver.Catches(to,heading) || !KeepOff(driver,from,facing,ref to,heading,out body))
            {
                driver.Behind=body;
                return false;
            }
            if (Landings.Count!=0 && (HitsLanding(to,heading,half) ||
                HitsLanding((from+to)*.5f,(facing+heading).normalized,half)))
            {
                driver.Behind=null;
                return false;
            }
            foreach (var cab in Deliveries)
            {
                if ((cab.Position-to).sqrMagnitude>HullRange*HullRange) continue;
                var truck=WreckSize(Role.Hauler);
                // Scheduled traffic reserves the full class size until it clears the spur.
                var clearance=driver.DeliveryClearance;
                float start=Gap(clearance,facing,truck,cab.Direction,from-cab.Position);
                float end=Gap(clearance,heading,truck,cab.Direction,to-cab.Position);
                // A delivery can stop inside the buffer alongside somebody.
                if (end>.08f || PartsFrom(start,end,facing,heading,from-cab.Position,to-cab.Position)) continue;
                delivery=true;
                driver.Behind=null;
                return false;
            }
            foreach (var owner in Streets)
            {
                // The driver clearing this very lane may swing across its edge.
                if (owner==driver || driver.YieldingTo==owner) continue;
                if (owner.StreetBlocks(to,heading,half) && !owner.StreetBlocks(from,facing,half))
                {
                    // A crossing driver can be the very reason the owner
                    // stopped. Let that driver clear the exit, keeping the
                    // hull and the reservation against oncoming traffic.
                    if (owner.Parked && owner.Behind==driver && Vector2.Dot(owner.Forward,driver.Forward)>-.5f &&
                        Gap(half,heading,owner.Half,owner.Facing,to-owner.At)>.08f) continue;
                    driver.Behind=owner;
                    return false;
                }
            }
            foreach (var wreck in Wrecks)
            {
                var offset=to-wreck.At;
                if (driver==wreck || offset.sqrMagnitude>HullRange*HullRange) continue;
                var prior=from-wreck.At;
                float start=Gap(half,facing,wreck.Half,wreck.Facing,prior);
                float finish=Gap(half,heading,wreck.Half,wreck.Facing,offset);
                if (start<=WreckGap && PartsFrom(start,finish,facing,heading,prior,offset)) continue;
                if (finish>WreckGap && Gap(half,(facing+heading).normalized,wreck.Half,wreck.Facing,
                    (from+to)*.5f-wreck.At)>.04f) continue;
                if (Shove(driver,wreck,from,ref to,heading)) continue;
                driver.Behind=wreck;
                return false;
            }
            return true;
        }

        readonly List<(RoadUser wreck,Vector2 at,Vector2 facing)> shoved=new();

        // A driver on tracks pushes the wreck he found no way round ahead of him as far as this step runs into it, and whatever wreck lies behind that one.
        bool Shove(RoadUser driver,RoadUser wreck,Vector2 from,ref Vector2 to,Vector2 heading)
        {
            if (!driver.Pushes(wreck)) return false;
            bool Moves(Vector2 end)
            {
                shoved.Clear();
                return Displace(driver,driver.Half,end,heading,wreck);
            }
            if (!Moves(to)) return false;
            float drag=0;
            foreach (var s in shoved) drag+=s.wreck.Drag(field);
            float speed=driver.Shoves(drag,field);
            if (speed<=0) return false;
            var end=Vector2.MoveTowards(from,to,speed*Skirmish.Step);
            if (end!=to && !Moves(end)) return false;
            to=end;
            foreach (var s in shoved) s.wreck.Shoved(s.at,s.facing);
            return true;
        }

        // Where a wreck lies once this hull has come to stand here. Pushed off its middle it comes round as well: the force lies
        // on the edge of what friction under it holds against a push and a turn together (Lynch and Mason 1996). It stays where
        // it is with something solid, a vehicle in use or somebody behind it.
        bool Displace(RoadUser driver,Vector2 half,Vector2 to,Vector2 heading,RoadUser wreck)
        {
            var off=wreck.At-to;
            float push=.081f-Gap(half,heading,wreck.Half,wreck.Facing,off,out var normal);
            if (push<=0) return true;
            // No driver runs that far into one in a single step. Whoever stands in it already has to part from it first.
            if (push>.5f) return false;
            if (Vector2.Dot(normal,off)<0) normal=-normal;
            var side=Vector2.Perpendicular(normal);
            var (noseLeft,noseRight)=Edge(half,heading,normal);
            var (tailLeft,tailRight)=Edge(wreck.Half,wreck.Facing,-normal);
            float beside=Vector2.Dot(off,side), low=Mathf.Max(noseLeft,beside+tailLeft), high=Mathf.Min(noseRight,beside+tailRight);
            float lever=(low+high)*.5f-beside, turning=wreck.Half.sqrMagnitude/3;
            var at=wreck.At+normal*(push*turning/(turning+lever*lever));
            var facing=Person.Rotate(wreck.Facing,-push*lever/(turning+lever*lever)*Mathf.Rad2Deg);
            bool Solid(Vector2 at,Vector2 facing) => !Size.Inside(at) ||
                Hits(at,facing,wreck.Half,tracked:true,leaving:(wreck.At,wreck.Facing)) || Landings.Count!=0 && HitsLanding(at,facing,wreck.Half);
            if (Solid(at,facing))
            {
                // The wall it leans on turns it back in line with the push and holds it off, and it slides along.
                float slip=push/Mathf.Max(.2f,Vector2.Dot(normal,heading)), askew=BattleMath.SignedAngle(wreck.Facing,heading);
                if (Mathf.Abs(askew)>90) askew-=180*Mathf.Sign(askew);
                float most=slip/wreck.Half.x*Mathf.Rad2Deg;
                at=wreck.At+heading*slip;
                facing=Person.Rotate(wreck.Facing,Mathf.Clamp(askew,-most,most));
                var clear=Vector2.Perpendicular(heading)*(slip*.5f);
                if (Solid(at,facing) && Solid(at+=clear,facing) && Solid(at-=2*clear,facing))
                {
                    driver.Wedged=wreck;
                    return false;
                }
            }
            foreach (var cab in Deliveries)
                if (Overlap(wreck.Half,at,facing,WreckSize(Role.Hauler),cab.Position,cab.Direction)) return false;
            if (driver.Caught(new Swing(at,facing),true,wreck) is { } person && person.Health!=Condition.Dead)
            {
                driver.HeldBy ??= person;
                return false;
            }
            shoved.Add((wreck,at,facing));
            foreach (var other in Traffic)
            {
                if (other==driver || (other.Here-at).sqrMagnitude>=HullRange*HullRange || shoved.Exists(s=>s.wreck==other)) continue;
                float gap=Gap(wreck.Half,facing,other.Half,other.Pointing,at-other.Here);
                if (gap<=.05f && gap<Gap(wreck.Half,wreck.Facing,other.Half,other.Pointing,wreck.At-other.Here) &&
                    !(other.Wreck && Displace(driver,wreck.Half,at,facing,other))) return false;
            }
            return true;

            // The edge or the corner that faces that way, from end to end along the contact.
            (float left,float right) Edge(Vector2 half,Vector2 axis,Vector2 ahead)
            {
                var across=Vector2.Perpendicular(axis);
                float along=Vector2.Dot(axis,ahead), aside=Vector2.Dot(across,ahead);
                float a=Vector2.Dot(axis,side)*half.x, b=Vector2.Dot(across,side)*half.y;
                // Square on to within half a degree the whole edge touches.
                if (Mathf.Abs(along)<.01f) { b*=Mathf.Sign(aside); return (b-Mathf.Abs(a),b+Mathf.Abs(a)); }
                if (Mathf.Abs(aside)<.01f) { a*=Mathf.Sign(along); return (a-Mathf.Abs(b),a+Mathf.Abs(b)); }
                a=a*Mathf.Sign(along)+b*Mathf.Sign(aside);
                return (a,a);
            }
        }
        internal readonly RoadGrid Walkers;

        // A detour's temporary grid is gone by the time a walker or driver can
        // drop its bend. Check the entire shortcut, including projected turns.
        internal bool ParkedClear(Vector2 from,Vector2 to,Travel mode,RoadUser driver=null,Vector2? via=null,int knownTo=0)
        {
            float margin=driver?.Half.y+.25f ?? RoadUser.HalfWidth;
            if (mode==Travel.Wheel)
                foreach (var cab in Deliveries)
                {
                    if (!cab.Blocked) continue;
                    bool Crosses(Vector2 a,Vector2 b) =>
                        new Strip(a,b,margin).Touches(cab.Position,cab.Direction,WreckSize(Role.Hauler));
                    if (Crosses(from,to) || via is Vector2 turn && (Crosses(from,turn) || Crosses(turn,to))) return false;
                }
            foreach (var other in Traffic)
            {
                if (other==driver || !other.Parked && !other.Wreck || knownTo!=0 && other.Alliance!=knownTo) continue;
                if (mode==Travel.Wheel && driver==null && !other.Wreck && other.At==from) continue;
                if (Blocks(from,to) || via is Vector2 turn && (Blocks(from,turn) || Blocks(turn,to))) return false;

                bool Blocks(Vector2 a,Vector2 b) =>
                    mode==Travel.Foot ? other.BlocksWalk(a,b) : other.BlocksStep(a,b,margin);
            }
            return true;
        }

        // Pass on the nearer flank first. Keep the lane parallel until the
        // rear corner has cleared, so the return turn cannot sweep the cab.
        bool PassLane(RoadUser driver,RoadUser obstacle,Vector2 goal,List<Vector2> path)
        {
            var from=driver.At;
            var axis=(goal-from).normalized;
            if (Vector2.Dot(axis,driver.Facing)<.9f) return false;
            var side=Vector2.Perpendicular(axis);
            float along=Vector2.Dot(obstacle.At-from,axis);
            float offset=Vector2.Dot(obstacle.At-from,side);
            float c=Mathf.Abs(Vector2.Dot(obstacle.Facing,axis)),s=Mathf.Abs(Vector2.Dot(obstacle.Facing,side));
            float span=c*obstacle.Half.x+s*obstacle.Half.y+driver.Half.x+1;
            float flank=s*obstacle.Half.x+c*obstacle.Half.y+driver.Half.y+.65f;
            float run=Mathf.Min(along,(goal-from).magnitude-along)-span;
            if (run<5 || Mathf.Abs(offset)>=flank) return false;
            bool Clear(Vector2 a,Vector2 b) => OpenSegment(a,b,Travel.Wheel,true) && ParkedClear(a,b,Travel.Wheel,driver);
            float hand=offset>0 ? -1 : 1;
            for (int i=0;i<2;i++,hand=-hand)
            {
                float shift=offset+hand*flank;
                if (Mathf.Abs(shift)>.45f*run) continue;
                var near=from+axis*(along-span)+side*shift;
                var far=near+axis*(2*span);
                if (!Clear(from,near) || !Clear(near,far) || !Clear(far,goal)) continue;
                path.Add(near);
                path.Add(far);
                path.Add(goal);
                return true;
            }
            return false;
        }

        [LanLocal("Scratch for one search")] readonly List<RoadUser> roundHulls=new();
        [LanLocal("Scratch for one search")] readonly List<(Vector2 at,float cost,int from,bool done)> corners=new();

        // On foot past parked hulls: round their corners back to his way, from one hull to the next where they lie together. He
        // leaves room for somebody beside them, or else goes as close as he fits. The metre cells shut such gaps.
        internal bool PastHulls(Vector2 from,List<Vector2> way,int first,int last,RoadUser hull,List<Vector2> result,out int rejoin) =>
            PastHulls(from,way,first,last,hull,result,out rejoin,RoadUser.Shoulder+Skirmish.BodyGap) ||
            PastHulls(from,way,first,last,hull,result,out rejoin,RoadUser.Shoulder+.055f);

        bool PastHulls(Vector2 from,List<Vector2> way,int first,int last,RoadUser hull,List<Vector2> result,out int rejoin,float clear)
        {
            result.Clear();
            rejoin=-1;
            roundHulls.Clear();
            if (hull!=null) roundHulls.Add(hull);
            bool Clear(Vector2 a,Vector2 b)
            {
                ++spent;
                if (!OpenSegment(a,b,Travel.Foot)) return false;
                bool open=true;
                foreach (var other in Traffic)
                {
                    if (other!=hull && !other.Parked && !other.Wreck) continue;
                    if (!(other.Touches(a) ? other.Touches(b) || other.BlocksStep(a,b) : other.BlocksStep(a,b,RoadUser.Shoulder))) continue;
                    open=false;
                    if (!roundHulls.Contains(other) && (other.At-from).sqrMagnitude<=DetourRange*DetourRange) roundHulls.Add(other);
                }
                return open;
            }
            for (int known=-1;known!=roundHulls.Count && rejoin<0;)
            {
                known=roundHulls.Count;
                corners.Clear();
                corners.Add((from,0,-1,false));
                for (int i=0;i<known;i++)
                {
                    var body=roundHulls[i];
                    var along=body.Facing*(body.HalfLength+clear);
                    var across=Vector2.Perpendicular(body.Facing)*(body.Half.y+clear);
                    for (int k=0;k<4;k++)
                        corners.Add((body.At+(k<2 ? along : -along)+((k&1)==0 ? across : -across),float.PositiveInfinity,-1,false));
                }
                float best=float.PositiveInfinity;
                int end=-1;
                while (true)
                {
                    int next=-1;
                    for (int i=0;i<corners.Count;i++)
                        if (!corners[i].done && corners[i].cost<(next<0 ? best : corners[next].cost)) next=i;
                    if (next<0) break;
                    var (at,cost,before,_)=corners[next];
                    corners[next]=(at,cost,before,true);
                    float left=0;
                    for (int i=last;i>=first;left+=i>first ? (way[i]-way[i-1]).magnitude : 0,i--)
                        if (cost+(way[i]-at).magnitude+left<best && Clear(at,way[i]))
                            (best,end,rejoin)=(cost+(way[i]-at).magnitude+left,next,i);
                    for (int i=1;i<corners.Count;i++)
                    {
                        float reach=cost+(corners[i].at-at).magnitude;
                        if (!corners[i].done && reach<corners[i].cost && reach<best && Clear(at,corners[i].at))
                            corners[i]=(corners[i].at,reach,next,false);
                    }
                }
                for (;end>0;end=corners[end].from) result.Insert(0,corners[end].at);
            }
            return roundHulls.Count>0 && (rejoin>first || result.Count>0);
        }

        internal Vector2 ClearShoulder(Person walker,Battlefield map,Vector2 step)
        {
            var start=walker.Position;
            var blocker=walker.Blocker;
            Span<int> exits=stackalloc int[9];
            int count=Anchors(start,Travel.Foot,exits,leaving:true);
            float nearest=float.PositiveInfinity;
            var best=start;
            for (int i=0;i<count;i++)
            {
                var point=Center(exits[i]);
                var leg=point-start;
                if (leg.sqrMagnitude>=nearest || Vector2.Dot(leg,step-start)>0 ||
                    !walker.ClearStep(start,point,this) || !map.StepClear(walker,point)) continue;
                if (blocker!=null)
                {
                    var away=start-blocker.Previous;
                    if (!blocker.Mobile) away=Skirmish.FromBody(away,blocker.PreviousFacing);
                    if (Vector2.Dot(leg,away)<0) continue;
                }
                best=point;
                nearest=leg.sqrMagnitude;
            }
            return best;
        }

        // A parked body is a temporary obstacle for one search, not a
        // terrain revision. Save only the bits we set and never cache them.
        internal const int DetourRange=32;
        List<int> temporary=new(1024);
        // A wreck his army knows of, where the road would run his hull into it: he sets out round all it knows of, if there
        // is another way. On tracks he pushes it.
        internal void RoundWrecks(Vector2 from,Vector2 to,List<Vector2> path,RoadUser driver)
        {
            if (driver==null || driver.Tracked || Game?.Picture(driver.Side) is not { Wrecks:{ Count:>0 } known }) return;
            wreckWays.Clear();
            bool shut=false;
            foreach (var wreck in known)
            {
                var at=wreck.Motion.Position;
                // Whoever is sent to a wreck, or starts beside one, is not turned away from it.
                if ((at-from).sqrMagnitude<WreckBerth*WreckBerth || (at-to).sqrMagnitude<WreckBerth*WreckBerth) continue;
                var axis=wreck.Motion.Facing;
                wreckWays.Add((at,axis));
                var box=new Strip(at,axis,WreckSize(wreck.Stats,wreck.Vehicle));
                var last=from;
                for (int i=0;!shut && i<path.Count;last=path[i++]) shut=new Strip(last,path[i],driver.Half.y).Touches(box);
            }
            if (shut && Around(from,to,wreckWays[0].at,wreckWays[0].axis,Travel.Wheel,wreckWay,driver:driver,closed:wreckWays))
                Take(path,wreckWay);
        }
        const float WreckBerth=10;
        [LanLocal("Scratch for one road")] readonly List<(Vector2 at,Vector2 axis)> wreckWays=new(16);
        [LanLocal("Scratch for one road")] readonly List<Vector2> wreckWay=new(96);

        internal bool Around(Vector2 start,Vector2 goal,Vector2 center,Vector2 facing,Travel mode,List<Vector2> result,
            bool pedestrian=false,RoadUser driver=null,Person blockedWalker=null,List<(Vector2 at,Vector2 axis)> closed=null,
            Battlefield heat=null,bool contactOnly=false,bool snug=false)
        {
            result.Clear();
            if (!DetourSpare) return false;
            Settle();
            if (!Reachable(start,goal,mode)) return false;
            if (!pedestrian && mode==Travel.Wheel && driver!=null && start==driver.At)
                foreach (var other in Traffic)
                    if (other!=driver && other.At==center && !other.Moving && PassLane(driver,other,goal,result))
                        return true;
            byte mask=(byte)mode;
            int first=Cell(start),last=Cell(goal);
            var layer=Layer(mode);
            bool touched=false, avoidStartCenter=false, avoidGoalCenter=false, found=false;
            bool Obstacle(RoadUser user) => user!=driver &&
                (!pedestrian && user.At==center || user.At!=start && user.Parked && (user.At-start).sqrMagnitude<=DetourRange*DetourRange);
            try
            {
                bool reserved=false;
                // Turning away from one body can put another in the lane. Keep clear of all of them at once, and of
                // whoever he means to go round.
                if (mode==Travel.Wheel && driver!=null)
                    foreach (var person in driver.Bystanders)
                    {
                        bool cause=pedestrian && person.Position==center;
                        if (!cause && (person.Mobile || person.Inside)) continue;
                        if (!Reserve(person.Position,person.Line.head==Vector2.zero ? Vector2.zero : person.Facing,true,room:driver.Passing)) return false;
                        reserved|=cause;
                    }
                // Route around the whole queue, not alternately through each
                // of two parked neighbours. Ignore the requesting driver.
                foreach (var user in Traffic)
                {
                    if (!Obstacle(user)) continue;
                    if (!Reserve(user.At,user.Facing,false,user)) return false;
                    reserved|=!pedestrian && user.At==center;
                }
                // A scheduled delivery has no road user. Include a stopped
                // one even when the detour started around a different vehicle.
                if (mode==Travel.Wheel)
                    foreach (var cab in Deliveries)
                    {
                        if (!cab.Blocked || (cab.Position-start).sqrMagnitude>DetourRange*DetourRange) continue;
                        if (!Reserve(cab.Position,cab.Direction,false,delivery:true)) return false;
                        reserved|=!pedestrian && cab.Position==center;
                    }
                if (heat!=null)
                {
                    if (!Reserve(center,Vector2.zero,false,fire:heat)) return false;
                }
                else if (!reserved && blockedWalker==null && !Reserve(center,mode==Travel.Wheel && pedestrian ? Vector2.zero : facing,pedestrian)) return false;
                if (closed!=null)
                    foreach (var (at,axis) in closed)
                        if (!Reserve(at,axis,false)) return false;
                if (blockedWalker!=null)
                {
                    // He sees everybody who lies about. With only those he has reached he would go to and fro
                    // between two ways that others shut further on. A helper goes to somebody who lies there, and maybe not alone.
                    foreach (var team in Residents)
                        foreach (var man in team.People)
                            if (man.Lying && !(blockedWalker.Duty==Duty.Assisting && man.LiesOn(goal)) && (man.Previous-start).sqrMagnitude<=DetourRange*DetourRange &&
                                !Reserve(man.Previous,man.PreviousFacing,true)) return false;
                    int cell=Cell(center);
                    if (cell==first) avoidStartCenter=true;
                    else if ((blocked[cell]&mask)==0)
                    {
                        temporary.Add(cell);
                        blocked[cell]|=mask;
                    }
                }
                // A free centre across a wall corner is not a possible first stride.
                var origin=start;
                if (avoidStartCenter)
                {
                    Span<int> exits=stackalloc int[9];
                    if ((blocked[first]&mask)!=0 || Anchors(start,mode,exits,leaving:true)==0) return false;
                    origin=Center(exits[0]);
                    temporary.Add(first);
                    blocked[first]|=mask;
                }
                // The pieces see the bodies too, so a way they close fails at
                // once and a way round them is steered like any other route.
                touched=temporary.Count>0;
                foreach (int cell in temporary) layer.Touch(cell);
                broad=Broad(mode==Travel.Wheel ? driver : null);
                if (PlanExact(origin,goal,mode,result,Immediate,false,limit:Budget,travel:Traveller(mode,driver))!=true) return false;
                // Search can leave the last cell centre just before the exact
                // stop. Only bypass it if the approach is clear on this grid.
                int bend=result.Count-2;
                if (avoidGoalCenter && bend>=0 && result[bend].Equals(Center(last)))
                {
                    if (!OpenSegment(bend==0 ? origin : result[bend-1],goal,mode,avoidTrench:true)) return false;
                    result.RemoveAt(bend);
                }
                if (avoidStartCenter && (result.Count==0 || result[0]!=origin)) result.Insert(0,origin);
                // The two endpoints allow escape and arrival.
                // An outward diagonal can still cross a corner of the hull. An ordered place moves if his own doesn't fit
                // there as he comes in.
                foreach (var user in Traffic)
                {
                    if (!Obstacle(user)) continue;
                    var from=start;
                    foreach (var to in result)
                    {
                        if (mode==Travel.Foot ? user.BlocksWalk(from,to) : user.BlocksStep(from,to)) return false;
                        from=to;
                    }
                }
                found=true;
                return true;
            }
            finally
            {
                broad=0;
                if (!found) result.Clear();
                // A failed reservation never changed the connectivity layer.
                foreach (int cell in temporary) blocked[cell]&=(byte)~mask;
                // Charge the blocks edited and restored, not the whole district for each parked cab.
                if (touched)
                {
                    spent+=2*layer.DirtyCells;
                    layer.Rebuild(checkAreas:false);
                }
                temporary.Clear();
            }

            // Somebody lying there takes up the length of his body. A place to keep away from has no axis, only a radius.
            bool Reserve(Vector2 at,Vector2 axis,bool person,RoadUser body=null,bool delivery=false,float room=0,Battlefield fire=null)
            {
                if (body!=null && (mode==Travel.Foot ? body.Touches(goal) : body.Contains(goal))) return false;
                // A smaller chassis needs its own swept corner clearance
                // rather than a full truck's turning room.
                float margin=mode==Travel.Wheel ? Mathf.Min(4.65f,driver?.Half.magnitude+.25f ?? 4.65f) : .55f;
                // The wheels can run alongside a hull. The full overhang
                // is only needed at either end, and the corners are round:
                // square ones close a yard with room between two vehicles.
                float flank=mode==Travel.Wheel && driver!=null ? driver.Half.y+1 : margin;
                if (snug) margin=flank;
                var half=delivery ? WreckSize(Role.Hauler) : body?.Half ?? (contactOnly ? Vector2.zero : new Vector2(3,1.5f));
                var away=start-at;
                var side=Vector2.Perpendicular(axis);
                float gap=away.sqrMagnitude;
                if (person && room==0) room=mode==Travel.Foot && axis!=Vector2.zero ? Skirmish.BodyGap : 5.2f;
                Vector2 Off(Vector2 d) => new(Mathf.Max(0,Mathf.Abs(Vector2.Dot(d,axis))-half.x),
                    Mathf.Max(0,Mathf.Abs(Vector2.Dot(d,side))-half.y));
                var stop=goal-at;
                // In a narrow gap the centre line can be the only cool way out.
                bool wholeCell=fire!=null && !fire.TooHot(start,cell:true) && !fire.TooHot(goal,cell:true);
                if (!person && mode==Travel.Wheel && driver!=null && Covers(stop))
                {
                    // He passes no further from it than he is to stop, as long as his flank fits between.
                    float near=Mathf.Max(driver.Half.y+.25f,.9f*Off(stop).magnitude);
                    margin=Mathf.Min(margin,near);
                    flank=Mathf.Min(flank,near);
                }
                float length=half.x+margin, width=half.y+flank, norm2=axis.sqrMagnitude;
                bool Covers(Vector2 d)
                {
                    if (fire!=null) return fire.TooHot(at+d,cell:wholeCell);
                    if (!person) return (Off(d)/new Vector2(margin,flank)).sqrMagnitude<=1;
                    return (axis==Vector2.zero ? d : Skirmish.FromBody(d,axis)).sqrMagnitude<=room*room;
                }
                // Somebody on foot can stand right beside it. The finished way is still checked against it.
                if ((mode!=Travel.Foot || body==null) && Vector2.Dot(stop,away)<gap && Covers(stop)) return false;
                int rx=fire!=null ? Battlefield.RefugeReach :
                    person ? Mathf.CeilToInt(room+(axis==Vector2.zero ? 0 : Skirmish.ProneRear-RoadUser.Shoulder)) : 10, ry=rx;
                if (!person && norm2>0)
                {
                    float ax=Mathf.Abs(axis.x), ay=Mathf.Abs(axis.y);
                    rx=Mathf.CeilToInt(Mathf.Min(rx,(ax*length+ay*width)/norm2));
                    ry=Mathf.CeilToInt(Mathf.Min(ry,(ay*length+ax*width)/norm2));
                }
                int x0=Mathf.Max(0,(int)at.x-rx), x1=Mathf.Min(Width-1,(int)at.x+rx);
                int y1=Mathf.Min(Height-1,(int)at.y+ry);
                for (int y=Mathf.Max(0,(int)at.y-ry);y<=y1;y++)
                for (int x=x0;x<=x1;x++)
                {
                    int cell=x+y*Width;
                    if ((blocked[cell]&mask)!=0) continue;
                    var d=new Vector2(x+.5f-at.x,y+.5f-at.y);
                    if (cell==last)
                    {
                        avoidGoalCenter|=Covers(d);
                        continue;
                    }
                    // Only a driver needs room to back out. On foot a step away
                    // from the centre can still cut through a long hull's corner.
                    if (!Covers(d) || mode!=Travel.Foot && Vector2.Dot(d,away)>=gap) continue;
                    if (cell==first)
                    {
                        if (mode!=Travel.Foot || (person ? axis==Vector2.zero : body==null)) continue;
                        avoidStartCenter=true;
                        continue;
                    }
                    temporary.Add(cell);
                    blocked[cell]|=mask;
                }
                return true;
            }
        }

        // Prefer room on both sides of a vehicle. A narrow compulsory
        // crossing is still valid, but smoothing must not shave off a bend.
        // Reservations share the ordinary wheel bit. Keep them during a detour round traffic.
        int RouteMask(Travel mode,bool tracked) => tracked && mode==Travel.Wheel && temporary.Count==0 ? TrackBlock : (int)mode;

        internal bool Cruise(Vector2 from,Vector2 to,Travel mode=Travel.Wheel,bool avoidTrench=false,bool tracked=false)
        {
            if (!OpenSegment(from,to,mode,avoidTrench,tracked)) return false;
            var offset=Vector2.Perpendicular((to-from).normalized)*(mode==Travel.Wheel?.68f:.32f);
            return OpenSegment(from+offset,to+offset,mode,tracked:tracked) && OpenSegment(from-offset,to-offset,mode,tracked:tracked);
        }

        bool Tight(int cell,int x)
        {
            if (cell<Width || cell>=blocked.Length-Width || x==0 || x==Width-1) return true;
            return ((blocked[cell-1]|blocked[cell+1]|blocked[cell-Width]|blocked[cell+Width])&(byte)Travel.Wheel)!=0;
        }

        [LanLocal("Scratch for the relief preview")] readonly List<Vector2> reliefPath=new();
        // Relief is reported on entry into the block, often well before its centre.
        internal float ToBlock(Vector2 from,Vector2 to,Town town,int block,List<Vector2> course)
        {
            if (course==null)
            {
                int before=spent;
                bool found=PlanExact(from,to,Travel.Foot,reliefPath,Immediate,false,limit:spent+Budget)==true;
                spent=before;
                if (!found) return Ride(from,to,null);
                course=reliefPath;
            }
            float length=0;
            foreach (var end in course)
            {
                for (var p=from;p!=end;)
                {
                    p=Vector2.MoveTowards(p,end,1);
                    if (town.BlockAt(p)==block) return length+Ride(from,p,null);
                }
                length+=Ride(from,end,null);
                from=end;
            }
            return length;
        }

        // A click may land on solid ground. A resolved station, pickup or
        // handoff belongs to its caller and must never drift to another cell.
        public bool Plan(Vector2 from, Vector2 to, Travel mode, List<Vector2> path, bool exact=false) =>
            Plan(from,to,mode,path,exact,null);

        // The road of whoever is just looking for another one.
        [LanLocal("Scratch for one tick")] internal List<Vector2> KeptRoad=new();

        // With the fire known on the way, a road costs its time and what that fire is expected to take on it. A driver keeps
        // off gaps his hull doesn't fit through.
        internal bool Plan(Vector2 from,Vector2 to,Travel mode,List<Vector2> path,bool exact,KnownFire fire,RoadUser driver=null,
            VehicleSpec hull=null)
        {
            var end=to;
            if (!exact && fire==null && mode==Travel.Wheel)
            {
                path.Clear();
                if (!Nearest(to,mode,out end) || RoadOf(from,end,Traveller(mode,driver,hull),Broad(driver)) is not { Found:true } road) return false;
                path.AddRange(road.Way);
                return true;
            }
            broad=Broad(driver);
            bool found=(exact || Nearest(to,mode,out end)) &&
                PlanExact(from,end,mode,path,Immediate,false,limit:fire==null ? int.MaxValue : spent+Budget,fire:fire,travel:Traveller(mode,driver,hull))==true;
            broad=0;
            if (!found) path.Clear();
            return found;
        }

        // The road as a picture shows it, looked for beside the army's own searches, which lose no work to it. Null means there
        // is more to look at than the work given: until the same question is asked again the path is the shortest road, once
        // that is known. A driver's way round known fire is weighed for as long as in any other search, a man's for as long as
        // his own walk looks for one, so that what is shown is what he walks.
        internal bool? PlanShown(Vector2 from,Vector2 to,Travel mode,List<Vector2> path,bool exact,KnownFire fire,VehicleSpec hull,
            bool resume,ref int work)
        {
            shown??=new Frontier(this,Math.Max(layers[0].weight.Length,layers[1].weight.Length));
            if (!resume) { shown.Paused=false; shownSpent=0; }
            int most=mode==Travel.Foot ? int.MaxValue : Budget;
            int before=spent, share=shown.Paused && shown.Fire!=null ? Math.Min(work,most-shownSpent) : work;
            bool? found=false;
            var end=to;
            if (exact || Nearest(to,mode,out end))
                found=PlanExact(from,end,mode,path,shown,false,resume,spent+share,fire,travel:Traveller(mode,null,hull));
            int used=Math.Max(1,spent-before);
            spent=before;
            shownSpent+=used;
            work-=used;
            if (found==false) path.Clear();
            if (found.HasValue || !RoundFire) return found;
            path.Clear();
            path.AddRange(shown.Shortest);
            if (shownSpent<most) return null;
            RoundFire=shown.Paused=false;
            return true;
        }
        [LanLocal("Search for the ways a picture shows")] Frontier shown;
        [LanLocal("Work on the way a picture is waiting for")] int shownSpent;

        // A driver hears his order at the start of a tick, and by then the whole field has stood still since the last one.
        // In between somebody else looks for his road, with scratch space of his own. He reads the same ground, so it is the
        // road the driver would have found, and it counts only for that place, that hull and ground nobody has touched since.
        // Otherwise the driver looks himself, as ever. Nothing in the battle can tell the difference.
        internal sealed class Trip
        {
            internal Vector2 From,To;
            internal Laws.GroundPace Travel;
            internal float Broad;
            internal bool Found;
            internal int Spent,Cost,Estimate;
            // The ground it was looked for on, and whether in a crowd.
            internal int Edits;
            internal bool Crowd;
            internal readonly List<Vector2> Way=new(96);
        }
        [LanLocal("Roads for the thread that looks")] readonly List<(Vector2 from,Vector2 to,Laws.GroundPace travel,float broad,Vector2 hull)> ahead=new();
        [LanLocal("Which ground roads were looked for on")] int edits;
        [LanLocal("Scratch space for the thread that looks")] Routes scout;
        [LanLocal("The thread that looks")] System.Threading.Tasks.Task looking;
        [LanLocal("Whether this is the scratch space, whose time isn't the tick's")] bool scouting;

        internal void Forget()
        {
            Settle();
            ahead.Clear();
        }

        internal bool Ask(RoadUser driver,Vector2 from,Vector2 to,Vector2 hull)
        {
            var travel=Traveller(Travel.Wheel,driver);
            float room=Broad(driver);
            if (Told(from,to,travel,room)!=null) return false;
            ahead.Add((from,to,travel,room,hull));
            return true;
        }

        // Once the last tick of a picture is done. The next one waits for whatever isn't finished.
        internal void LookAhead(Battlefield map)
        {
            if (ahead.Count==0) return;
#if !UNITY_WEBGL || UNITY_EDITOR
            // Whatever is worked out on first use is ready before anybody else reads it.
            Prepare();
            if (scout==null)
            {
                scout=(Routes)MemberwiseClone();
                (scout.immediate,scout.foot,scout.review,scout.shown,scout.scout,scout.looking)=(null,null,null,null,null,null);
                (scout.lane,scout.curves,scout.temporary,scout.guidePrices,scout.scouting)=(new(96),new(96),new(),new(),true);
                (scout.eased,scout.bends,scout.curvature)=(new(96),new(96),Array.Empty<float>());
                (scout.told,scout.nextTold,scout.shapes,scout.nextShape,scout.KeptRoad)=(new(),0,new(),0,new(96));
                scout.layers=new Pieces[2];
            }
            (scout.crowded,scout.edits)=(crowded,edits);
            scout.layers[0]=layers[0];
            scout.layers[1]=layers[1].Twin(scout.layers[1]);
            var (own,roads)=(scout,ahead);
            looking=System.Threading.Tasks.Task.Run(()=> { foreach (var road in roads) own.Find(map,road.from,road.to,road.travel,road.broad,road.hull); });
#endif
        }

        void Find(Battlefield map,Vector2 from,Vector2 to,Laws.GroundPace travel,float broad,Vector2 hull)
        {
            spent=0;
            if (!Nearest(to,Travel.Wheel,out var end) || RoadOf(from,end,travel,broad) is not { Found:true } road) return;
            Take(KeptRoad,road.Way);
            KeepRight(map,from,KeptRoad,hull.y);
            Widen(from,KeptRoad,hull.y,travel.Tracked);
            if (travel.Tracked) Straighten(from,KeptRoad,hull,travel);
            else Iron(from,KeptRoad,hull.y);
        }

        // Nobody may read the ground while it changes, and a road from before is no longer certain to be the best.
        void Settle(bool changed=false)
        {
            if (changed) edits++;
            if (looking==null) return;
            var task=looking;
            looking=null;
            // Should it have failed, the driver looks himself and fails the same way, where it is reported.
            try { task.Wait(); }
            catch (AggregateException) { scout=null; }
        }

        // What the thread found, once it is done.
        Routes Scouted => looking==null && temporary.Count==0 ? scout : null;

        // The search leaves a way that is then moved into his own lane, given room for his hull, and drawn as he drives it. Each
        // step gives the same line for the same way, so on the same ground it is worked out once.
        enum Step { Lane, Room, Wheels, Tracks }
        sealed class Shape
        {
            internal Step Step;
            internal int Edits=-1;
            internal Vector2 Start,Half;
            internal Laws.GroundPace Travel;
            internal readonly List<Vector2> Way=new(96), Line=new(96);
        }
        [LanLocal("What each step would give again")] List<Shape> shapes=new();
        [LanLocal("Which of them is the oldest")] int nextShape;
        [LanLocal("The one that is being worked out")] Shape shaping;

        bool Shaped(Step step,Vector2 start,List<Vector2> path,Vector2 half,Laws.GroundPace travel=default)
        {
            shaping=null;
            if (temporary.Count!=0) return false;
            if ((Known(shapes) ?? Known(Scouted?.shapes)) is { } known)
            {
                Take(path,known.Line);
                return true;
            }
            if (shapes.Count<2*Remembered) shapes.Add(new Shape());
            shaping=shapes[nextShape];
            nextShape=(nextShape+1)%(2*Remembered);
            (shaping.Step,shaping.Edits,shaping.Start,shaping.Half,shaping.Travel)=(step,-1,start,half,travel);
            Take(shaping.Way,path);
            return false;

            Shape Known(List<Shape> from)
            {
                if (from!=null)
                    foreach (var shape in from)
                        if (shape.Edits==edits && shape.Step==step && shape.Start.Equals(start) && shape.Half.Equals(half) &&
                            shape.Travel.Same(travel) && SameWay(shape.Way,path)) return shape;
                return null;
            }
        }

        void Learn(List<Vector2> path)
        {
            if (shaping==null) return;
            Take(shaping.Line,path);
            shaping.Edits=edits;
        }

        static bool SameWay(List<Vector2> a,List<Vector2> b)
        {
            if (a.Count!=b.Count) return false;
            for (int i=0;i<a.Count;i++) if (!a[i].Equals(b[i])) return false;
            return true;
        }

        static void Take(List<Vector2> path,List<Vector2> known)
        {
            path.Clear();
            path.AddRange(known);
        }

        void Lap(Timings.Part part,long since)
        {
            if (!scouting) Timings.Lap(part,since);
        }

        // The grid lets every hull through a gap that takes a truck.
        static float Broad(RoadUser driver) => driver!=null && driver.Half.y>WheelRoom ? driver.Half.y+.1f : 0;
        float broad;

        // ---- What a way costs on the road and off it ----

        static Laws.GroundPace Traveller(Travel mode,RoadUser driver,VehicleSpec hull=null) =>
            mode==Travel.Foot ? default : new Laws.GroundPace(hull ?? driver?.Hull,driver?.Load ?? 0,wheels:true);

        // Shorter ways are looked for without a guide, as long as they are found before this many places.
        const int Near=24, Flood=1500;
        // Nor for one that saves less than the grid rounds by.
        const float Slack=1.08f;

        internal void Pave(int x,int y)
        {
            int cell=y*Width+x;
            road[cell>>3]|=(byte)(1<<(cell&7));
            ++roadCells[BlockOf(x,y)];
            Reprice();
        }

        // The lane an army's deliveries come in by is paved, but no road for anybody else: whoever drove down it would meet the
        // convoy head-on, and that waits. Crossing it costs no more than open ground.
        internal void Reserve(DeliverySchedule lane)
        {
            var (low,high)=lane.Bounds(RoadUser.HalfWidth);
            for (int y=Math.Max(0,(int)low.y);y<=high.y && y<Height;y++)
            for (int x=Math.Max(0,(int)low.x);x<=high.x && x<Width;x++)
            {
                int cell=y*Width+x;
                if (!Road(cell) || !lane.Reserved(new Vector2(x+.5f,y+.5f),RoadUser.HalfWidth)) continue;
                road[cell>>3]&=(byte)~(1<<(cell&7));
                --roadCells[BlockOf(x,y)];
                toRoad=null;
            }
            Reprice();
        }

        // A road four metres wide straight across a block takes him over all of it. Less of one counts for less.
        const int Crossed=4*Side;
        int Ground(int block,int price,int pavement=100) => price-(price-pavement)*Mathf.Min(Crossed,roadCells[block])/Crossed;

        // The centre lies between cells. Sample both sides of each axis so a half turn
        // of the map also turns the guide, and one steep metre cannot stand for eight.
        int GuideGround(int block,Laws.GroundPace travel,Vector2 heading)
        {
            const int inset=Side/4, span=Side-1-2*inset;
            int i=(block/Across*Side+inset)*Width+block%Across*Side+inset;
            int Sample(bool paved)
            {
                // Nothing is cheaper than level ground. The first corner that is as good ends the search.
                int floor=paved ? 100 : travel.OffRoad, least=int.MaxValue;
                for (int k=0;k<4 && least>floor;k++)
                    least=Mathf.Min(least,travel.Price(GroundAt(i+(k&1)*span+(k>>1)*span*Width),heading,paved));
                return least;
            }
            return Ground(block,Sample(false),roadCells[block]==0 ? 100 : Sample(true));
        }

        // What each block costs each of the eight ways, for every vehicle that has looked for a road, by hull and load. The
        // next one of its kind finds it here instead of asking the soil and the slope again: half of what a guide took.
        // A handful of kinds, 200 kB each, so that a hundred loads of cargo don't fill the memory.
        [LanLocal("Worked out again from the ground, the same every time")]
        List<(Laws.GroundPace travel,ushort[] ways)> guidePrices=new();
        void Reprice()
        {
            guidePrices.Clear();
            scout=null;
        }
        ushort[] GuidePrices(Laws.GroundPace travel)
        {
            const int kinds=8;
            int known=guidePrices.FindIndex(p => p.travel.Same(travel));
            var kind=known<0 ? (travel,new ushort[9*Blocks]) : guidePrices[known];
            // Whoever was asked for last goes to the end, and the first makes room.
            if (known>=0) guidePrices.RemoveAt(known);
            else if (guidePrices.Count==kinds) guidePrices.RemoveAt(0);
            guidePrices.Add(kind);
            return kind.Item2;
        }

        int GuideGround(int block,Laws.GroundPace travel,int dx,int dy,ushort[] prices)
        {
            // Only the ends of a way lie anywhere but one block apart.
            const int apart=2*Side;
            if (dx!=0 && dx*dx!=apart*apart || dy!=0 && dy*dy!=apart*apart) return GuideGround(block,travel,new Vector2(dx,dy).normalized);
            ref ushort price=ref prices[9*block+3*(dy/apart+1)+dx/apart+1];
            if (price==0) price=(ushort)Mathf.Min(ushort.MaxValue,GuideGround(block,travel,new Vector2(dx,dy).normalized));
            return price==ushort.MaxValue ? GuideGround(block,travel,new Vector2(dx,dy).normalized) : price;
        }

        // Tenths of a metre from each cell to the nearest road, going eight ways. Roads never move once a match has begun.
        ushort[] toRoad;
        ushort[] ToRoad
        {
            get
            {
                if (toRoad!=null) return toRoad;
                toRoad=new ushort[blocked.Length];
                for (int i=0;i<toRoad.Length;i++) toRoad[i]=Road(i) ? (ushort)0 : (ushort)60_000;
                for (int i=0;i<toRoad.Length;i++) Spread(i,-1);
                for (int i=toRoad.Length-1;i>=0;i--) Spread(i,1);
                return toRoad;
            }
        }

        void Spread(int cell,int ahead)
        {
            if (toRoad[cell]==0) return;
            int x=cell%Width, best=toRoad[cell], row=cell+ahead*Width;
            bool before=x>0, after=x<Width-1;
            if (ahead<0 ? before : after) best=Mathf.Min(best,toRoad[cell+ahead]+10);
            if (row>=0 && row<toRoad.Length)
            {
                best=Mathf.Min(best,toRoad[row]+10);
                if (before) best=Mathf.Min(best,toRoad[row-1]+14);
                if (after) best=Mathf.Min(best,toRoad[row+1]+14);
            }
            toRoad[cell]=(ushort)best;
        }

        // No way from here to there costs less, in metres of road: he has to get to a road and off it again, or never meets one.
        internal float Least(Vector2 from,Vector2 to,VehicleSpec hull) => Least(from,to,hull?.OffRoadPrice ?? 100);

        float Least(Vector2 from,Vector2 to,int price)
        {
            float length=(to-from).magnitude;
            if (price==100) return length;
            // Eight ways are at most a twelfth longer than straight across, and a cell's middle is within .71 m.
            float off=Mathf.Max(0,(ToRoad[Cell(from)]+ToRoad[Cell(to)])/10.824f-4*.71f);
            return length+(price-100)*Mathf.Min(length,off)/100;
        }

        // The straight way in metres of road: a metre off it counts for as many as he would drive on it in that time.
        float Ride(Vector2 from,Vector2 to,Laws.GroundPace travel) =>
            Measure(from,to,travel,float.PositiveInfinity,out _);

        // Spend a march budget in level metres, stopping partway through the last cell.
        internal float WalkReach(Vector2 from,Vector2 to,float level)
        {
            if (level<=0) return 0;
            Measure(from,to,default,level,out float reached);
            return reached;
        }

        float Measure(Vector2 from,Vector2 to,Laws.GroundPace travel,float budget,out float reached)
        {
            var line=to-from;
            float length=line.magnitude;
            reached=length;
            if (length==0 || travel.DistanceOnly) return length;
            var direction=line/length;
            int price=travel.OffRoad;
            int x=(int)from.x, y=(int)from.y, sx=line.x<0 ? -1 : 1, sy=line.y<0 ? -1 : 1;
            float wide=line.x==0 ? float.PositiveInfinity : sx/line.x, high=line.y==0 ? float.PositiveInfinity : sy/line.y;
            float across=line.x==0 ? wide : (x+(sx>0 ? 1 : 0)-from.x)/line.x, up=line.y==0 ? high : (y+(sy>0 ? 1 : 0)-from.y)/line.y;
            float paved=0,extra=0;
            for (float done=0;done<1;)
            {
                float next=Mathf.Min(1,Mathf.Min(across,up));
                int rate=price;
                if (x>=0 && y>=0 && x<Width && y<Height)
                {
                    int cell=y*Width+x;
                    bool surface=Road(cell);
                    if (surface) paved+=next-done;
                    rate=travel.Price(GroundAt(cell),direction,surface);
                    extra+=(next-done)*(rate-(surface ? 100 : price));
                }
                if (budget<float.PositiveInfinity)
                {
                    // A foot budget has a level price of 100 on and off the road.
                    float excess=length*(next*100+extra)-100*budget;
                    if (excess>=0)
                    {
                        reached=Mathf.Max(0,length*next-excess/rate);
                        return budget;
                    }
                }
                done=next;
                if (across<up) { x+=sx; across+=wide; }
                else { y+=sy; up+=high; }
            }
            return price==100 && extra==0 ? length : length*(price-(price-100)*paved+extra)/100;
        }

        internal float Ride(Vector2 from,Vector2 to,VehicleSpec hull,float load=0) => Ride(from,to,new Laws.GroundPace(hull,load));

        // The rest of a road for that vehicle. Over its road speed that is the time it takes with nobody in the way.
        internal float Ride(Vector2 at,List<Vector2> road,int next,VehicleSpec hull,float load=0) => Ride(at,road,next,new Laws.GroundPace(hull,load));

        float Ride(Vector2 at,List<Vector2> road,int next,Laws.GroundPace travel)
        {
            float way=0;
            for (;next<road.Count;at=road[next++]) way+=Ride(at,road[next],travel);
            return way;
        }
        bool Squeezes(int cell)
        {
            var at=Center(cell);
            if (solids[BlockOf(cell)] is { } near)
                foreach (var solid in near)
                    if (solid.Box.Away(at)<broad*broad) return true;
            return false;
        }

        internal readonly struct FootLink
        {
            internal readonly WallSpan Wall;
            internal readonly Vector2 From,To;
            internal FootLink(WallSpan wall,Vector2 from,Vector2 to) { Wall=wall; From=from; To=to; }
        }

        // Only the marked span opens, and only for the duration of this step.
        internal bool ClearLink(FootLink link)
        {
            var wall=link.Wall;
            return walls[BlockOf(Cell((link.From+link.To)*.5f))]?.Contains(wall)==true &&
                Free(link.From,Travel.Foot) && Free(link.To,Travel.Foot) &&
                OpenSegment(link.From,link.To,Travel.Foot,false,ref wall) && ParkedClear(link.From,link.To,Travel.Foot);
        }

        // Use the exact obstacle reported by the stride test, including diagonal caps.
        internal FootLink FootCrossing(Person walker,Vector2 start,Vector2 end,Battlefield landing=null)
        {
            var line=end-start;
            WallSpan wall=null;
            if (nextWall==0 || line.sqrMagnitude<4*Clearance*Clearance ||
                OpenSegment(start,end,Travel.Foot,false,ref wall) || wall is not { Low:true }) return default;
            var axis=(wall.b-wall.a).normalized;
            var normal=Vector2.Perpendicular(axis);
            float across=Vector2.Dot(line,normal);
            if (across<0) { normal=-normal; across=-across; }
            float near=Vector2.Dot(wall.a-start,normal), far=across-near;
            if (near<Clearance || far<Clearance) return default;
            float along=Vector2.Dot(start+line*(near/across)-wall.a,axis), length=(wall.b-wall.a).magnitude;
            if (along<0 || along>length) return default;

            // Reserve parallel lanes. Check other bodies only at the lip.
            for (int lane=0;lane<2*walker.Team.People.Length;lane++)
            {
                float offset=along+Production.Spread(lane)*1.25f;
                if (offset<.32f || offset>length-.32f) continue;
                var middle=wall.a+axis*offset;
                var link=new FootLink(wall,middle-normal*Mathf.Min(.95f,near),middle+normal*Mathf.Min(.95f,far));
                bool taken=false;
                foreach (var peer in walker.Team.People)
                    if (peer!=walker && peer.Mobile && peer.Walking && peer.WallLink.Wall==wall &&
                        (peer.WallLink.To-link.To).sqrMagnitude<1)
                    { taken=true; break; }
                if (!taken && ClearLink(link) && OpenSegment(start,link.From,Travel.Foot) &&
                    (landing==null || landing.StepClear(walker,link.To))) return link;
            }
            return default;
        }

        readonly List<Vector2> footTail=new();

        internal static float WalkLength(Vector2 at,List<Vector2> path)
        {
            float total=0;
            foreach (var p in path) { total+=(p-at).magnitude; at=p; }
            return total;
        }

        // Where somebody is so many metres down that road.
        internal static Vector2 PointAlong(Vector2 at,List<Vector2> path,float metres)
        {
            foreach (var next in path)
            {
                float leg=(next-at).magnitude;
                if (metres<leg) return Vector2.MoveTowards(at,next,metres);
                metres-=leg;
                at=next;
            }
            return at;
        }

        // Local detours use the immediate frontier even when a long walk is suspended.
        internal bool TryFootDetour(Vector2 from,Vector2 to,List<Vector2> path)
        {
            if (DetourSpare) return PlanExact(from,to,Travel.Foot,path,Immediate,false,limit:Budget)==true;
            path.Clear();
            return false;
        }

        internal void Enqueue(Person walker,int request,Battlefield map,bool underWay=false,int? supplyTicket=null)
        {
            if (underWay) review ??= new Frontier(this,Math.Max(layers[0].weight.Length,layers[1].weight.Length));
            else PrepareFoot();
            (underWay ? moving : waiting).Enqueue((walker,request,map,supplyTicket));
        }

        // Null is a paused or queued request, distinct from an unreachable goal.
        internal bool? PlanFoot(Vector2 from,Vector2 to,List<Vector2> path,bool queued,bool resume=false,Person walker=null,
            KnownFire fire=null)
        {
            PrepareFoot();
            if (!queued && waiting.Count!=0)
            {
                RoundFire=false;
                path.Clear();
                if (!Free(to,Travel.Foot)) return false;
                if (Cruise(from,to,Travel.Foot) && fire?.Quiet(from,to)!=false &&
                    Ride(from,to,default(Laws.GroundPace))<=Slack*(to-from).magnitude)
                {
                    path.Add(to);
                    return true;
                }
                // Somewhere near is looked for at once. Over a wall he takes his turn, and behind his leader he will have
                // the leader's road.
                int few=Math.Min(QuickWalk,QuickWalks-quickSpent);
                if (few<=0 || (to-from).sqrMagnitude>Near*Near || walker!=null &&
                    (walker.WallLink.Wall!=null || walker.Team.Leader is { AwaitingRoad:true } head && head!=walker)) return null;
                int before=spent;
                bool? quick=PlanExact(from,to,Travel.Foot,path,Immediate,false,limit:spent+few);
                if (quick==true && fire!=null)
                {
                    // So does a road that fire makes dearer: the one round it is a long look.
                    int traced=fire.Traced;
                    if (fire.Way(from,path,0)>KnownFire.Dearer*Ride(from,path,0,default(Laws.GroundPace))) quick=null;
                    spent+=SightCost*(fire.Traced-traced);
                }
                quickSpent+=spent-before;
                if (!quick.HasValue) path.Clear();
                return quick;
            }
            var link=walker?.WallLink ?? default;
            if (link.Wall==null) return PlanExact(from,to,Travel.Foot,path,foot,true,resume,fire:fire);
            // A walking route must round one end. If even its lower bound
            // loses, there is no need to expand a single grid cell.
            float Via(Vector2 p) => (from-p).magnitude+(to-p).magnitude;
            float walk=Mathf.Min(Via(link.Wall.a),Via(link.Wall.b));
            if (Climb(walker,link,from,to,footTail) is not float limit)
            {
                walker.WallLink=default;
                return PlanExact(from,to,Travel.Foot,path,foot,true,resume,fire:fire);
            }
            if (walk<limit)
            {
                var found=PlanExact(from,to,Travel.Foot,path,foot,true,resume,fire:fire);
                if (!found.HasValue) return null;
                if (found.Value && WalkLength(from,path)<limit) { walker.WallLink=default; return true; }
            }
            RoundFire=false;
            path.Clear();
            path.Add(link.From);
            path.Add(link.To);
            path.AddRange(footTail);
            return true;
        }

        // Over that wall and any behind it: the rest of the climbs into the tail, and the metres a walk round may have and
        // still beat them. Null where no such way leads on. Consecutive crossings are priced together: walking round both
        // ends may beat either climb on its own, but lose to a run across both walls.
        float? Climb(Person walker,FootLink current,Vector2 from,Vector2 to,List<Vector2> tail)
        {
            var at=from;
            float distance=0,price=0,saving=0;
            tail.Clear();
            while (true)
            {
                float run=(at-current.From).magnitude;
                distance+=run+(current.To-current.From).magnitude;
                price+=run+walker.Team.Speed*Skirmish.Step*walker.ClimbTime(current.Wall.Material,run>2);
                if (!walker.Assaulting(current,now)) saving+=6;
                at=current.To;
                if (at==to) break;
                if (OpenSegment(at,to,Travel.Foot))
                {
                    tail.Add(to);
                    break;
                }
                current=FootCrossing(walker,at,to);
                if (current.Wall==null || (current.To-to).sqrMagnitude>=(at-to).sqrMagnitude) return null;
                tail.Add(current.From);
                tail.Add(current.To);
            }
            return Mathf.Max(distance+saving,saving==0 ? distance : price)+(to-at).magnitude;
        }

        // A road shown keeps the walker's rule: over a low wall where that beats the walk round that it found.
        internal void Climbs(Person walker,Vector2 from,Vector2 to,List<Vector2> path)
        {
            var link=FootCrossing(walker,from,to);
            if (link.Wall==null || Climb(walker,link,from,to,shownTail ??= new()) is not float limit || WalkLength(from,path)<limit) return;
            path.Clear();
            path.Add(link.From);
            path.Add(link.To);
            path.AddRange(shownTail);
        }
        [LanLocal("The climbs of a way a picture shows")] List<Vector2> shownTail;

        bool? PlanExact(Vector2 from,Vector2 to,Travel mode,List<Vector2> path,Frontier work,bool footLimited,bool resume=false,
            int limit=int.MaxValue,KnownFire fire=null,bool underWay=false,Laws.GroundPace travel=default)
        {
            long t = Timings.Now;
            long before = Expanded;
            int start=spent;
            if (footLimited) limit=spent+(underWay ? ReviewSlice : WalkSlice)-FootSpent;
            if (!resume || work.Revision!=RevisionOf(mode) || fire==null && work.Fire!=null) work.Paused=false;
            bool? found=null;
            RoundFire=underWay || work.Paused && work.Fire!=null;
            if (!RoundFire)
            {
                work.Fire=null;
                found=Search(from,to,mode,path,work,limit,travel);
                if (found==true && fire!=null)
                {
                    // The shortest road is the one to take, unless known fire makes it dearer. Only then look for another.
                    if (Price(path) is float way)
                    {
                        RoundFire=way>KnownFire.Dearer*Ride(from,path,0,travel);
                        work.Paused=false;
                        work.Shortest.Clear();
                        work.Shortest.AddRange(path);
                    }
                    else found=null;
                }
            }
            if (RoundFire)
            {
                work.Fire=fire;
                found=Search(from,to,mode,path,work,limit,travel);
                bool worthIt=false;
                if (found==true && !underWay)
                {
                    if (Price(path) is float round && Price(work.Shortest) is float straight) worthIt=KnownFire.Dearer*round<straight;
                    else found=null;
                }
                if (!underWay && (found.HasValue || !footLimited && work!=shown) && !worthIt)
                {
                    // None that is worth it.
                    RoundFire=false;
                    path.Clear();
                    path.AddRange(work.Shortest);
                    found=true;
                }
            }
            if (found.HasValue) work.Paused=false;
            if (footLimited) FootSpent+=spent-start;
            Lap(Timings.Part.Routes,t);
            int cells = (int)(Expanded-before);
            if (cells > Largest.cells) Largest = (cells,from,to,mode,found==true,temporary.Count != 0,lastCost,lastEstimate);
            return found;

            // Null where the search for a picture has no sight lines left to tell.
            float? Price(List<Vector2> road)
            {
                bool rationed=work==shown, charged=rationed || !RoundFire;
                int traced=fire.Traced;
                if (rationed) fire.Allow(Math.Max(0,limit-spent)/SightCost);
                float way=fire.Way(from,road,0);
                if (charged) spent+=SightCost*(fire.Traced-traced);
                bool told=!fire.Short;
                if (rationed) fire.Allow(-1);
                return told ? way : null;
            }
        }

        // A road round known fire for somebody already on his way. It takes its turn with the long walks, so null means
        // that it is still being looked for.
        internal bool? PlanRound(Vector2 from,Vector2 to,Travel mode,List<Vector2> path,KnownFire fire,RoadUser driver,bool queued=true)
        {
            broad=Broad(driver);
            bool? found=PlanExact(from,to,mode,path,queued ? review : Immediate,queued,queued,fire:fire,underWay:true,travel:Traveller(mode,driver));
            broad=0;
            return found;
        }
        // Whether the search at the head of the queue has begun.
        internal bool Reviewing => review.Paused;
        internal TrackFit Fitting { get => review.Bend; set => review.Bend=value; }

        // What tracing one sight line costs against looking at one cell.
        internal const int SightCost=8;
        // Whether the last road planned leads round known fire.
        internal bool RoundFire { get; private set; }

        bool? Search(Vector2 from, Vector2 end, Travel mode, List<Vector2> path,Frontier work,int limit,Laws.GroundPace travel)
        {
            int offRoad=travel.OffRoad;
            path.Clear();
            var fire=work.Fire;
            if (!Free(end,mode) || !Nearest(from, mode, out var start)) return false;
            bool FinishLocal()
            {
                path.Add(end);
                EnterGrid();
                return true;
            }
            // A hull right beside a wall drives straight off where it can.
            void EnterGrid()
            {
                if (!start.Equals(from) && !start.Equals(path[0]) && (mode==Travel.Foot || !OpenSegment(from,path[0],mode))) path.Insert(0,start);
            }
            if (work.Paused && (!work.Start.Equals(start) || !work.End.Equals(end))) work.Paused=false;
            int first=work.First, target=work.Target;
            bool line=false;
            var layer=layers[mode==Travel.Foot ? 0 : 1];
            if (!work.Paused)
            {
                line=fire==null && Cruise(start,end,mode,avoidTrench:true,tracked:travel.Tracked);
                // Short moves ignore a distant road, but still go round a steep bank or soft patch.
                if (line)
                {
                    float directLength=(end-start).magnitude;
                    float bound=directLength<Near ? directLength*offRoad/100 : Least(start,end,offRoad);
                    if (Ride(start,end,travel)<=Slack*bound) return FinishLocal();
                }
                // A reservation lasts one search. If it may split an area, flood
                // just this pair without overwriting the permanent labels.
                bool flood=false;
                if (temporary.Count==0) layer.Refresh();
                else flood=!layer.Rebuild(checkAreas:true,keepForUndo:true);
                var connection=Connect(start,end,mode,layer,out first,out target,path,flood);
                if (connection==Connection.Local) return FinishLocal();
                if (connection==Connection.Closed)
                {
                    ++Failures;
                    return false;
                }
            }

            int ty=target/Width, tx=target-ty*Width;
            int sy=first/Width, sx=first-sy*Width;
            int direct=Octile(Mathf.Abs(tx-sx),Mathf.Abs(ty-sy));
            int mask = mode==Travel.Foot ? GridMask(mode) : RouteMask(mode,travel.Tracked);
            // Past a few blocks, steer by the way round obstacles to the target.
            // So does any detour round bodies: its two ends may be close, but the
            // way round a queue can be long, and unguided it floods the ground.
            // Round a gun it is the same, and the guide counts its fire too.
            bool guided = work.Paused ? work.Guided : temporary.Count!=0 || direct>10*Near || fire!=null;
            if (!work.Paused)
            {
                ++Searches;
                work.Begin(RevisionOf(mode),start,end,first,target,travel);
                work.Guided=guided;
                // Begun at the end that lies under fire, the guide pays for that at once instead of looking everywhere
                // else first.
                if (guided) work.BeginGuide(layer,first,target,fire!=null && fire.Pace(sx,sy,0,0)>fire.Pace(tx,ty,0,0));
                // Pricing the shortest path can use the last cell. Save the detour first so
                // the next tick continues it instead of pricing the same path all over again.
                if (spent>=limit) return null;
            }
            if (guided)
            {
                long guideStart=Timings.Now;
                bool ready=work.FinishGuide(ref spent,limit);
                Lap(Timings.Part.RouteGuide,guideStart);
                if (!ready) return null;
                // Across the open the straight line is best unless the guide knows a road worth going to.
                if (line && 10*Ride(start,end,travel)<=work.WayGuided) return FinishLocal();
            }
            if (work.Reached) return Finish();
            bool narrow=guided && work.Narrow;
            var cells=work.Cells;
            if (cells.Open==0)
            {
                work.EstimateAtStart=guided ? work.Estimate(first,sx,sy,tx,ty) : direct;
                cells.Push(first,-1,0,0);
            }
            lastEstimate=work.EstimateAtStart;
            lastCost=-1;
            // A long drive shares a crowded tick with the walkers. Weight
            // the district guide more there, keeping the normal wall and
            // turn tradeoff for manoeuvres near the destination.
            bool busy=crowded && guided && work.EstimateAtStart>Width*10/3;
            int lean=mode==Travel.Wheel ? (busy ? 32 : 21) : 18;
            // Every cell round a gun also costs sight lines. Half as much again finds a road 4 % dearer in half the time.
            if (fire!=null) lean+=lean/2;
            while (cells.Open > 0)
            {
                // A short order with a long way round floods the ground. By then it is steered like a long one.
                if (!guided && cells.Touched>Flood)
                {
                    work.Guided=true;
                    work.BeginGuide(layer,first,target,false);
                    cells.Begin();
                    return Search(from,end,mode,path,work,limit,travel);
                }
                if (spent>=limit) return null;
                var current=cells.Pop(out _);
                int here=current.Cell;
                ++Expanded;
                ++spent;
                if (here == target)
                {
                    lastCost = current.Cost;
                    work.Reached=true;
                    return Finish();
                }
                int y=here/Width, x=here-y*Width;
                int incoming=here-current.Parent;
                // Every parent is one cell away. Resolve the incoming step once per expansion.
                int vy=incoming>1 ? 1 : incoming < -1 ? -1 : 0;
                int vx=incoming-vy*Width;
                int pace=100;
                if (fire!=null)
                {
                    int traced=fire.Traced;
                    pace=here==first ? fire.Pace(x,y,0,0) : fire.Pace(x,y,vx,vy);
                    spent+=SightCost*(fire.Traced-traced);
                }
                // A closed cardinal blocks both diagonals on that side too.
                // Test each side once and keep the same row-major visit order.
                int left=x>0 && (blocked[here-1]&mask)==0 ? -1 : 0;
                int right=x<Width-1 && (blocked[here+1]&mask)==0 ? 1 : 0;
                int low=y>0 && (blocked[here-Width]&mask)==0 ? -1 : 0;
                int high=y<Height-1 && (blocked[here+Width]&mask)==0 ? 1 : 0;
                // On level ground all eight exits have the same price per metre.
                ref readonly var grade=ref GroundAt(here);
                bool onRoad=Road(here);
                int level=grade.Level ? travel.Price(grade,Vector2.zero,onRoad) : 0;
                for (int dy = low; dy <= high; ++dy)
                for (int dx = left; dx <= right; ++dx)
                {
                    int next = here + dx + dy * Width;
                    // Both the current cell and its parent have already left the heap.
                    if (next==here || next==current.Parent) continue;
                    bool diagonal = dx != 0 && dy != 0;
                    if (diagonal && (blocked[next]&mask)!=0) continue;
                    // Skip settled neighbours and cells outside the guide before pricing ground and turns.
                    bool known=cells.TryGet(next,out var node);
                    if (known && node.Slot<0) continue;
                    int nx=x+dx, ny=y+dy;
                    if (!known && narrow && !work.Along(nx,ny)) continue;
                    int step=diagonal ? 14 : 10;
                    int ground=level!=0 ? level :
                        travel.Price(grade,new Vector2(dx,dy)*(diagonal ? .70710678f : 1),onRoad);
                    int g=current.Cost+(step*ground+(mode==Travel.Foot ? 50 : 0))/100*pace/100;
                    // Turn and wall penalties can only raise this lower bound.
                    if (known && g>=node.Cost) continue;
                    if (mode==Travel.Wheel)
                    {
                        int toll=0, obstacle=blocked[next];
                        if ((obstacle&TightWheel)!=0) toll+=broad>0 && Squeezes(next) ? 200 : 7;
                        if ((obstacle&Ditch)!=0) toll+=DitchCost;
                        if (here!=first && next-here!=incoming)
                        {
                            // A turn of 90 degrees or more needs room to brake
                            // and swing out. A diagonal correction often rolls.
                            int dot=dx*vx+dy*vy;
                            toll+=dot>0 ? 4 : 12;
                        }
                        // A bend or a gap costs him the same time on a road.
                        g=current.Cost+(step*ground+toll*offRoad)/100*pace/100;
                        if (known && g>=node.Cost) continue;
                    }
                    // The guide and goal are fixed for this search. Improving
                    // an open cell changes only the cost of reaching it.
                    if (known)
                    {
                        cells.Push(next,here,g,cells.Rank(node.Slot)+(8L*(g-node.Cost)<<32),node.Slot);
                        continue;
                    }
                    // Favour progress on long open stretches instead of expanding an entire
                    // equal-cost front. Smoothing subsequently removes grid-shaped stairs.
                    int estimate = guided ? work.Estimate(next,nx,ny,tx,ty) : Octile(Mathf.Abs(tx-nx),Mathf.Abs(ty-ny))*offRoad/100;
                    cells.Push(next, here, g, work.Rank(8*g+lean*estimate/2,nx*2,ny*2));
                }
            }
            ++Failures;
            return false;

            bool? Finish()
            {
                long finishStart=Timings.Now;
                var finish = Center(target);
                if (!finish.Equals(end)) path.Add(end);
                path.Add(finish);
                int lastDir = 0;
                for (int i=target;i!=first;)
                {
                    int parent=work.Cells[i].Parent;
                    int dir=i-parent;
                    if (lastDir != 0 && dir != lastDir) path.Add(Center(i));
                    lastDir = dir;
                    i=parent;
                }
                if (first!=target) path.Add(Center(first));
                path.Reverse();
                bool rationed=work==shown && fire!=null;
                int traced=fire?.Traced ?? 0;
                if (rationed) fire.Allow(Math.Max(0,limit-spent)/SightCost);
                Smooth(start,mode,path,fire,travel);
                if (mode==Travel.Wheel && path.Count>1)
                {
                    if (travel.Tracked) Tauten(start,path,fire,travel);
                    RoundCorners(start,path);
                }
                if (rationed)
                {
                    spent+=SightCost*(fire.Traced-traced);
                    bool told=!fire.Short;
                    fire.Allow(-1);
                    if (!told) return null;
                }
                // Apply the same grid tolerance as the direct test before bending for a marginal saving.
                if (line && Ride(start,end,travel)<=Slack*Ride(start,path,0,travel)) path.RemoveRange(0,path.Count-1);
                EnterGrid();
                Lap(Timings.Part.RouteFinish,finishStart);
                return true;
            }
        }

        // Find the same road centre in either direction. Across a junction
        // continue the preceding lane instead of following the crossing street.
        List<Vector2> lane=new(96);
        internal void KeepRight(Battlefield map,Vector2 start,List<Vector2> path,float widest)
        {
            if ((path[^1]-start).sqrMagnitude<24*24 || Shaped(Step.Lane,start,path,new Vector2(0,widest))) return;
            FindLane(map,start,path,widest);
            Learn(path);
        }

        void FindLane(Battlefield map,Vector2 start,List<Vector2> path,float widest)
        {
            // The grid leaves room for a truck.
            float wide=Mathf.Max(0,widest+.1f-WheelRoom);
            var end=path[^1];
            lane.Clear();
            lane.Add(start);
            var prev=start;
            foreach (var next in path)
            {
                int count=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(prev,next)/4));
                for (int k=1;k<count;k++) lane.Add(Vector2.Lerp(prev,next,(float)k/count));
                lane.Add(next);
                prev=next;
            }
            curves.Clear();
            curves.Add(start);
            int roads=0;
            for (int i=1;i<lane.Count-1;i++)
            {
                var p=lane[i];
                var right=Vector2.Perpendicular(lane[i-1]-lane[i+1]).normalized;
                float offset=0;
                for (int j=0;j<=10;j++)
                {
                    offset=(j%2==1 ? 1 : -1)*((j+1)/2);
                    if (map.OnRoad(p+right*offset)) break;
                }
                float lo=offset,hi=offset;
                const float reach=9, widestRoad=6.5f;
                while (lo>-reach && map.OnRoad(p+right*(lo-.5f))) lo-=.5f;
                // Confirm the right kerb before reaching across a junction. The usable lane stays within reach.
                while (hi-lo<=widestRoad && map.OnRoad(p+right*(hi+.5f))) hi+=.5f;
                if (hi-lo>=2 && hi-lo<=widestRoad)
                {
                    hi=Mathf.Min(hi,reach);
                    var middle=p+right*((lo+hi)*.5f);
                    // He drives down his own half, or as far over as two like him pass each other, but not beside the road.
                    float half=(hi-lo)*.5f;
                    for (float shift=Mathf.Min(half-.25f,Mathf.Max(half*.5f,widest+RoadUser.Berth));shift>=0;shift-=.25f)
                    {
                        var sample=middle+right*shift;
                        if (!OpenSegment(p,sample+right*(.42f+wide),Travel.Wheel,true)) continue;
                        if (roads>0 && Vector2.Distance(curves[roads],sample)<17)
                            for (int j=roads+1;j<i;j++)
                                curves[j]=Vector2.Lerp(curves[roads],sample,(float)(j-roads)/(i-roads));
                        p=sample;
                        roads=i;
                        break;
                    }
                }
                curves.Add(p);
            }
            if (roads==0) return;
            curves.Add(end);
            // Relax between the wall limits. Each change preserves both
            // adjoining clear legs, even round a tight, one-way bend.
            for (int pass=0;pass<10;pass++)
            for (int i=1;i+1<lane.Count;i++)
            {
                int k=(pass&1)==0 ? i : lane.Count-1-i;
                var a=lane[k-1];
                var b=lane[k+1];
                var p=Vector2.Lerp((a+b)*.5f,curves[k],.16f);
                var verge=Vector2.Perpendicular(a-b).normalized*(.26f+wide);
                for (int j=0;j<4;j++)
                {
                    if (OpenSegment(a,p,Travel.Wheel,true) && OpenSegment(p,b,Travel.Wheel,true) &&
                        OpenSegment(a+verge,p+verge,Travel.Wheel,true) && OpenSegment(p+verge,b+verge,Travel.Wheel,true))
                    {
                        lane[k]=p;
                        break;
                    }
                    p=(lane[k]+p)*.5f;
                }
            }
            Merge(path,.38f,(a,b)=>
            {
                var verge=Vector2.Perpendicular(a-b).normalized*(.26f+wide);
                return OpenSegment(a,b,Travel.Wheel,true) && OpenSegment(a+verge,b+verge,Travel.Wheel,true);
            });
            if (path.Count>1) RoundCorners(start,path);
        }

        // One straight leg for every run of points that lies that close to it.
        void Merge(List<Vector2> path,float breadth,System.Func<Vector2,Vector2,bool> open)
        {
            path.Clear();
            for (int i=0;i+1<lane.Count;)
            {
                int next=i+1;
                for (int j=next+1;j<lane.Count && j-i<=12;j++)
                {
                    bool fits=true;
                    for (int k=i+1;k<j;k++)
                        if (Battlefield.DistanceToLine(lane[k],lane[i],lane[j])>breadth) { fits=false; break; }
                    if (!fits || !open(lane[i],lane[j])) break;
                    next=j;
                }
                path.Add(lane[next]);
                i=next;
            }
        }

        // The outer front corner of a hull reaches this far from the middle of a bend with that radius: half its width on a
        // straight road, half its diagonal where it comes round on the spot.
        internal static float SweptHalf(Vector2 half,float curve) => curve<.001f ? half.y :
            Mathf.Sqrt((1/curve+half.y)*(1/curve+half.y)+half.x*half.x)-1/curve;

        // Room his road keeps beyond the hull's own.
        internal const float Leeway=.3f;

        // Sideways pull that tracks take a bend with, m/s2.
        internal const float TrackGrip=1.9f;

        // Rounding, a lane and room for the hull each leave points a few decimetres apart, and a driver would brake for every
        // kink between them. He drives the line through them.
        internal void Iron(Vector2 start,List<Vector2> path,float half)
        {
            if (Shaped(Step.Wheels,start,path,new Vector2(0,half))) return;
            lane.Clear();
            lane.Add(start);
            lane.AddRange(path);
            Merge(path,.38f,(a,b)=>OpenSegment(a,b,Travel.Wheel,true) && Pinch(a,b,half+.15f,.75f,.75f)==null);
            Learn(path);
        }

        internal static bool LongDetour(int points) => points*Relaxations>ReviewSlice;
        internal sealed class TrackFit
        {
            internal Vector2 Start;
            internal int Revision, Spacing=8, Pass;
            internal readonly List<bool> Bends=new();
            internal (Vector2 at,Vector2 heading)? Stop;
            internal readonly List<Vector2> Wide=new(), Line=new();
        }

        // Tracks can follow any line. Theirs is the one that bends least in the room there is, and keeps enough of it for his corners.
        // A bend that he takes as fast as the ground there lets him go stays as it is.
        internal bool Sweep(Vector2 start,List<Vector2> path,Vector2 half,Laws.GroundPace travel,KnownFire fire,TrackFit fit=null)
        {
            if (path.Count<2) return true;
            var original=fit?.Wide ?? eased;
            if (fit==null || original.Count==0) Take(original,path);
            if (!Straighten(start,path,half,travel,fit)) return false;
            // His road was chosen for its cover. A wide line that costs him that is none.
            if (fire!=null && fire.Way(start,path,0)>fire.Way(start,original,0)*KnownFire.Dearer)
            {
                Take(path,original);
                Iron(start,path,half.y);
            }
            return true;
        }

        bool Straighten(Vector2 start,List<Vector2> path,Vector2 half,Laws.GroundPace travel,TrackFit fit=null)
        {
            // The cache can differ between machines. Only immediate orders may skip a pass on a hit.
            if (path.Count<2 || fit==null && Shaped(Step.Tracks,start,path,half,travel)) return true;
            // From coarse to fine, so that a wide bend is found before its details.
            for (int spacing=fit?.Spacing ?? 8;;spacing/=2)
            {
                lane.Clear();
                lane.Add(start);
                if (spacing==0 || fit is { Pass:>0 }) lane.AddRange(path);
                else for (int i=0;i<path.Count;i++)
                {
                    Vector2 from=lane[^1], to=path[i];
                    if (i+1<path.Count && (to-from).sqrMagnitude<spacing*spacing*.25f && OpenSegment(from,path[i+1],Travel.Wheel,true)) continue;
                    int parts=Mathf.Max(1,Mathf.RoundToInt(Vector2.Distance(from,to)/spacing));
                    for (int k=1;k<=parts;k++) lane.Add(Vector2.Lerp(from,to,k/(float)parts));
                }
                if (spacing==0) break;
                Relax(half,travel,Mathf.Max(3,8/spacing),fit);
                path.Clear();
                for (int i=1;i<lane.Count;i++) path.Add(lane[i]);
                // Merging and pricing the finished line needs sight lines again.
                if (fit!=null && (fit.Pass!=0 || FootSpent>=ReviewSlice))
                {
                    fit.Spacing=fit.Pass!=0 ? spacing : spacing==2 ? 0 : spacing/2;
                    return false;
                }
                if (spacing==2) break;
            }
            Merge(path,.06f,(a,b)=>OpenSegment(a,b,Travel.Wheel,true) &&
                Pinch(a,b,half.y+.15f,a==lane[0] ? .75f : 0,b==lane[^1] ? .75f : 0)==null);
            if (fit==null) Learn(path);
            return true;
        }

        const int Relaxations=12;
        // Straight road stays as it is, up to that many points from a bend.
        List<bool> bends=new(96);
        [LanLocal("Scratch angles for one relaxation pass")] float[] curvature=Array.Empty<float>();
        void Relax(Vector2 half,Laws.GroundPace travel,int near,TrackFit fit)
        {
            int last=lane.Count-1;
            var active=fit?.Bends ?? bends;
            int first=fit?.Pass ?? 0, endPass=Relaxations;
            if (curvature.Length<=last) curvature=new float[2*lane.Count];
            Array.Fill(curvature,-1f,0,lane.Count);
            if (first==0)
            {
                active.Clear();
                int until=0;
                for (int i=0;i<=last;i++)
                {
                    if (i+near<last && Slows(i+near) || i==0 && Bent(near)) until=i+2*near;
                    active.Add(i<=until);
                }
            }
            if (fit!=null)
            {
                // These sweeps trace no sight lines, so they can use the ordinary walk budget.
                int passes=Math.Max(1,(WalkSlice-FootSpent)/lane.Count);
                endPass=Math.Min(Relaxations,first+passes);
                FootSpent+=(endPass-first)*lane.Count;
                fit.Pass=endPass==Relaxations ? 0 : endPass;
            }
            for (int pass=first;pass<endPass;pass++)
            for (int n=1;n<last;n++)
            {
                int i=(pass&1)==0 ? n : last-n;
                if (!active[i]) continue;
                Vector2 a=lane[i-1], p=lane[i], b=lane[i+1];
                var before=i>1 ? lane[i-2] : 2*a-p;
                var after=i+2<=last ? lane[i+2] : 2*b-p;
                float curve=0;
                int end=Math.Min(last-1,i+2);
                for (int k=Math.Max(1,i-2);k<=end;k++) curve=Math.Max(curve,Curve(k));
                // A little tension keeps the points evenly apart.
                float sx=a.x+b.x,sy=a.y+b.y;
                float x=(4*sx-before.x-after.x)/6, y=(4*sy-before.y-after.y)/6;
                // A corner between two points is nearer to the straight line from one to the other than to either of them.
                float room=SweptHalf(half,curve)+Leeway, gap=Mathf.Sqrt(Mathf.Max((p-a).sqrMagnitude,(b-p).sqrMagnitude))*.5f;
                var to=new Vector2(x+(sx*.5f-x)*.2f,y+(sy*.5f-y)*.2f);
                // Only a step aside makes room. Pushed along his road, one point would pass the next and he would turn round for it.
                var side=Vector2.Perpendicular(b-a).normalized;
                var free=Clear(to,Mathf.Sqrt(room*room+gap*gap));
                float shift=(free.x-to.x)*side.x+(free.y-to.y)*side.y;
                to.x+=side.x*shift;
                to.y+=side.y*shift;
                for (int k=0;k<3;k++,to=(p+to)*.5f)
                    if (OpenSegment(a,to,Travel.Wheel,true) && OpenSegment(to,b,Travel.Wheel,true))
                    {
                        // Only the three bends sharing this point changed.
                        if (p.Equals(to)) break;
                        lane[i]=to;
                        curvature[i-1]=curvature[i]=curvature[i+1]=-1;
                        break;
                    }
            }

            bool Bent(int until)
            {
                for (int i=1;i<=until && i<last;i++) if (Slows(i)) return true;
                return false;
            }
            bool Slows(int i)
            {
                int cell=Cell(lane[i]);
                float pace=travel.Limit(GroundAt(cell),(lane[i+1]-lane[i-1]).normalized,Road(cell));
                return Curve(i)*pace*pace>TrackGrip;
            }
            float Curve(int i)
            {
                if (curvature[i]>=0) return curvature[i];
                var p=lane[i];
                Vector2 one=p-lane[i-1], two=lane[i+1]-p;
                float length=(one.magnitude+two.magnitude)*.5f;
                return curvature[i]=length<.01f ? 0 : BattleMath.Angle(one,two)*Mathf.Deg2Rad/length;
            }
        }

        List<Vector2> curves=new(96);

        // Fit a tangent quadratic to each bend. Shorten the curve near walls;
        // if nothing fits, keep the grid corner and let the driver brake.
        void RoundCorners(Vector2 start,List<Vector2> path)
        {
            curves.Clear();
            for (int i=0;i<path.Count-1;i++)
            {
                var a=i==0?start:path[i-1];
                var b=path[i];
                var c=path[i+1];
                var enter=b-a;
                var leave=c-b;
                float radius=Mathf.Min(7,.44f*Mathf.Min(enter.magnitude,leave.magnitude));
                var incoming=enter.normalized;
                var outgoing=leave.normalized;
                int mark=curves.Count;
                if (Vector2.Dot(incoming,outgoing)<.99f)
                for (;radius>=1.2f;radius*=.58f)
                {
                    var from=b-incoming*radius;
                    var to=b+outgoing*radius;
                    var prev=mark==0?start:curves[mark-1];
                    int samples=Mathf.Clamp(Mathf.CeilToInt(radius*1.25f),3,9);
                    for (int k=0;k<=samples;k++)
                    {
                        float t=k/(float)samples;
                        var p=Vector2.Lerp(Vector2.Lerp(from,b,t),Vector2.Lerp(b,to,t),t);
                        if (!Cruise(prev,p,avoidTrench:true) || (k==samples && !OpenSegment(p,c,Travel.Wheel,avoidTrench:true))) break;
                        curves.Add(p);
                        prev=p;
                    }
                    if (curves.Count==mark+samples+1) break;
                    curves.RemoveRange(mark,curves.Count-mark);
                }
                if (curves.Count==mark) curves.Add(b);
            }
            curves.Add(path[path.Count-1]);
            path.Clear();
            path.AddRange(curves);
        }

        // Reserve some braking for the last few metres. The extra distance
        // grows linearly with speed, so deceleration eases off near rest.
        const float Feather=.45f, Service=.86f;
        internal static float StoppingDistance(float speed,float brake) =>
            speed*(speed+2*Feather)/(2*brake*Service)+.025f;

        internal static float StopSpeed(float distance,float brake,float limit)
        {
            float stop=Mathf.Max(.1f,Mathf.Sqrt(Feather*Feather+2*brake*Service*Mathf.Max(0,distance))-Feather);
            // Blend from cruise into braking without exceeding either speed.
            const float band=.6f;
            float overlap=limit<band ? 0 : Mathf.Max(0,band-Mathf.Abs(limit-stop));
            return Mathf.Min(limit,stop)-overlap*overlap/(4*band);
        }

        // Brake for the most restrictive upcoming corner, including a stop
        // at the destination. The route is in metres; speeds are metres/sec.
        internal float RoadSpeed(List<Vector2> path,int cursor,Vector2 at,float cruise,float brake,float lateral,
            Laws.GroundPace travel,bool stopHere=false,float? firstLength=null,Vector2? straight=null)
        {
            float limit2=cruise*cruise, distance=0, horizon=StoppingDistance(cruise,brake)+2;
            // Look ahead one vehicle length. Apply the same braking curve
            // as for corners, so the front axle reaches rough ground slowly.
            var leg=(straight ?? path[cursor])-at;
            Debug.Assert(!firstLength.HasValue || firstLength.Value==leg.magnitude);
            float length=firstLength ?? leg.magnitude;
            var heading=length>0 ? leg/length : Vector2.zero;
            float spacing=Mathf.Min(6,length)/3;
            var step=length>6 ? leg*(2/length) : leg/3;
            for (int i=0;i<=3;i++)
            {
                int cell=Cell(at+step*i);
                int ground=blocked[cell];
                float cap=travel.Limit(GroundAt(cell),heading,Road(cell),cruise);
                if ((ground&Ditch)!=0) cap=Mathf.Min(cap,2.4f);
                limit2=Mathf.Min(limit2,cap*cap+2*brake*Service*Mathf.Max(0,spacing*i-2));
                if ((ground&Ditch)!=0) break;
            }
            if (straight.HasValue) return StopSpeed(length-.025f,brake,Mathf.Sqrt(limit2));
            for (int i=cursor;i<path.Count && i<cursor+18;i++)
            {
                distance+=length;
                if (distance>horizon) break;
                if (stopHere || i+1==path.Count)
                    return StopSpeed(distance-.025f,brake,Mathf.Sqrt(limit2));
                var next=path[i+1]-path[i];
                float nextLength=next.magnitude;
                float turn=((length>1e-5f ? leg/length : Vector2.zero)-
                    (nextLength>1e-5f ? next/nextLength : Vector2.zero)).magnitude;
                float span=i==cursor && i>0 ? (path[i]-path[i-1]).magnitude : length;
                float radius=Mathf.Min(5,(span+nextLength)*.5f)/Mathf.Max(.01f,turn);
                float exit2=turn>1.05f ? .45f*.45f : lateral*radius;
                leg=next;
                length=nextLength;
                float room=Mathf.Max(0,distance-.08f);
                limit2=Mathf.Min(limit2,exit2+2*brake*Service*room);
            }
            return Mathf.Max(.16f,Mathf.Sqrt(limit2));
        }

        void Smooth(Vector2 p, Travel mode, List<Vector2> path,KnownFire fire,Laws.GroundPace travel)
        {
            int written = 0, first = 0;
            while (first < path.Count)
            {
                int next = first;
                float way=Cost(p,path[first]);
                while (next+1 < path.Count)
                {
                    var bend=path[next];
                    var to=path[next+1];
                    // In a narrow lane the start or stop cell centre can force
                    // a reversal. Keep real bends until both shoulders clear.
                    bool endpoint=next==0 || next+2==path.Count && Cell(bend)==Cell(to);
                    bool backtrack=endpoint && Vector2.Dot(bend-p,to-bend)<=0;
                    bool clear=backtrack ? OpenSegment(p,to,mode,avoidTrench:true,tracked:travel.Tracked) : Cruise(p,to,mode,avoidTrench:true,tracked:travel.Tracked);
                    if (!clear) break;
                    // A short cut can leave cover or go straight back up the bank.
                    float direct=Cost(p,to);
                    if (direct>way+Cost(bend,to) && (fire!=null || (to-p).sqrMagnitude>=Near*Near ||
                        direct>(to-p).magnitude*travel.OffRoad/100)) break;
                    way=direct;
                    ++next;
                }
                p = path[next];
                path[written++] = p;
                first = next+1;
            }
            path.RemoveRange(written,path.Count-written);
            float Cost(Vector2 a,Vector2 b) => fire?.Way(a,b) ?? Ride(a,b,travel);
        }

        // The bends still lie on the middles of cells, which puts a kink of a metre into a straight road. Pull it taut between
        // its ends, as a line round the corners themselves, wherever that costs no more.
        // Only for tracks: wheels need the width of a bend to come round.
        void Tauten(Vector2 start,List<Vector2> path,KnownFire fire,Laws.GroundPace travel)
        {
            for (int pass=0;pass<4;pass++)
            {
                bool moved=false;
                for (int i=0;i+1<path.Count;i++)
                {
                    Vector2 a=i==0 ? start : path[i-1], b=path[i], c=path[i+1];
                    var pull=Battlefield.NearestOnLine(b,a,c)-b;
                    if (pull.sqrMagnitude<.05f*.05f) continue;
                    float way=Cost(a,b)+Cost(b,c);
                    for (float share=1;share>.1f;share*=.5f)
                    {
                        var to=b+pull*share;
                        if (!Cruise(a,to,avoidTrench:true,tracked:true) || !Cruise(to,c,avoidTrench:true,tracked:true) || Cost(a,to)+Cost(to,c)>way) continue;
                        moved=true;
                        if (share==1) path.RemoveAt(i--);
                        else path[i]=to;
                        break;
                    }
                }
                if (!moved) return;
            }
            float Cost(Vector2 a,Vector2 b) => fire?.Way(a,b) ?? Ride(a,b,travel);
        }

        // Connectivity and a coarse map of distances for one travel mode, kept
        // in eight-metre blocks. Each block is split into pieces: the open
        // ground in it that joins up four ways, as the search moves. Pieces
        // touching across a block edge are joined. Two points connect when their
        // pieces do, without flooding the whole field after each new obstacle.
        // Split only blocks whose ground or crossing cost can have changed.
        // Each horizontal pair contributes at most one component. A checkerboard
        // reaches the bound, including the last cell at the north-east corner.
        const int Side = 8, Parts = Side*Side/2;
        readonly int Across, Down, Blocks;
        // Only follow an offset when the corresponding edge mask is nonzero;
        // Join never links across the edge of the map.
        readonly int[] neighbour;

        int BlockOf(int cell) => BlockOf(cell%Width,cell/Width);
        int BlockOf(int x,int y) => y/Side*Across+x/Side;

        // Most blocks have one piece. Put those first pieces side by side
        // so long routes read consecutive weights, links and search records.
        int Piece(int block,int slot) => block+slot*Blocks;
        int PieceBlock(int node) => node<Blocks ? node : node%Blocks;

        // The block next to `b` going east, north, west or south (0-3), or -1 at the edge.
        int Beside(int b, int dir) => dir switch
        {
            0 => b%Across < Across-1 ? b+1 : -1,
            1 => b/Across < Down-1 ? b+Across : -1,
            2 => b%Across > 0 ? b-1 : -1,
            _ => b/Across > 0 ? b-Across : -1,
        };

        sealed class Pieces
        {
            readonly Routes grid;
            readonly byte[] blocked;
            readonly int mask;
            // Each open cell's piece within its block, from 1; 0 when blocked.
            readonly byte[] part;
            readonly byte[] parts;
            // Per piece and direction, the pieces it touches in that neighbouring block, as bits.
            internal uint[] touch;
            // Almost every block has just one piece. Cache its four two-hop
            // masks together, in the same order the guide visits them.
            uint[] corners;
            bool[] cornersReady;
            int[] area;
            // Same piece bits as touch. A detour can visit a subset of the
            // graph without overwriting the permanent area labels.
            readonly uint[] visited;
            // What crossing each piece costs against open ground, in percent:
            // wheels pay for every cell beside a wall or fence (see Tight).
            internal byte[] weight;
            readonly int[] size = new int[Parts], tight = new int[Parts];
            readonly uint[] edge = new uint[Parts];
            readonly bool[] marked;
            readonly List<int> dirty;
            internal int DirtyCells => dirty.Count*Side*Side;
            int[] stack;

            // Keep the slot-major search IDs and tie order, but store links and labels only
            // for splits that occur. An ordinary block still indexes its first piece directly.
            [LanLocal("Storage offsets for the derived route graph")] int[] splits;
            [LanLocal("Size of the derived route graph")] int records;
            internal int Record(int node) => node<grid.Blocks ? node : splits[node-grid.Blocks];

            void Reserve(int slots)
            {
                Array.Resize(ref weight,grid.Blocks*slots);
                Array.Resize(ref splits,grid.Blocks*(slots-1));
            }

            void Storage(int count)
            {
                Array.Resize(ref touch,count*4);
                Array.Resize(ref area,count);
                Array.Resize(ref stack,count);
            }

            internal Pieces(Routes grid,int mask,Pieces source)
            {
                this.grid=grid;
                blocked=grid.blocked;
                part=new byte[blocked.Length];
                parts=new byte[grid.Blocks];
                Reserve(source==null ? 1 : source.weight.Length/grid.Blocks);
                records=source?.records ?? grid.Blocks;
                Storage(records);
                corners=new uint[(grid.Blocks+1)*4];
                cornersReady=new bool[grid.Blocks];
                visited=new uint[grid.Blocks];
                marked=new bool[grid.Blocks];
                dirty=new(grid.Blocks);
                this.mask = mask;
                if (source==null)
                {
                    for (int b = 0; b < grid.Blocks; ++b) { marked[b] = true; dirty.Add(b); }
                    return;
                }
                // Prepare has already labelled both layers. Scratch and lazy corner caches start empty.
                source.splits.CopyTo(splits,0);
                source.part.CopyTo(part,0);
                source.parts.CopyTo(parts,0);
                Array.Copy(source.touch,touch,touch.Length);
                Array.Copy(source.area,area,area.Length);
                source.weight.CopyTo(weight,0);
            }

            // The same ground for somebody who reads it on another thread. Only the corners are worked out on first use.
            internal Pieces Twin(Pieces last)
            {
                var twin=(Pieces)MemberwiseClone();
                (twin.corners,twin.cornersReady)=last==null ? (new uint[corners.Length],new bool[cornersReady.Length]) :
                    (last.corners,last.cornersReady);
                corners.CopyTo(twin.corners,0);
                cornersReady.CopyTo(twin.cornersReady,0);
                return twin;
            }

            internal void Touch(int cell)
            {
                if (dirty.Count==grid.Blocks) return;
                int b=grid.BlockOf(cell);
                Mark(b);
                // Tight reads the four adjacent cells, even across a block
                // edge. Refresh those wheel costs on both edits and undo.
                if (mask!=(int)Travel.Wheel) return;
                int x=cell%Side, y=cell/grid.Width%Side;
                if (x==0) Mark(grid.Beside(b,2));
                if (x==Side-1) Mark(grid.Beside(b,0));
                if (y==0) Mark(grid.Beside(b,3));
                if (y==Side-1) Mark(grid.Beside(b,1));
            }

            void Mark(int b)
            {
                if (b<0 || marked[b]) return;
                marked[b]=true;
                dirty.Add(b);
            }

            internal int Node(int cell) => grid.Piece(grid.BlockOf(cell),part[cell]-1);
            internal int OpenNode(int cell,int x,int y)
            {
                int slot=part[cell]-1;
                return slot<0 ? -1 : grid.Piece(grid.BlockOf(x,y),slot);
            }
            internal int Area(int cell) => part[cell] == 0 ? 0 : area[Record(Node(cell))];
            internal int Area(int cell,int x,int y)
            {
                int node=OpenNode(cell,x,y);
                return node<0 ? 0 : area[Record(node)];
            }

            internal void Refresh() => Rebuild(checkAreas:true);

            internal bool Rebuild(bool checkAreas,bool keepForUndo=false)
            {
                if (dirty.Count == 0) return true;
                // Only compare labels if the graph still has the same nodes.
                bool keepLabels=checkAreas;
                foreach (int b in dirty)
                {
                    int before=parts[b];
                    Split(b);
                    keepLabels &= before==parts[b];
                }
                foreach (int b in dirty)
                {
                    // Join writes both sides. A marked neighbour still has
                    // its turn to come, so leave that edge to it.
                    for (int dir = 0; dir < 4; ++dir)
                    {
                        int other=grid.Beside(b,dir);
                        if (other>=0 && !marked[other]) Join(b,dir,other,ref keepLabels);
                    }
                    // A changed block can be the start, middle or end of
                    // a diagonal, including while a truck reserves ground.
                    int x=b%grid.Across, y=b/grid.Across;
                    for (int j=y>0 ? y-1 : y;j<=y+1 && j<grid.Down;j++)
                    for (int i=x>0 ? x-1 : x;i<=x+1 && i<grid.Across;i++)
                        cornersReady[j*grid.Across+i]=false;
                    marked[b] = false;
                }
                // Undo touches exactly these blocks, including neighbouring
                // wheel clearance. Don't rediscover them one cell at a time.
                if (keepForUndo)
                    foreach (int b in dirty) marked[b]=true;
                else
                {
                    if (checkAreas && !keepLabels)
                    {
                        long start=Timings.Now;
                        if (!LabelEdit()) Label();
                        Timings.Lap(Timings.Part.RouteLabel,start);
                    }
                    dirty.Clear();
                }
                return keepLabels;
            }

            // A clear block has flat cost unless wheels have an obstacle across an edge.
            bool OpenBlock(int first,int x,int y)
            {
                if (!grid.ClearBlock(first,mask,out ulong flags)) return false;
                if (mask!=(int)Travel.Wheel) return true;
                int width=grid.Width;
                if (x==0 || y==0 || x+Side==width || y+Side==grid.Height) return false;
                ulong ends=BinaryPrimitives.ReadUInt64LittleEndian(blocked.AsSpan(first-width)) |
                    BinaryPrimitives.ReadUInt64LittleEndian(blocked.AsSpan(first+Side*width));
                if ((ends&(Lanes*(uint)Travel.Wheel))!=0) return false;
                for (int i=first;i<first+Side*width;i+=width)
                    if (((blocked[i-1]|blocked[i+Side])&mask)!=0) return false;
                // Undo a detour's old clearance costs without losing slope,
                // trench, wall or other terrain bits sharing the same bytes.
                const ulong tightBits=Lanes*TightWheel;
                if ((flags&tightBits)!=0)
                    for (int i=first;i<first+Side*width;i+=width)
                    {
                        var row=blocked.AsSpan(i);
                        BinaryPrimitives.WriteUInt64LittleEndian(row,BinaryPrimitives.ReadUInt64LittleEndian(row)&~tightBits);
                    }
                return true;
            }

            void Split(int b)
            {
                int x0 = b%grid.Across*Side, y0 = b/grid.Across*Side, n = 0;
                int width=grid.Width, secondRow=(y0+1)*width, lastRow=(y0+Side-1)*width;
                int first=y0*width+x0;
                bool open=OpenBlock(first,x0,y0);
                for (int i=first;i<first+Side*width;i+=width)
                    BinaryPrimitives.WriteUInt64LittleEndian(part.AsSpan(i),open ? Lanes : 0);
                if (open)
                {
                    parts[b]=1;
                    weight[b]=100;
                    return;
                }
                for (int y = y0; y < y0+Side; ++y)
                for (int x = x0; x < x0+Side; ++x)
                {
                    int seed = x+y*grid.Width;
                    if (part[seed] != 0 || (blocked[seed] & mask) != 0) continue;
                    byte id = (byte)++n;
                    int top = 0;
                    stack[top++] = seed;
                    part[seed] = id;
                    while (top > 0)
                    {
                        int here=stack[--top], column=here%Side;
                        if (column>0) Visit(here-1);
                        if (column<Side-1) Visit(here+1);
                        if (here>=secondRow) Visit(here-width);
                        if (here<lastRow) Visit(here+width);
                    }
                    void Visit(int next)
                    {
                        if (part[next] != 0 || (blocked[next] & mask) != 0) return;
                        part[next] = id;
                        stack[top++] = next;
                    }
                }
                parts[b] = (byte)n;
                if (n*grid.Blocks>weight.Length) Reserve(Mathf.NextPowerOfTwo(n));
                for (int k=1;k<n;k++)
                {
                    ref int at=ref splits[grid.Piece(b,k-1)];
                    if (at!=0) continue;
                    if (records==area.Length) Storage(records+records/4);
                    at=records++;
                }
                for (int k = 0; k < parts[b]; ++k) { size[k] = tight[k] = 0; weight[grid.Piece(b,k)] = 100; }
                if (mask != (int)Travel.Wheel) return;
                for (int y = y0; y < y0+Side; ++y)
                for (int x = x0; x < x0+Side; ++x)
                {
                    int cell = x+y*grid.Width, k = part[cell]-1;
                    if (k < 0) continue;
                    ++size[k];
                    // Touch also dirties neighbours across block edges, including
                    // detour undo. Keep the same four-cell test for the fine search.
                    if (grid.Tight(cell,x))
                    {
                        ++tight[k];
                        blocked[cell]|=TightWheel;
                    }
                    else blocked[cell]&=unchecked((byte)~TightWheel);
                }
                for (int k = 0; k < parts[b]; ++k) weight[grid.Piece(b,k)] = (byte)(100+70*tight[k]/Mathf.Max(1,size[k]));
            }

            void Join(int b,int dir,int other,ref bool keepLabels)
            {
                int back = (dir+2)%4;
                bool single=parts[b]==1 && parts[other]==1;
                // Compare the replacement edges to the old graph before publishing.
                for (int k = 0; k < parts[b]; ++k) edge[k] = 0;
                for (int k = 0; k < parts[other]; ++k) touch[Record(grid.Piece(other,k))*4+back] = 0;
                int width=grid.Width;
                int step=(dir&1)==0 ? width : 1;
                int offset=dir switch { 0 => 1, 1 => width, 2 => -1, _ => -width };
                int here=(b%grid.Across+b/grid.Across*width)*Side;
                if (dir==0) here+=Side-1;
                if (dir==1) here+=(Side-1)*width;
                for (int i=0;i<Side;i++,here+=step)
                {
                    int from=part[here]-1, to=part[here+offset]-1;
                    if (from<0 || to<0) continue;
                    edge[from]|=1u<<to;
                    touch[Record(grid.Piece(other,to))*4+back]|=1u<<from;
                    if (single) break;
                }
                for (int k = 0; k < parts[b]; ++k)
                {
                    int node=grid.Piece(b,k);
                    ref uint links=ref touch[Record(node)*4+dir];
                    if (keepLabels && links!=edge[k])
                        keepLabels=SameAreas(node,dir,other,links,edge[k]);
                    links=edge[k];
                }
            }

            // Prove each edge edit in sequence. A bypass can use a later edge:
            // removing that edge must itself preserve connectivity or force Label.
            bool SameAreas(int node,int dir,int other,uint before,uint after)
            {
                int left=(dir+1)&3, right=(dir+3)&3;
                uint bits=before^after;
                for (int j=0;bits!=0;++j,bits>>=1)
                {
                    if ((bits&1)==0) continue;
                    int next=grid.Piece(other,j);
                    if (area[Record(node)]!=area[Record(next)]) return false;
                    if ((after & (1u<<j))!=0) continue;
                    // A lost link needs a path around either side of this block
                    // edge, meeting in the same piece of the opposite corner.
                    if ((Through(node,left,dir) & touch[Record(next)*4+left])==0 &&
                        (Through(node,right,dir) & touch[Record(next)*4+right])==0) return false;
                }
                return true;
            }

            uint Through(int node,int first,int second)
            {
                uint bits=touch[Record(node)*4+first];
                if (bits==0) return 0;
                int other=grid.PieceBlock(node)+grid.neighbour[first];
                if (bits==1) return touch[other*4+second];
                uint reach=0;
                for (int j=0;bits!=0;++j,bits>>=1)
                    if ((bits&1)!=0) reach|=touch[Record(grid.Piece(other,j))*4+second];
                return reach;
            }

            internal ReadOnlySpan<uint> Diagonals(int node)
            {
                // Secondary pieces share one scratch row, consumed before the next guide pop.
                int block=Math.Min(node,grid.Blocks);
                var row=corners.AsSpan(block*4,4);
                if (block==grid.Blocks || !cornersReady[block])
                {
                    for (int x=0;x<=2;x+=2)
                    for (int y=1;y<=3;y+=2)
                        row[x+y/2]=Through(node,x,y)|Through(node,y,x);
                    if (block<grid.Blocks) cornersReady[block]=true;
                }
                return row;
            }

            // Every path through an edit enters and leaves through unchanged blocks.
            // Reuse their common label only if a local flood still joins the whole patch.
            bool LabelEdit()
            {
                int across=grid.Across, down=grid.Down;
                if (dirty.Count==grid.Blocks) return false;
                int left=across, right=0, bottom=down, top=0;
                foreach (int b in dirty)
                {
                    int y=b/across, x=b-y*across;
                    left=Math.Min(left,x-1);
                    right=Math.Max(right,x+1);
                    bottom=Math.Min(bottom,y-1);
                    top=Math.Max(top,y+1);
                }
                // Leave a guard row outside the unchanged rim. Widely scattered
                // edits are cheaper to label once than to try twice.
                if (left<1 || bottom<1 || right>=across-1 || top>=down-1 ||
                    (right-left+1)*(top-bottom+1)>grid.Blocks/4) return false;
                int seed=-1, label=0;
                for (int y=bottom-1;y<=top+1;y++)
                for (int x=left-1;x<=right+1;x++)
                {
                    int b=y*across+x;
                    if (x<left || x>right || y<bottom || y>top)
                    {
                        visited[b]=uint.MaxValue;
                        continue;
                    }
                    visited[b]=0;
                    if (x!=left && x!=right && y!=bottom && y!=top) continue;
                    for (int k=0;k<parts[b];k++)
                    {
                        int node=grid.Piece(b,k);
                        if (seed<0) { seed=node; label=area[Record(node)]; }
                        else if (area[Record(node)]!=label) return false;
                    }
                }
                if (seed<0) return false;
                Debug.Assert(label>0);
                Flood(seed,label,-1);
                for (int y=bottom;y<=top;y++)
                for (int b=y*across+left;b<=y*across+right;b++)
                    if (visited[b]!=(1UL<<parts[b])-1) return false;
                return true;
            }

            // Number the connected areas, piece by piece.
            void Label()
            {
                // Every open piece gets a new label. Area ignores closed cells.
                System.Array.Clear(visited,0,visited.Length);
                int label = 0;
                for (int b = 0; b < grid.Blocks; ++b)
                {
                    int count=parts[b];
                    if (visited[b]==(1UL<<count)-1) continue;
                    for (int k=0;k<count;++k)
                        if ((visited[b] & (1u<<k))==0) Flood(grid.Piece(b,k),++label,-1);
                }
            }

            bool Visited(int node) => (visited[grid.PieceBlock(node)] & (1u << (node/grid.Blocks)))!=0;

            internal bool Connected(ReadOnlySpan<int> starts,ReadOnlySpan<int> ends,bool flood,out int first,out int last)
            {
                first=last=-1;
                if (ends.IsEmpty) return false;
                int target=-1;
                if (flood)
                {
                    System.Array.Clear(visited,0,visited.Length);
                    target=Node(ends[0]);
                }
                foreach (int start in starts)
                {
                    int home=0;
                    // A failed flood already checked every anchor in that component.
                    if (flood)
                    {
                        int node=Node(start);
                        if (Visited(node)) continue;
                        Flood(node,0,target);
                    }
                    else home=Area(start);
                    foreach (int end in ends)
                    {
                        if (flood ? !Visited(Node(end)) : home!=Area(end)) continue;
                        first=start;
                        last=end;
                        return true;
                    }
                }
                return false;
            }

            void Flood(int seed,int label,int target)
            {
                visited[grid.PieceBlock(seed)] |= 1u << (seed/grid.Blocks);
                if (seed==target) return;
                int top = 0, goal = grid.PieceBlock(target);
                int across=grid.Across, goalX=goal%across, goalY=goal/across;
                stack[top++] = seed;
                while (top > 0)
                {
                    int node = stack[--top], block = grid.PieceBlock(node);
                    int lastDir = 3;
                    if (target < 0)
                    {
                        area[Record(node)]=label;
                        // Across open ground each edge leads only to the first piece.
                        // Keep east, north, west, south stack order even on this fast path.
                        int edge=Record(node)*4;
                        if (touch[edge]==1 && touch[edge+1]==1 && touch[edge+2]==1 && touch[edge+3]==1)
                        {
                            PushFirst(block+1);
                            PushFirst(block+across);
                            PushFirst(block-1);
                            PushFirst(block-across);
                            continue;
                        }
                    }
                    else
                    {
                        // Push the direction toward the goal last so it comes
                        // off the stack first. All other exits stay available.
                        int row=block/across;
                        int dx=goalX-(block-row*across), dy=goalY-row;
                        lastDir = Mathf.Abs(dx) > Mathf.Abs(dy) ? (dx > 0 ? 0 : 2) : (dy > 0 ? 1 : 3);
                    }
                    for (int i = 3; i >= 0; --i)
                    {
                        int dir = (lastDir-i)&3;
                        uint bits = touch[Record(node)*4+dir];
                        if (bits == 0) continue;
                        int other = block+grid.neighbour[dir];
                        ref uint seen = ref visited[other];
                        bits &= ~seen;
                        if (bits == 0) continue;
                        seen |= bits;
                        if (bits==1)
                        {
                            if (other==target) return;
                            stack[top++]=other;
                            continue;
                        }
                        for (int j = 0; bits != 0; ++j, bits >>= 1)
                            if ((bits & 1) != 0)
                            {
                                int next=grid.Piece(other,j);
                                if (next==target) return;
                                stack[top++] = next;
                            }
                    }
                }

                void PushFirst(int block)
                {
                    ref uint seen=ref visited[block];
                    if ((seen&1)!=0) return;
                    seen|=1;
                    stack[top++]=block;
                }
            }
        }

        // Both searches compare ranks at every heap level. Keep a rank with
        // its heap entry, and the four fields read together with each node.
        // A rank's lower half settles which of two equally good places goes first.
        internal sealed class SearchHeap
        {
            public struct Node
            {
                public int Cell, Slot, Cost, Parent;
            }
            // Only allocate rows of positions reached by the largest search, then reuse them.
            const int Page=256;
            int[] positions=new int[Page+1];
            [LanLocal("Scratch offsets into the route search")] int[] offsets;
            [LanLocal("Used prefix of route search scratch")] int end;
            Node[] nodes;
            (int index,long rank)[] heap;
            int used;
            public int Open;

            public SearchHeap(int size)
            {
                offsets=new int[(size+Page-1)/Page];
                nodes=new Node[Math.Min(16384,size)];
                heap=new (int,long)[Math.Min(4096,size)+1];
            }

            // Only the current search owns the dense prefix. Check the back-reference
            // so stale positions need no district-wide clear between searches.
            public void Begin(int capacity=0)
            {
                if (capacity>offsets.Length*Page) Array.Resize(ref offsets,(capacity+Page-1)/Page);
                used=Open=end=0;
            }

            int Index(int cell) => positions[offsets[cell/Page]+1+cell%Page];
            public Node this[int cell] => nodes[Index(cell)];
            public bool TryGet(int cell,out Node node)
            {
                int index=Index(cell);
                node=nodes[index];
                return index<used && node.Cell==cell;
            }

            public long Rank(int slot) => heap[slot].rank;

            // How many places it has come across so far.
            public int Touched => used;

            public void Push(int cell,int parent,int cost,long rank,int slot=0)
            {
                int index;
                if (slot==0)
                {
                    int page=cell/Page;
                    ref int offset=ref offsets[page];
                    if (offset>=end || positions[offset]!=page)
                    {
                        if (end==positions.Length) Array.Resize(ref positions,end*2);
                        offset=end;
                        positions[end]=page;
                        end+=Page+1;
                    }
                    if (used==nodes.Length) Array.Resize(ref nodes,used*2);
                    positions[offset+1+cell%Page]=index=used++;
                    slot=++Open;
                    if (slot==heap.Length) Array.Resize(ref heap,slot*2);
                }
                else index=heap[slot].index;
                while (slot>1)
                {
                    var above=heap[slot/2];
                    if (above.rank<=rank) break;
                    heap[slot]=above;
                    nodes[above.index].Slot=slot;
                    slot/=2;
                }
                heap[slot]=(index,rank);
                nodes[index]=new Node { Cell=cell, Slot=slot, Cost=cost, Parent=parent };
            }

            public Node Pop(out int rank)
            {
                int index=heap[1].index;
                rank=(int)(heap[1].rank>>32);
                var last=heap[Open--];
                nodes[index].Slot=-1;
                if (Open==0) return nodes[index];
                int slot=1;
                while (slot*2<=Open)
                {
                    int child=slot*2;
                    var below=heap[child];
                    if (child<Open)
                    {
                        var right=heap[child+1];
                        if (right.rank<below.rank) { below=right; ++child; }
                    }
                    if (below.rank>=last.rank) break;
                    heap[slot]=below;
                    nodes[below.index].Slot=slot;
                    slot=child;
                }
                heap[slot]=last;
                nodes[last.index].Slot=slot;
                return nodes[index];
            }
        }

        sealed class Frontier
        {
            public readonly SearchHeap Cells;
            readonly Routes grid;

            internal Frontier(Routes grid,int guideSize)
            {
                this.grid=grid;
                Cells=new(grid.blocked.Length);
                // Battlefield already split the ground into connected pieces.
                guide=new(guideSize);
                along=new int[grid.Blocks];
            }

            public int Revision, First, Target, EstimateAtStart;
            public Vector2 Start, End;
            public bool Paused, Reached, Guided;
            internal TrackFit Bend;
            internal int GuideOpen => guide.Open;
            public KnownFire Fire;
            // The road without a thought for the fire, while one round it is being looked for.
            public readonly List<Vector2> Shortest=new();

            // What a metre off the road costs whoever is looking, in percent of one on it.
            [LanLocal("Rebuilt from the route request. Paused walks use the foot curve and danger searches use the chassis rating.")]
            Laws.GroundPace travel;
            [LanLocal("Prices of that request's hull, worked out again from the ground")] ushort[] prices;
            int offRoad => travel.OffRoad;

            public void Begin(int revision,Vector2 start,Vector2 end,int first,int target,Laws.GroundPace travel)
            {
                this.travel=travel;
                prices=travel.HasChassis ? grid.GuidePrices(travel) : null;
                Cells.Begin();
                Revision = revision;
                Start = start;
                End = end;
                First = first;
                Target = target;
                Paused = true;
                Reached = false;
                startX = first % grid.Width * 2;
                startY = first / grid.Width * 2;
                targetX = target % grid.Width * 2;
                targetY = target / grid.Width * 2;
            }

            // Many ways are equally long. Of two equally good places the one nearest
            // the straight line to the target goes first, then the one on its left:
            // no side of the map is favoured, and the way needs less straightening.
            public long Rank(int rank, int x, int y)
            {
                int off=(x-startX)*(targetY-startY)-(y-startY)*(targetX-startX);
                return (long)rank<<32 | (uint)(off<<1^off>>31);
            }

            // A search over pieces from the target towards the start: for every
            // piece it settles, the way round obstacles to the target and the piece
            // that way goes through next. Each piece stands at its block's centre,
            // the target's at the target. It stops a block past the start: the cell
            // search stays near that way, and further pieces are only bounded.
            // Begun at the start it is the same with both ends exchanged.
            // Places count in half cells, as a block's centre lies between its cells.
            readonly SearchHeap guide;
            int startX, startY, targetX, targetY;
            int guideFloor, guideTarget;
            Pieces guideLayer;

            static int Distance(int x, int y, int toX, int toY) => Octile(Mathf.Abs(x-toX),Mathf.Abs(y-toY))/2;

            void Anchor(int node, out int x, out int y)
            {
                if (node == guideTarget)
                {
                    x = targetX;
                    y = targetY;
                    return;
                }
                int b = grid.PieceBlock(node);
                int row=b/grid.Across;
                x = (b-row*grid.Across)*Side*2 + Side-1;
                y = row*Side*2 + Side-1;
            }

            int guideStart, guideStop;
            bool onward;
            int cachedPiece, exitX, exitY, exitCost, exitWeight;
            public void BeginGuide(Pieces layer, int first, int target,bool onward)
            {
                this.onward=onward;
                if (onward) (first,startX,startY,target,targetX,targetY)=(target,targetX,targetY,first,startX,startY);
                guideLayer = layer;
                cachedPiece=-1;
                guide.Begin(layer.weight.Length);
                guideTarget = layer.Node(target);
                guideStart = layer.Node(first);
                GuideReach(guideTarget, -1, 0, 0);
                guideStop = int.MaxValue;
                guideFloor = 0;
            }

            public bool FinishGuide(ref int spent, int limit)
            {
                if (guide.Open==0) return true;
                var layer = guideLayer;
                while (guide.Open > 0)
                {
                    if (spent >= limit) return false;
                    var current=guide.Pop(out guideFloor);
                    int node=current.Cell, traced=Fire?.Traced ?? 0;
                    ++spent;
                    if (guideFloor > guideStop)
                    {
                        guide.Open = 0;
                        break;
                    }
                    // Settle two blocks round the start as well: cells in pieces the
                    // guide never settled fall back to the straight line, and a long
                    // search would flood the ground about its start.
                    // By the roads nobody looks beside the guide's way, so there is nothing to settle.
                    if (node == guideStart) guideStop = guideFloor + (ByRoad ? 0 : Side * 20*offRoad/100);
                    int first = grid.PieceBlock(node), cost = current.Cost;
                    var diagonals=layer.Diagonals(node);
                    for (int dir = 0; dir < 8; ++dir)
                    {
                        uint bits=dir<4 ? layer.touch[layer.Record(node)*4+dir] : diagonals[dir-4];
                        if (bits == 0) continue;
                        int other = first+grid.neighbour[dir];
                        int distance=dir<4 ? Side*10 : Side*14;
                        if (bits==1)
                        {
                            // The parent has already left the heap.
                            if (other!=current.Parent) GuideReach(other,node,cost,distance);
                            continue;
                        }
                        for (int j=0;bits!=0;++j,bits>>=1)
                            if ((bits&1)!=0) GuideReach(grid.Piece(other,j),node,cost,distance);
                    }
                    if (Fire!=null) spent+=SightCost*(Fire.Traced-traced);
                }
                if (Narrow) MarkWay();
                return true;
            }

            // Round a gun the guide has weighed every way there is. The cells are only searched along its own, a block
            // to either side: somebody who has to go under fire would otherwise search the whole map for a better one. The
            // same goes for a driver who looks for roads: the guide knows what each of them is worth.
            readonly int[] along;
            int ways;

            void MarkWay()
            {
                ++ways;
                for (int node=guideStart;;node=guide[node].Parent)
                {
                    int block=grid.PieceBlock(node), row=block/grid.Across, column=block-row*grid.Across;
                    for (int y=Math.Max(0,row-1);y<=Math.Min(grid.Down-1,row+1);y++)
                    for (int x=Math.Max(0,column-1);x<=Math.Min(grid.Across-1,column+1);x++) along[y*grid.Across+x]=ways;
                    if (node==guideTarget) return;
                }
            }

            // What the guide found the whole way to cost, or nothing if it never got there.
            public int WayGuided => guide.TryGet(guideStart,out var record) && record.Slot<0 ? record.Cost : 0;

            bool ByRoad => Fire==null && offRoad>100;
            // Whether the cells are only searched along the guide's way, and whether this one lies there.
            public bool Narrow => Fire!=null || ByRoad && WayGuided!=0;
            public bool Along(int x,int y) => along[y/Side*grid.Across+x/Side]==ways;

            // What crossing a piece costs on the way to the next one, in percent of open and quiet ground.
            int Weight(int node,int next)
            {
                Anchor(node,out int x,out int y);
                int tx=x, ty=y;
                if (next>=0) Anchor(next,out tx,out ty);
                int dx=onward ? x-tx : tx-x, dy=onward ? y-ty : ty-y;
                // Sample the block in the direction of travel, even when searching backwards.
                int block=grid.PieceBlock(node);
                // A walker can skirt a bank inside a block. As with exposure to fire,
                // charge the slope on his actual metre steps, not across the whole block.
                int ground=Fire==null && travel.HasChassis ? grid.GuideGround(block,travel,dx,dy,prices) : grid.Ground(block,offRoad);
                int weight=guideLayer.weight[node]*ground/100;
                return Fire==null ? weight : weight*Fire.Across(x/2,y/2,dx,dy)/100;
            }

            // At least what is left from there to where the guide is going, in half cells: whoever is off the road has to get
            // to one, and from one at the other end. By road a twentieth more finds as good a way with a third fewer pieces.
            int Ahead(int x,int y)
            {
                int ahead=Distance(x,y,startX,startY);
                if (!ByRoad) return Fire==null ? ahead : ahead*3/2;
                int off=grid.ToRoad[y/2*grid.Width+x/2]+grid.ToRoad[startY/2*grid.Width+startX/2];
                return (ahead+Math.Min(ahead,off)*(offRoad-100)/100)*21/20;
            }

            void GuideReach(int node, int from, int cost, int distance)
            {
                bool seen=guide.TryGet(node,out var record);
                // All piece weights are at least 100%. Only the first hop
                // uses an off-centre anchor and can be shorter than distance.
                if (seen && (record.Slot<0 || from!=guideTarget && cost+distance>=record.Cost)) return;
                // Centres are exactly one block apart except at the target,
                // anchored to the requested cell rather than its block centre.
                if (from == guideTarget)
                {
                    Anchor(node,out int nx,out int ny);
                    distance=Distance(nx,ny,targetX,targetY);
                }
                // Level ground is the least this step can cost, so most ways that are no better drop out before the slope is read.
                // Round a gun every step also traces its fire, and that is charged to the tick.
                if (seen && Fire==null && cost+distance*(guideLayer.weight[node]*grid.Ground(grid.PieceBlock(node),offRoad)/100)/100>=record.Cost) return;
                cost+=distance*Weight(node,from)/100;
                if (seen)
                {
                    if (cost<record.Cost)
                        guide.Push(node,from,cost,guide.Rank(record.Slot)+((long)(cost-record.Cost)<<32),record.Slot);
                    return;
                }
                Anchor(node, out int x, out int y);
                guide.Push(node,from,cost,Rank(cost+Ahead(x,y),x,y));
            }

            // The cell search's estimate of the way on from a cell: through the
            // piece the guide's way leaves its piece by, or, where the guide did not
            // settle, at least what it had reached less the way back to the start.
            public int Estimate(int cell, int x, int y, int tx, int ty)
            {
                int direct = Octile(Mathf.Abs(tx - x), Mathf.Abs(ty - y));
                int node=guideLayer.OpenNode(cell,x,y);
                if (node<0 || node==guideTarget && !onward) return direct*(node<0 ? offRoad : grid.Ground(grid.PieceBlock(node),offRoad))/100;
                // Settled and unsettled pieces are both final. Only the distance varies per cell.
                if (node!=cachedPiece)
                {
                    cachedPiece=node;
                    if (node==guideTarget)
                    {
                        (exitX,exitY,exitCost)=(targetX,targetY,0);
                        exitWeight=Weight(node,-1);
                    }
                    else if (guide.TryGet(node,out var record) && record.Slot<0)
                    {
                        Anchor(record.Parent,out exitX,out exitY);
                        exitCost=guide[record.Parent].Cost;
                        exitWeight=Weight(node,record.Parent);
                    }
                    else exitWeight=-1;
                }
                if (exitWeight<0)
                    return onward ? direct : Mathf.Max(direct, guideFloor - (ByRoad ? Ahead(x*2,y*2) : (Distance(x*2,y*2,startX,startY)+Side*20)*offRoad/100));
                int way=exitCost+Distance(x*2,y*2,exitX,exitY)*exitWeight/100;
                return Mathf.Max(direct,onward ? guide[guideStart].Cost-way : way);
            }
        }
    }
}
