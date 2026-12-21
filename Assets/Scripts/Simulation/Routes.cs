using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Travel : byte { Foot = 1, Wheel = 2 }

    // Single-threaded scratch space reused for every formation's search.
    public sealed class Routes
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
        const byte Ditch=16, Slope=32, Crater=64, TightWheel=128;
        const int DitchCost=50;
        const float Clearance=.64f, WallReach=Clearance+.708f;
        const int PassageReach=3;
        readonly bool[] checkPassage;
        readonly List<(Vector2 a,Vector2 b)>[] walls;
        static int GridMask(Travel mode) => mode==Travel.Foot ? (int)mode|WallCenter : (int)mode;
        readonly Dictionary<int,(ushort foot,ushort wheel)> scenery=new();
        readonly Dictionary<int,BridgeSpan> crossings=new();
        readonly bool[] bridgeBlocks;
        Frontier immediate, foot;
        Frontier Immediate => immediate ??= new Frontier(this);
        readonly int[] modeRevision = { 0, 0 };
        // Foot and wheel ground in blocks (see Pieces): which areas connect, and
        // the way round obstacles that steers a long search.
        readonly Pieces[] layers;
        int spent;
        public int Revision { get; private set; }

        public Routes(FieldSize size=default)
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
            checkPassage=new bool[Blocks];
            bridgeBlocks=new bool[Blocks];
            narrow=new ulong[Blocks];
            narrowReady=new bool[Blocks];
            walls=new List<(Vector2,Vector2)>[Blocks];
            layers=new[] { new Pieces(this,GridMask(Travel.Foot)), new Pieces(this,(int)Travel.Wheel) };
        }
        // Count cells and guide pieces, never elapsed time, so peers resume the same orders.
        public const int Budget = 16_384;
        public bool Spare => spent < Budget;
        internal bool DetourSpare => Spare;
        // One in-flight search, not a map-sized heap per walker. Previews and
        // vehicles can use the immediate frontier while this one is suspended.
        internal const int FootBudget = Budget/4;
        internal int WalkSlice => FootBudget;
        bool crowded;
        internal int FootSpent { get; private set; }
        readonly Queue<(Person walker,int request,Battlefield map)> waiting = new();
        // Warm both searches on the live field. A reachability-only map needs neither.
        internal void PrepareFoot()
        {
            _=Immediate;
            foot ??= new Frontier(this);
        }

        public void NewTick(int tick=0,int participants=0)
        {
            // Crowds affect the long-drive heuristic, not the time a walker waits.
            crowded=participants>=128;
            spent = FootSpent = 0;
            now = tick;
            Landings.Clear();
            Largest = default;
            while (waiting.Count!=0 && FootSpent<WalkSlice)
            {
                var (walker,request,map)=waiting.Peek();
                if (!walker.ResumeFoot(map,request,tick)) break;
                waiting.Dequeue();
                foot.Paused=false;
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

        internal bool ClearStrideArea(Vector2 at) => Size.Inside(at,PassageReach) &&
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

        internal void Wall(Vector2 a,Vector2 b)
        {
            // A cardinal edge can pass up to half a metre closer to a round
            // end than either centre. Diagonals require both side cells too.
            const float edge2=Clearance*Clearance+.25f;
            int lo=BlockOf(Cell(Vector2.Min(a,b)-Vector2.one*2));
            int hi=BlockOf(Cell(Vector2.Max(a,b)+Vector2.one*2));
            for (int y=lo/Across;y<=hi/Across;y++)
            for (int x=lo%Across;x<=hi%Across;x++)
            {
                int block=y*Across+x;
                bool added=false;
                for (int j=y*Side;j<(y+1)*Side;j++)
                for (int i=x*Side;i<(x+1)*Side;i++)
                {
                    int cell=j*Width+i;
                    float d=Distance2(Center(cell),a,b);
                    if (d>WallReach*WallReach) continue;
                    if (!added)
                    {
                        // The crew extends a single straight span in small
                        // increments. Keep one collision test for that span.
                        var spans=walls[block] ??= new();
                        int last=spans.Count-1;
                        if (last>=0 && spans[last].b==a &&
                            Vector2.Dot((a-spans[last].a).normalized,(b-a).normalized)>.999999f)
                            spans[last]=(spans[last].a,b);
                        else spans.Add((a,b));
                        added=true;
                    }
                    byte flags=NearWall;
                    if ((blocked[cell]&NearWall)==0) MarkPassage(i,j);
                    if (d<=edge2)
                    {
                        flags|=WallCenter;
                        if ((blocked[cell]&WallCenter)==0) layers[0].Touch(cell);
                    }
                    fixedMask[cell]|=flags;
                    blocked[cell]|=flags;
                }
            }
            ++modeRevision[0];
            ++Revision;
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

        internal void Steep(int x,int y)
        {
            int cell=y*Width+x;
            blocked[cell]|=Slope;
            fixedMask[cell]|=Slope;
        }

        // Delivery bays trucks are on their way to. A claim lapses unless its
        // truck keeps renewing it, so a wreck or a cancelled order frees the
        // bay without anyone having to remember to.
        const int BayLease=200;
        readonly List<(object truck,Vector2 bay,int until,Strip area,Vector2? turn)> claims=new(16);
        readonly Dictionary<Vector2,Vector2> faceNormals=new(64);
        int now;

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
                    if (other!=driver && area.Touches(other.At,other.Facing,WreckSize(other.Chassis)))
                    { taken=true; break; }
                foreach (var street in Streets)
                    if (street!=driver && street.StreetBlocks(stop,area.Axis,area.Half)) { taken=true; break; }
                if (taken || game!=null && !game.ApronClear(assigned,stop) ||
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
        bool ClearWalls(int cell,Vector2 a,Vector2 b,ref int last)
        {
            int block=BlockOf(cell);
            if (block==last) return true;
            last=block;
            var normal=Vector2.Perpendicular(b-a);
            foreach (var wall in walls[block])
            {
                var across=Vector2.Perpendicular(wall.b-wall.a);
                if (Vector2.Dot(a-wall.a,across)*Vector2.Dot(b-wall.a,across)<0 &&
                    Vector2.Dot(wall.a-a,normal)*Vector2.Dot(wall.b-a,normal)<0) return false;
                if (Distance2(a,wall.a,wall.b)<Clearance*Clearance ||
                    Distance2(b,wall.a,wall.b)<Clearance*Clearance ||
                    Distance2(wall.a,a,b)<Clearance*Clearance ||
                    Distance2(wall.b,a,b)<Clearance*Clearance) return false;
            }
            return true;
        }

        // Supercover grid traversal. A swept segment cannot skip a one-cell
        // obstacle or squeeze diagonally through a closed corner.
        public bool OpenSegment(Vector2 a, Vector2 b, Travel mode,bool avoidTrench=false)
        {
            int mask=(int)mode | (avoidTrench && mode==Travel.Wheel ? Ditch : 0);
            if (!Size.Inside(a) || !Size.Inside(b)) return false;
            int x = (int)a.x, y = (int)a.y, ex = (int)b.x, ey = (int)b.y;
            int cell=x+y*Width, end=ex+ey*Width, last=-1;
            int near=mode==Travel.Foot ? NearWall : 0;
            if (((blocked[cell]|blocked[end])&mask)!=0 ||
                (blocked[cell]&near)!=0 && !ClearWalls(cell,a,b,ref last)) return false;
            if (x == ex && y == ey) return true;
            // Both ends are clear. A wheel ray within one row or column
            // needs only the intervening cells, with no crossing arithmetic.
            if (mode==Travel.Wheel && (x==ex || y==ey))
            {
                int step=x==ex ? Width : 1;
                int stop=Math.Max(cell,end);
                for (int i=Math.Min(cell,end)+step;i<stop;i+=step)
                    if ((blocked[i]&mask)!=0) return false;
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
                    if (((blocked[cell+stepX]|blocked[cell+row])&mask)!=0) return false;
                    x+=stepX; y+=stepY; cell+=stepX+row;
                    toX+=dy; toY+=dx;
                }
                if ((blocked[cell] & mask)!=0 ||
                    (blocked[cell]&near)!=0 && !ClearWalls(cell,a,b,ref last)) return false;
            }
            // Once either axis arrives, only a straight run remains.
            int stride=x==ex ? row : stepX;
            while (cell!=end)
            {
                cell+=stride;
                if ((blocked[cell] & mask)!=0 ||
                    (blocked[cell]&near)!=0 && !ClearWalls(cell,a,b,ref last)) return false;
            }
            return true;
        }

        internal bool Buildable(Vector2 p) => Size.Inside(p) && (fixedMask[Cell(p)] & GridMask(Travel.Foot))==0 &&
            Crossing(p)==null;

        // Reserve the banks for both spans. A missing deck uses the same counted
        // obstacles as removable scenery, so replacing it cannot open a second obstacle.
        internal void BridgeCell(int x,int y,BridgeSpan span,float across,bool cut)
        {
            int cell=y*Width+x;
            crossings.Add(cell,span);
            bridgeBlocks[BlockOf(cell)]=true;
            if (!cut) return;
            var point=Center(cell);
            Lane(Travel.Foot,span.HalfWidth-.8f);
            Lane(Travel.Wheel,span.HalfWidth-1.85f);

            void Lane(Travel mode,float half)
            {
                if (across>half) Block(point,0,mode);
                else
                {
                    span.Lanes.Add((point,mode));
                    if (!span.Open) Scenery(point,0,mode,false);
                }
            }
        }

        internal BridgeSpan Crossing(Vector2 p)
        {
            int x=(int)p.x,y=(int)p.y;
            return (uint)x<Width && (uint)y<Height && bridgeBlocks[BlockOf(x,y)] &&
                crossings.TryGetValue(y*Width+x,out var span) ? span : null;
        }

        BridgeSpan RuinedDeck(Vector2 at) =>
            Crossing(at) is { Ruined:true } span && span.Contains(at,span.HalfWidth) ? span : null;

        internal bool NeedsBank(Vector2 at) => RuinedDeck(at)!=null && !Free(at,Travel.Wheel);

        public void Block(Vector2 at, float radius, Travel modes,bool remove=false) => Mark(at,radius,modes,0,remove);

        internal void Scenery(Vector2 at,float radius,Travel mode,bool remove) =>
            Mark(at,radius,mode,remove ? -1 : 1);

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

        void Mark(Vector2 at,float radius,Travel modes,int change,bool remove=false)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(at.x - radius));
            int x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(at.x + radius));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(at.y - radius));
            int y1 = Mathf.Min(Height - 1, Mathf.CeilToInt(at.y + radius));
            bool changed = false, foot = false, wheel = false;
            for (int y = y0; y <= y1; ++y)
            for (int x = x0; x <= x1; ++x)
            {
                int i = x + y * Width;
                if ((Center(i) - at).sqrMagnitude > radius * radius) continue;
                var old = blocked[i];
                if (change==0)
                {
                    if ((modes&Travel.Foot)!=0) Claim(i,Travel.Foot,remove);
                    if ((modes&Travel.Wheel)!=0) Claim(i,Travel.Wheel,remove);
                    if (!remove) blocked[i]|=(byte)modes;
                }
                if (change!=0 || remove)
                {
                    scenery.TryGetValue(i,out var count);
                    if (change!=0)
                    {
                        if (modes==Travel.Foot) count.foot=checked((ushort)(count.foot+change));
                        else count.wheel=checked((ushort)(count.wheel+change));
                        if (count==(0,0)) scenery.Remove(i);
                        else scenery[i]=count;
                    }
                    blocked[i]=(byte)((old&TightWheel) | fixedMask[i] | (count.foot>0 ? (int)Travel.Foot : 0) |
                        (count.wheel>0 ? (int)Travel.Wheel : 0));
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
        int Anchors(Vector2 at,Travel mode,Span<int> cells)
        {
            int cx=(int)at.x, cy=(int)at.y, cell=cy*Width+cx;
            if (mode!=Travel.Foot || (blocked[cell]&NearWall)==0)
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
                if ((blocked[i]&mask)!=0) continue;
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
        readonly List<(Vector2 a,Vector2 b)> nearbyWalls=new();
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

            bool GapAt(Vector2 cap,(Vector2 a,Vector2 b) wall)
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
                var bank=at+outward*(BridgeSpan.HalfLength+inset-Mathf.Abs(along));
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
            return Nearest(at,mode,out result,radius) && (mode==Travel.Foot || WreckClear(driver,result,facing));

            bool Clear(Vector2 point)
            {
                if (!WreckClear(driver,point,facing)) return false;
                foreach (var other in Traffic)
                    if (other!=driver && Overlap(driver.Chassis,point,facing,other.Chassis,other.CurrentPosition,other.Facing))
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

        // The reachable point nearest to a goal that lies beyond water, wire or
        // tank traps from the traveller: within the same connected area as the
        // start, searched ring by ring outwards from the goal.
        public bool NearestReachable(Vector2 from, Vector2 to, Travel mode, out Vector2 result, int radius = 48)
        {
            result = Size.Clamp(to);
            if (!Nearest(from, mode, out var start, 8)) return false;
            var layer = Layer(mode);
            bool free=Free(result,mode);
            if (free && Free(start,mode) && Connect(start,result,mode,layer,out _,out _)!=Connection.Closed) return true;
            Span<int> homes=stackalloc int[9];
            int count=Anchors(start,mode,homes);
            // With no grid anchor the only way out is an exact passage.
            if (count==0) return !free && Nearest(to,mode,out result,radius) && Reachable(start,result,mode);
            for (int i=0;i<count;i++) homes[i]=layer.Area(homes[i]);
            return NearestCenter(to,mode,Cell(result),radius,ref result,layer,homes.Slice(0,count));
        }

        // A centre in ring r can be as close as r - .5 metres. On a tie,
        // displacement prefers row order and a station keeps the earlier ring.
        bool NearestCenter(Vector2 at,Travel mode,int cell,int radius,ref Vector2 result,Pieces layer=null,ReadOnlySpan<int> homes=default)
        {
            int cx = cell % Width, cy = cell / Width, mask=GridMask(mode), nearest=-1;
            float best = float.PositiveInfinity;
            for (int r = 0; r <= radius; ++r)
            {
                if ((r-.5f)*(r-.5f)>best) break;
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
                        float d=(new Vector2(i+.5f,j+.5f)-at).sqrMagnitude;
                        if (d<best || layer==null && d==best && index<nearest)
                        {
                            best=d;
                            nearest=index;
                        }
                    }
                }
            }
            if (nearest<0) return false;
            result=Center(nearest);
            return true;
        }

        // Trucks revisit the same loading pads and unloading bays. Cache only
        // complete permanent-ground legs, never detours around moving bodies.
        readonly (Vector2 from,Vector2 to,int revision,List<Vector2> path,float cost)[] yardLegs = new (Vector2,Vector2,int,List<Vector2>,float)[16];
        int nextYardLeg;

        internal bool YardRoute(Vector2 from,Vector2 to,List<Vector2> path) => YardRoute(from,to,path,out _);

        internal bool YardRoute(Vector2 from,Vector2 to,List<Vector2> path,out float cost,bool optional=false)
        {
            int revision=RevisionOf(Travel.Wheel);
            foreach (var leg in yardLegs)
                if (leg.path!=null && leg.revision==revision && leg.from.Equals(from) && leg.to.Equals(to))
                {
                    path.Clear();
                    path.AddRange(leg.path);
                    cost=leg.cost;
                    return true;
                }
            cost=float.PositiveInfinity;
            lastCost=0;
            if (PlanExact(from,to,Travel.Wheel,path,Immediate,false,limit:optional ? Budget : int.MaxValue)!=true) return false;
            // Keep the wheel search's trench, clearance and turn penalties after smoothing.
            cost=Mathf.Max(Vector2.Distance(from,path[0])+Assignment.PathLength(path),lastCost*.1f);
            var saved=yardLegs[nextYardLeg].path ?? new List<Vector2>(path.Count);
            saved.Clear();
            saved.AddRange(path);
            yardLegs[nextYardLeg]=(from,to,revision,saved,cost);
            nextYardLeg=(nextYardLeg+1)%yardLegs.Length;
            return true;
        }

        // Runs from one yard must not all park on the same loading pad.
        readonly List<Vector2> pads = new();
        int nextTruckId;
        internal int AssignTruckId() => nextTruckId++;
        internal Vector2? LoadingPad(Vector2 origin,Skirmish game=null,SupplyRun replacing=null)
        {
            // Adjacent loading spots need a turning circle between them.
            // At the old spacing a parked truck could stop its neighbour
            // short of the pad even on an otherwise empty road.
            int spacing=Mathf.CeilToInt(2*WheelSteer.TruckRadius);
            int exit=Mathf.CeilToInt(WheelSteer.TruckRadius+SupplyRun.DockReach);
            int radius=spacing*4;
            if (!Nearest(origin,Travel.Wheel,out var first,radius)) return null;
            var from=first;
            bool divert=false;
            Vector2? fallback=null, alternate=null;
            if (replacing!=null)
            {
                // Tick moves a displaced truck to the nearest free cell.
                // A wreck's replacement starts at the new pickup instead.
                if (!replacing.Wrecked && !Nearest(replacing.Position,Travel.Wheel,out from)) return null;
                if (Free(replacing.Home,Travel.Wheel)) divert=true;
                else if (!Reachable(from,first,Travel.Wheel))
                {
                    // The closest edge of a new footprint can be cut off.
                    // Search the truck's side and prefer its nearest approach.
                    if (!NearestReachable(from,origin,Travel.Wheel,out first,radius)) return null;
                    divert=true;
                }
            }
            for (int r=0;r<=radius && !alternate.HasValue;r+=spacing)
            for (int y=-r;y<=r;y+=spacing)
            for (int x=-r;x<=r;x+=spacing)
            {
                if (Mathf.Max(Mathf.Abs(x),Mathf.Abs(y))!=r) continue;
                var pad=first+new Vector2(x,y);
                if (!Free(pad,Travel.Wheel) || InTrench(pad)) continue;
                bool taken=false;
                foreach (var p in pads)
                    if (p!=replacing?.Home && (pad-p).sqrMagnitude<spacing*spacing) { taken=true; break; }
                if (taken || pad==replacing?.Home || BayTaken(pad,replacing,replacing?.Driver) ||
                    game!=null && game.HullBlocked(Role.Hauler,pad,pad,Vector2.right,replacing)) continue;
                if (!Reachable(from,pad,Travel.Wheel)) continue;
                // Prefer a through lane or a corner. A tighter spot can
                // still serve a new or covered pickup on the same road.
                int exits=0;
                if (Cruise(pad,pad+Vector2.right*exit,Travel.Wheel)) ++exits;
                if (Cruise(pad,pad-Vector2.right*exit,Travel.Wheel)) ++exits;
                if (Cruise(pad,pad+Vector2.up*exit,Travel.Wheel)) ++exits;
                if (Cruise(pad,pad-Vector2.up*exit,Travel.Wheel)) ++exits;
                if (exits<2)
                {
                    fallback??=pad;
                    continue;
                }
                if (divert)
                {
                    if (!alternate.HasValue || (replacing.Position-pad).sqrMagnitude<(replacing.Position-alternate.Value).sqrMagnitude)
                        alternate=pad;
                    continue;
                }
                return Claim(pad);
            }
            return (alternate??fallback) is Vector2 last ? Claim(last) : null;

            Vector2 Claim(Vector2 chosen)
            {
                if (replacing!=null) pads.Remove(replacing.Home);
                pads.Add(chosen);
                return chosen;
            }
        }

        // Back out of a single lane if necessary, then wait on its shoulder.
        internal bool PullOver(Vector2 at,Vector2 forward,out Vector2 turn,out Vector2 shoulder)
        {
            turn=shoulder=at;
            for (int back=0;back<=32;back+=2)
            {
                turn=at-forward*back;
                if (!OpenSegment(at,turn,Travel.Wheel)) break;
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

        // Half length and width of the fixed chassis, rounded out across
        // the two skins and variants. Moving parts do not reserve the lane.
        internal static Vector2 WreckSize(Role role) => role switch
        {
            Role.Hauler or Role.Sokol or Role.Branik or Role.Katyusha => new Vector2(4.27f,1.49f),
            Role.Tank => new Vector2(4.13f,2.05f),
            Role.Warden => new Vector2(3.97f,1.67f),
            Role.IFV or Role.Badger => new Vector2(3.57f,1.74f),
            Role.AFV => new Vector2(3.11f,1.33f),
            Role.Mole => new Vector2(2.40f,1.53f),
            _ => new Vector2(2.93f,1.21f)
        };

        // Half extents enclosing both poses, including the overhang on reverse legs.
        internal static Vector2 Sweep(Role role,Vector2 axis,Vector2 leg) =>
            WreckSize(role)+.5f*new Vector2(Mathf.Abs(Vector2.Dot(axis,leg)),
                Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(axis),leg)));

        internal readonly struct Strip
        {
            internal readonly Vector2 Center, Axis, Half;

            internal Strip(Vector2 from,Vector2 to,float width,float end=0)
            {
                Center=(from+to)*.5f;
                float length=Vector2.Distance(from,to);
                Axis=length>.001f ? (to-from)/length : Vector2.right;
                Half=new Vector2(length*.5f+end,width);
            }

            internal bool Touches(Vector2 at,Vector2 facing,Vector2 half) =>
                Gap(Half,Axis,half,facing,Center-at)<=0;
            internal bool Touches(Strip other) => Touches(other.Center,other.Axis,other.Half);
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

        internal const int HullRange=10; // Two chassis half-diagonals, rounded out to whole metres.
        internal static bool Overlap(Role a,Vector2 at,Vector2 heading,Role b,Vector2 center,Vector2 direction) =>
            (at-center).sqrMagnitude<=HullRange*HullRange && Gap(WreckSize(a),heading,WreckSize(b),direction,at-center)<=0;

        internal readonly List<DeliverySchedule> Deliveries=new(4);
        internal readonly List<RoadUser> Streets=new(16);
        internal readonly List<RoadUser> Wrecks=new();
        internal readonly List<RoadUser> Traffic=new();

        internal bool WreckClear(RoadUser driver,Vector2 at,Vector2 facing)
        {
            if (Landings.Count!=0 && HitsLanding(at,facing,driver.Half)) return false;
            foreach (var cab in Deliveries)
                if (Overlap(driver.Chassis,at,facing,Role.Hauler,cab.Position,cab.Direction)) return false;
            foreach (var wreck in Wrecks)
                if (driver!=wreck && Overlap(driver.Chassis,at,facing,wreck.Chassis,wreck.At,wreck.Facing)) return false;
            return true;
        }

        // Check movement as well as the planner. This catches reversing,
        // tight pivoting and a loss that happens after a road was chosen.
        internal bool WreckStep(RoadUser driver,Vector2 from,Vector2 facing,Vector2 to,Vector2 heading) =>
            WreckStep(driver,from,facing,to,heading,out _);

        internal bool WreckStep(RoadUser driver,Vector2 from,Vector2 facing,Vector2 to,Vector2 heading,out bool delivery)
        {
            delivery=false;
            if (driver==null || Landings.Count==0 && Deliveries.Count==0 && Streets.Count==0 && Wrecks.Count==0) return true;
            var half=driver.Half;
            if (Landings.Count!=0 && (HitsLanding(to,heading,half) ||
                HitsLanding((from+to)*.5f,(facing+heading).normalized,half)))
            {
                driver.Behind=null;
                return false;
            }
            foreach (var cab in Deliveries)
            {
                if ((cab.Position-to).sqrMagnitude>100) continue;
                var truck=WreckSize(Role.Hauler);
                float start=Gap(half,facing,truck,cab.Direction,from-cab.Position);
                float end=Gap(half,heading,truck,cab.Direction,to-cab.Position);
                if (end>.08f || end>start) continue;
                // A delivery can stop inside the buffer alongside a passing truck.
                // Allow a straight, separating slide despite coordinate roundoff.
                if (start<=.08f && end>.04f && end>=start-.0002f && heading==facing &&
                    Vector2.Dot(to-from,from-cab.Position)>0) continue;
                delivery=true;
                driver.Behind=null;
                return false;
            }
            foreach (var owner in Streets)
            {
                if (owner==driver) continue;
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
                // A straight slide past a long flank can leave the closest
                // gap unchanged even after hull correction separates the two.
                // Allow coordinate roundoff, but never slide back into contact.
                if (start<=.08f && (finish>start ||
                    (start<0 && finish==start || (heading-facing).sqrMagnitude<1e-8f &&
                        finish>=start-.0002f && (start<0 || finish>0)) &&
                    offset.sqrMagnitude>prior.sqrMagnitude)) continue;
                if (finish>.08f && Gap(half,(facing+heading).normalized,wreck.Half,wreck.Facing,
                    (from+to)*.5f-wreck.At)>.04f) continue;
                driver.Behind=wreck;
                return false;
            }
            return true;
        }
        internal readonly RoadGrid Walkers;

        // A detour's temporary grid is gone by the time a walker or driver can
        // drop its bend. Check the entire shortcut, including projected turns.
        internal bool ParkedClear(Vector2 from,Vector2 to,Travel mode,RoadUser driver=null,Vector2? via=null)
        {
            float margin=mode==Travel.Wheel ? (driver?.Half.y ?? RoadUser.HalfWidth) : 0;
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
                if (other==driver || !other.Parked && !other.Wreck) continue;
                if (mode==Travel.Wheel && driver==null && !other.Wreck && other.At==from) continue;
                if (other.BlocksStep(from,to,margin) || via is Vector2 turn &&
                    (other.BlocksStep(from,turn,margin) || other.BlocksStep(turn,to,margin))) return false;
            }
            return true;
        }

        // A parked body is a temporary obstacle for one search, not a
        // terrain revision. Save only the bits we set and never cache them.
        readonly List<int> temporary=new(1024);
        internal bool Around(Vector2 start,Vector2 goal,Vector2 center,Vector2 facing,Travel mode,List<Vector2> result,bool pedestrian=false,RoadUser driver=null)
        {
            result.Clear();
            if (!DetourSpare) return false;
            if (!Reachable(start,goal,mode)) return false;
            byte mask=(byte)mode;
            int first=Cell(start),last=Cell(goal);
            var layer=Layer(mode);
            bool touched=false, avoidGoalCenter=false, found=false;
            bool Obstacle(RoadUser user) => user!=driver &&
                (!pedestrian && user.At==center || user.At!=start && user.Parked && (user.At-start).sqrMagnitude<=32*32);
            try
            {
                // Turning away from one casualty can put the other back in
                // the lane. Keep both clear until the driver makes progress.
                if (pedestrian && driver?.OtherBody is { Mobile:false, Recovered:false, Inside:false } other &&
                    other.Duty!=Duty.Evacuated && (other.Position-driver.At).sqrMagnitude<=121 &&
                    !Reserve(other.Position,facing,true)) return false;
                // Route around the whole queue, not alternately through each
                // of two parked neighbours. Ignore the requesting driver.
                bool reserved=false;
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
                        if (!cab.Blocked || (cab.Position-start).sqrMagnitude>32*32) continue;
                        if (!Reserve(cab.Position,cab.Direction,false,delivery:true)) return false;
                        reserved|=!pedestrian && cab.Position==center;
                    }
                if (!reserved && !Reserve(center,facing,pedestrian)) return false;
                // The pieces see the bodies too, so a way they close fails at
                // once and a way round them is steered like any other route.
                touched=temporary.Count>0;
                foreach (int cell in temporary) layer.Touch(cell);
                if (PlanExact(start,goal,mode,result,Immediate,false,limit:Budget)!=true) return false;
                // Search can leave the last cell centre just before the exact
                // stop. Only bypass it if the approach is clear on this grid.
                int bend=result.Count-2;
                if (avoidGoalCenter && bend>=0 && result[bend].Equals(Center(last)))
                {
                    if (!OpenSegment(bend==0 ? start : result[bend-1],goal,mode,avoidTrench:true)) return false;
                    result.RemoveAt(bend);
                }
                // The two endpoint cells stay open for escape and arrival.
                // An outward diagonal can still cross a corner of the hull.
                foreach (var user in Traffic)
                {
                    if (!Obstacle(user)) continue;
                    var from=start;
                    foreach (var to in result)
                    {
                        if (user.BlocksStep(from,to)) return false;
                        from=to;
                    }
                }
                found=true;
                return true;
            }
            finally
            {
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

            bool Reserve(Vector2 at,Vector2 axis,bool person,RoadUser body=null,bool delivery=false)
            {
                if (body!=null && body.Contains(goal)) return false;
                float margin=mode==Travel.Wheel ? 4.65f : .55f;
                // In a tight yard a smaller chassis needs its own swept
                // corner clearance rather than a full truck's turning room.
                if (mode==Travel.Wheel && driver is { Still:>=40 })
                    margin=Mathf.Min(margin,driver.Half.magnitude+.25f);
                // On a straight approach the wheels can run alongside a
                // hull. The full overhang is only needed at either end.
                bool wreck=body is { Wreck:true };
                float flank=wreck && mode==Travel.Wheel && driver!=null
                    ? driver.Half.y+1 : margin;
                var half=delivery ? WreckSize(Role.Hauler) : body?.Half ?? new Vector2(3,1.5f);
                var away=start-at;
                var side=Vector2.Perpendicular(axis);
                float gap=away.sqrMagnitude;
                // Restrict the original 10 m square to the box enclosing
                // the two dot-product tests. Keep the full scan for a missing
                // heading. Rounding out leaves at least half a cell to spare.
                const float pedestrianRadius=5.2f;
                float length=half.x+margin, width=half.y+flank, norm2=axis.sqrMagnitude;
                bool Covers(Vector2 d) => person ? d.sqrMagnitude<=pedestrianRadius*pedestrianRadius :
                    Mathf.Abs(Vector2.Dot(d,axis))<=length &&
                    Mathf.Abs(Vector2.Dot(d,side))<=width;
                int rx=person ? Mathf.CeilToInt(pedestrianRadius) : 10, ry=rx;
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
                    // Test the stop itself, even when it shares the start cell.
                    if (cell==last)
                    {
                        var stop=goal-at;
                        if (Covers(stop) && Vector2.Dot(stop,away)<gap)
                        {
                            // The square turn buffer can cover a stop beyond a
                            // parked corner. Require room for every arrival angle.
                            if (mode!=Travel.Wheel || driver==null || body==null || body.Moving || wreck) return false;
                            float xGap=Mathf.Max(0,Mathf.Abs(Vector2.Dot(stop,axis))-body.Half.x);
                            float yGap=Mathf.Max(0,Mathf.Abs(Vector2.Dot(stop,side))-body.Half.y);
                            if (xGap*xGap+yGap*yGap<=driver.Half.sqrMagnitude) return false;
                        }
                        avoidGoalCenter|=Covers(d);
                        continue;
                    }
                    // When already inside the buffer leave a way to back out.
                    if (cell==first || !Covers(d) || Vector2.Dot(d,away)>=gap) continue;
                    temporary.Add(cell);
                    blocked[cell]|=mask;
                }
                return true;
            }
        }

        // Prefer room on both sides of a vehicle. A narrow compulsory
        // crossing is still valid, but smoothing must not shave off a bend.
        internal bool Cruise(Vector2 from,Vector2 to,Travel mode=Travel.Wheel,bool avoidTrench=false)
        {
            if (!OpenSegment(from,to,mode,avoidTrench)) return false;
            var offset=Vector2.Perpendicular((to-from).normalized)*(mode==Travel.Wheel?.68f:.32f);
            return OpenSegment(from+offset,to+offset,mode) && OpenSegment(from-offset,to-offset,mode);
        }

        bool Tight(int cell,int x)
        {
            if (cell<Width || cell>=blocked.Length-Width || x==0 || x==Width-1) return true;
            return ((blocked[cell-1]|blocked[cell+1]|blocked[cell-Width]|blocked[cell+Width])&(byte)Travel.Wheel)!=0;
        }

        // A click may land on solid ground. A resolved station, pickup or
        // handoff belongs to its caller and must never drift to another cell.
        public bool Plan(Vector2 from, Vector2 to, Travel mode, List<Vector2> path, bool exact=false)
        {
            var end=to;
            if (exact || Nearest(to,mode,out end)) return PlanExact(from,end,mode,path,Immediate,false)==true;
            path.Clear();
            return false;
        }

        // Local detours use the immediate frontier even when a long walk is suspended.
        internal bool TryFootDetour(Vector2 from,Vector2 to,List<Vector2> path)
        {
            if (DetourSpare) return PlanExact(from,to,Travel.Foot,path,Immediate,false,limit:Budget)==true;
            path.Clear();
            return false;
        }

        internal void Enqueue(Person walker,int request,Battlefield map) => waiting.Enqueue((walker,request,map));

        // Null is a paused or queued request, distinct from an unreachable goal.
        internal bool? PlanFoot(Vector2 from,Vector2 to,List<Vector2> path,bool queued,bool resume=false)
        {
            PrepareFoot();
            if (!queued && waiting.Count!=0)
            {
                path.Clear();
                if (!Free(to,Travel.Foot)) return false;
                if (!Cruise(from,to,Travel.Foot)) return null;
                path.Add(to);
                return true;
            }
            return PlanExact(from,to,Travel.Foot,path,foot,true,resume);
        }

        bool? PlanExact(Vector2 from,Vector2 to,Travel mode,List<Vector2> path,Frontier work,bool footLimited,bool resume=false,int limit=int.MaxValue)
        {
            long t = Timings.Now;
            long before = Expanded;
            int start=spent;
            if (footLimited) limit=spent+WalkSlice-FootSpent;
            if (!resume || work.Revision!=RevisionOf(mode)) work.Paused=false;
            bool? found = Search(from,to,mode,path,work,limit);
            if (found.HasValue) work.Paused=false;
            if (footLimited) FootSpent+=spent-start;
            Timings.Lap(Timings.Part.Routes,t);
            int cells = (int)(Expanded-before);
            if (cells > Largest.cells) Largest = (cells,from,to,mode,found==true,temporary.Count != 0,lastCost,lastEstimate);
            return found;
        }

        bool? Search(Vector2 from, Vector2 end, Travel mode, List<Vector2> path,Frontier work,int limit)
        {
            path.Clear();
            if (!Free(end,mode) || !Nearest(from, mode, out var start)) return false;
            bool FinishLocal()
            {
                if (!start.Equals(from) && !start.Equals(end)) path.Insert(0,start);
                path.Add(end);
                return true;
            }
            if (work.Paused && (!work.Start.Equals(start) || !work.End.Equals(end))) work.Paused=false;
            int first=work.First, target=work.Target;
            var layer=layers[mode==Travel.Foot ? 0 : 1];
            if (!work.Paused)
            {
                if (Cruise(start,end,mode,avoidTrench:true)) return FinishLocal();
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
            int mask = GridMask(mode);
            // Past a few blocks, steer by the way round obstacles to the target.
            // So does any detour round bodies: its two ends may be close, but the
            // way round a queue can be long, and unguided it floods the ground.
            bool guided=temporary.Count!=0 || direct>240;
            if (!work.Paused)
            {
                if (spent>=limit) return null;
                ++Searches;
                work.Begin(RevisionOf(mode),start,end,first,target);
                if (guided) work.BeginGuide(layer,first,target);
            }
            if (guided)
            {
                long guideStart=Timings.Now;
                bool ready=work.FinishGuide(ref spent,limit);
                Timings.Lap(Timings.Part.RouteGuide,guideStart);
                if (!ready) return null;
            }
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
            while (cells.Open > 0)
            {
                if (spent>=limit) return null;
                var current=cells.Pop(out _);
                int here=current.Cell;
                ++Expanded;
                ++spent;
                if (here == target)
                {
                    long finishStart=Timings.Now;
                    lastCost = current.Cost;
                    var finish = Center(target);
                    if (!finish.Equals(end)) path.Add(end);
                    path.Add(finish);
                    int lastDir = 0;
                    for (int i=here;i!=first;)
                    {
                        int parent=cells[i].Parent;
                        int dir=i-parent;
                        if (lastDir != 0 && dir != lastDir) path.Add(Center(i));
                        lastDir = dir;
                        i=parent;
                    }
                    if (first!=target) path.Add(Center(first));
                    path.Reverse();
                    Smooth(start,mode,path);
                    if (mode==Travel.Wheel && path.Count>1) RoundCorners(start,path);
                    if (!start.Equals(from) && !start.Equals(path[0])) path.Insert(0,start);
                    Timings.Lap(Timings.Part.RouteFinish,finishStart);
                    return true;
                }
                int y=here/Width, x=here-y*Width;
                int incoming=here-current.Parent;
                // Every parent is one cell away. Resolve the incoming step once per expansion.
                int vy=incoming>1 ? 1 : incoming < -1 ? -1 : 0;
                int vx=incoming-vy*Width;
                // A closed cardinal blocks both diagonals on that side too.
                // Test each side once and keep the same row-major visit order.
                int left=x>0 && (blocked[here-1]&mask)==0 ? -1 : 0;
                int right=x<Width-1 && (blocked[here+1]&mask)==0 ? 1 : 0;
                int low=y>0 && (blocked[here-Width]&mask)==0 ? -1 : 0;
                int high=y<Height-1 && (blocked[here+Width]&mask)==0 ? 1 : 0;
                for (int dy = low; dy <= high; ++dy)
                for (int dx = left; dx <= right; ++dx)
                {
                    int next = here + dx + dy * Width;
                    // Both the current cell and its parent have already left the heap.
                    if (next==here || next==current.Parent) continue;
                    bool diagonal = dx != 0 && dy != 0;
                    if (diagonal && (blocked[next]&mask)!=0) continue;
                    int g = current.Cost + (diagonal ? 14 : 10);
                    // Turn and wall penalties can only raise this lower bound.
                    bool known=cells.TryGet(next,out var node);
                    if (known && (node.Slot<0 || g>=node.Cost)) continue;
                    if (mode==Travel.Wheel)
                    {
                        int ground=blocked[next];
                        if ((ground&TightWheel)!=0) g+=7;
                        if ((ground&Ditch)!=0) g+=DitchCost;
                        if ((ground&Slope)!=0) g+=2;
                        if (here!=first && next-here!=incoming)
                        {
                            // A turn of 90 degrees or more needs room to brake
                            // and swing out. A diagonal correction often rolls.
                            int dot=dx*vx+dy*vy;
                            g+=dot>0 ? 4 : 12;
                        }
                        if (known && g>=node.Cost) continue;
                    }
                    // The guide and goal are fixed for this search. Improving
                    // an open cell changes only the cost of reaching it.
                    if (known)
                    {
                        cells.Push(next,here,g,cells.Rank(node.Slot)+8*(g-node.Cost),node.Slot);
                        continue;
                    }
                    // Favour progress on long open stretches instead of expanding an entire
                    // equal-cost front. Smoothing subsequently removes grid-shaped stairs.
                    int nx = x + dx, ny = y + dy;
                    int estimate = guided ? work.Estimate(next,nx,ny,tx,ty) : Octile(Mathf.Abs(tx-nx),Mathf.Abs(ty-ny));
                    cells.Push(next, here, g, 8*g+lean*estimate/2);
                }
            }
            ++Failures;
            return false;
        }

        readonly List<Vector2> curves=new(96);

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
            bool stopHere=false,float? firstLength=null)
        {
            float limit2=cruise*cruise, distance=0, horizon=StoppingDistance(cruise,brake)+2;
            // Look ahead one vehicle length. Apply the same braking curve
            // as for corners, so the front axle reaches rough ground slowly.
            var leg=path[cursor]-at;
            Debug.Assert(!firstLength.HasValue || firstLength.Value==leg.magnitude);
            float length=firstLength ?? leg.magnitude;
            float spacing=Mathf.Min(6,length)/3;
            var step=length>6 ? leg*(2/length) : leg/3;
            for (int i=0;i<=3;i++)
            {
                int ground=blocked[Cell(at+step*i)];
                if ((ground&(Ditch|Slope))==0) continue;
                float cap=(ground&Ditch)!=0 ? 2.4f : cruise*.78f;
                limit2=Mathf.Min(limit2,cap*cap+2*brake*Service*Mathf.Max(0,spacing*i-2));
                if ((ground&Ditch)!=0) break;
            }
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

        void Smooth(Vector2 p, Travel mode, List<Vector2> path)
        {
            int written = 0, first = 0;
            while (first < path.Count)
            {
                int next = first;
                while (next+1 < path.Count)
                {
                    var bend=path[next];
                    var to=path[next+1];
                    // In a narrow lane the start or stop cell centre can force
                    // a reversal. Keep real bends until both shoulders clear.
                    bool endpoint=next==0 || next+2==path.Count && Cell(bend)==Cell(to);
                    bool backtrack=endpoint && Vector2.Dot(bend-p,to-bend)<=0;
                    bool clear=backtrack ? OpenSegment(p,to,mode,avoidTrench:true) : Cruise(p,to,mode,avoidTrench:true);
                    if (!clear) break;
                    ++next;
                }
                p = path[next];
                path[written++] = p;
                first = next+1;
            }
            path.RemoveRange(written,path.Count-written);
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
            readonly uint[] corners;
            readonly bool[] cornersReady;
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

            // Piece IDs are slot-major. Adding slots preserves every existing
            // link and search ID, including during a temporary vehicle detour.
            void Reserve(int slots)
            {
                int count=grid.Blocks*slots;
                Array.Resize(ref touch,count*4);
                Array.Resize(ref area,count);
                Array.Resize(ref weight,count);
                Array.Resize(ref stack,count);
            }

            internal Pieces(Routes grid,int mask)
            {
                this.grid=grid;
                blocked=grid.blocked;
                part=new byte[blocked.Length];
                parts=new byte[grid.Blocks];
                Reserve(4);
                corners=new uint[(grid.Blocks+1)*4];
                cornersReady=new bool[grid.Blocks];
                visited=new uint[grid.Blocks];
                marked=new bool[grid.Blocks];
                dirty=new(grid.Blocks);
                this.mask = mask;
                for (int b = 0; b < grid.Blocks; ++b) { marked[b] = true; dirty.Add(b); }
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
            internal int Area(int cell) => part[cell] == 0 ? 0 : area[Node(cell)];
            internal int Area(int cell,int x,int y)
            {
                int node=OpenNode(cell,x,y);
                return node<0 ? 0 : area[node];
            }

            internal void Refresh()
            {
                if (Rebuild(checkAreas:true)) return;
                long start=Timings.Now;
                Label();
                Timings.Lap(Timings.Part.RouteLabel,start);
            }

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
                else dirty.Clear();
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
                for (int k = 0; k < parts[other]; ++k) touch[grid.Piece(other,k)*4+back] = 0;
                int x0 = b%grid.Across*Side, y0 = b/grid.Across*Side;
                for (int i = 0; i < Side; ++i)
                {
                    int here = dir switch
                    {
                        0 => x0+Side-1+(y0+i)*grid.Width,
                        1 => x0+i+(y0+Side-1)*grid.Width,
                        2 => x0+(y0+i)*grid.Width,
                        _ => x0+i+y0*grid.Width,
                    };
                    int there = here+(dir switch { 0 => 1, 1 => grid.Width, 2 => -1, _ => -grid.Width });
                    if (part[here] == 0 || part[there] == 0) continue;
                    edge[part[here]-1] |= 1u << (part[there]-1);
                    touch[grid.Piece(other,part[there]-1)*4+back] |= 1u << (part[here]-1);
                    if (single) break;
                }
                for (int k = 0; k < parts[b]; ++k)
                {
                    int node=grid.Piece(b,k);
                    ref uint links=ref touch[node*4+dir];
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
                    if (area[node]!=area[next]) return false;
                    if ((after & (1u<<j))!=0) continue;
                    // A lost link needs a path around either side of this block
                    // edge, meeting in the same piece of the opposite corner.
                    if ((Through(node,left,dir) & touch[next*4+left])==0 &&
                        (Through(node,right,dir) & touch[next*4+right])==0) return false;
                }
                return true;
            }

            uint Through(int node,int first,int second)
            {
                uint bits=touch[node*4+first];
                if (bits==0) return 0;
                int other=grid.PieceBlock(node)+grid.neighbour[first];
                if (bits==1) return touch[other*4+second];
                uint reach=0;
                for (int j=0;bits!=0;++j,bits>>=1)
                    if ((bits&1)!=0) reach|=touch[grid.Piece(other,j)*4+second];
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
                        area[node]=label;
                        // Across open ground each edge leads only to the first piece.
                        // Keep east, north, west, south stack order even on this fast path.
                        int edge=node*4;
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
                        uint bits = touch[node*4+dir];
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
        // Equal ranks never rise past a parent or favour the right child.
        sealed class SearchHeap
        {
            public struct Node
            {
                public int Cell, Slot, Cost, Parent;
            }
            int[] positions;
            Node[] nodes;
            (int index,int rank)[] heap;
            int used;
            public int Open;

            public SearchHeap(int size)
            {
                positions=new int[size];
                nodes=new Node[Math.Min(16384,size)];
                heap=new (int,int)[Math.Min(4096,size)+1];
            }

            // Only the current search owns the dense prefix. Check the back-reference
            // so stale positions need no district-wide clear between searches.
            public void Begin(int capacity=0)
            {
                if (capacity>positions.Length) Array.Resize(ref positions,capacity);
                used=Open=0;
            }
            public Node this[int cell] => nodes[positions[cell]];
            public bool TryGet(int cell,out Node node)
            {
                int index=positions[cell];
                node=nodes[index];
                return index<used && node.Cell==cell;
            }

            public int Rank(int slot) => heap[slot].rank;

            public void Push(int cell,int parent,int cost,int rank,int slot=0)
            {
                int index;
                if (slot==0)
                {
                    if (used==nodes.Length) Array.Resize(ref nodes,Math.Min(used*2,positions.Length));
                    positions[cell]=index=used++;
                    slot=++Open;
                    if (slot==heap.Length) Array.Resize(ref heap,Math.Min(slot*2,positions.Length+1));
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
                rank=heap[1].rank;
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

            internal Frontier(Routes grid)
            {
                this.grid=grid;
                Cells=new(grid.blocked.Length);
                // Grow alongside each layer only if a block really splits.
                guide=new(grid.Blocks*4);
            }

            public int Revision, First, Target, EstimateAtStart;
            public Vector2 Start, End;
            public bool Paused;

            public void Begin(int revision,Vector2 start,Vector2 end,int first,int target)
            {
                Cells.Begin();
                Revision = revision;
                Start = start;
                End = end;
                First = first;
                Target = target;
                Paused = true;
            }

            // A search over pieces from the target towards the start: for every
            // piece it settles, the way round obstacles to the target and the piece
            // that way goes through next. Each piece stands at its block's centre,
            // the target's at the target. It stops a block past the start: the cell
            // search stays near that way, and further pieces are only bounded.
            readonly SearchHeap guide;
            int guideFloor, guideTarget, guideX, guideY, guideStartX, guideStartY;
            Pieces guideLayer;

            void Anchor(int node, out int x, out int y)
            {
                if (node == guideTarget)
                {
                    x = guideX;
                    y = guideY;
                    return;
                }
                int b = grid.PieceBlock(node);
                int row=b/grid.Across;
                x = (b-row*grid.Across)*Side + Side/2;
                y = row*Side + Side/2;
            }

            int guideStart, guideStop;
            int cachedPiece, exitX, exitY, exitCost, exitWeight;
            public void BeginGuide(Pieces layer, int first, int target)
            {
                guideLayer = layer;
                cachedPiece=-1;
                guide.Begin(layer.weight.Length);
                guideTarget = layer.Node(target);
                guideStart = layer.Node(first);
                guideX = target % grid.Width;
                guideY = target / grid.Width;
                guideStartX = first % grid.Width;
                guideStartY = first / grid.Width;
                GuideReach(guideTarget, -1, 0, 0);
                guideStop = int.MaxValue;
                guideFloor = 0;
            }

            public bool FinishGuide(ref int spent, int limit)
            {
                var layer = guideLayer;
                while (guide.Open > 0)
                {
                    if (spent >= limit) return false;
                    var current=guide.Pop(out guideFloor);
                    int node=current.Cell;
                    ++spent;
                    if (guideFloor > guideStop)
                    {
                        guide.Open = 0;
                        break;
                    }
                    // Settle two blocks round the start as well: cells in pieces the
                    // guide never settled fall back to the straight line, and a long
                    // search would flood the ground about its start.
                    if (node == guideStart) guideStop = guideFloor + Side * 20;
                    int first = grid.PieceBlock(node), cost = current.Cost;
                    var diagonals=layer.Diagonals(node);
                    for (int dir = 0; dir < 8; ++dir)
                    {
                        uint bits=dir<4 ? layer.touch[node*4+dir] : diagonals[dir-4];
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
                }
                return true;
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
                    distance=Octile(Mathf.Abs(nx-guideX),Mathf.Abs(ny-guideY));
                }
                cost+=distance*guideLayer.weight[node]/100;
                if (seen)
                {
                    if (cost<record.Cost)
                        guide.Push(node,from,cost,guide.Rank(record.Slot)+cost-record.Cost,record.Slot);
                    return;
                }
                Anchor(node, out int x, out int y);
                guide.Push(node,from,cost,cost+Octile(Mathf.Abs(x-guideStartX),Mathf.Abs(y-guideStartY)));
            }

            // The cell search's estimate of the way on from a cell: through the
            // piece the guide's way leaves its piece by, or, where the guide did not
            // settle, at least what it had reached less the way back to the start.
            public int Estimate(int cell, int x, int y, int tx, int ty)
            {
                int direct = Octile(Mathf.Abs(tx - x), Mathf.Abs(ty - y));
                int node=guideLayer.OpenNode(cell,x,y);
                if (node<0 || node==guideTarget) return direct;
                // The guide is complete. Adjacent cells in one piece share the same exit.
                if (node!=cachedPiece)
                {
                    if (!guide.TryGet(node,out var record) || record.Slot>=0)
                        return Mathf.Max(direct, guideFloor - Octile(Mathf.Abs(x - guideStartX), Mathf.Abs(y - guideStartY)) - Side * 20);
                    cachedPiece=node;
                    Anchor(record.Parent,out exitX,out exitY);
                    exitCost=guide[record.Parent].Cost;
                    exitWeight=guideLayer.weight[node];
                }
                return Mathf.Max(direct,exitCost+Octile(Mathf.Abs(exitX-x),Mathf.Abs(exitY-y))*exitWeight/100);
            }
        }
    }
}
