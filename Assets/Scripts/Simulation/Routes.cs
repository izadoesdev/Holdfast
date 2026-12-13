using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Travel : byte { Foot = 1, Wheel = 2, Air = 4 }

    // Single-threaded scratch space reused for every formation's search.
    public sealed class Routes
    {
        const int Width = Battlefield.Width, Height = Battlefield.Height;
        const int Count = Width * Height;
        readonly byte[] blocked = new byte[Count];
        readonly int[] previous = new int[Count];
        readonly int[] cost = new int[Count];
        readonly int[] priority = new int[Count];
        readonly int[] heap = new int[Count + 1];
        readonly int[] position = new int[Count];
        readonly int[] seen = new int[Count];
        // Connected areas per travel mode, relabelled only after that mode's
        // obstacles change. A route between two areas fails without a search.
        readonly int[][] areas = { new int[Count], new int[Count] };
        readonly int[] areaRevision = { -1, -1 }, modeRevision = { 0, 0 };
        int open, search, spent;
        public int Revision { get; private set; }
        // Grid cells a tick may expand on optional replanning (a route someone is
        // already walking that a new obstacle crossed, a jam, a stall). Orders and
        // first plans always run; optional ones wait for the next tick.
        public const int Budget = 24000;
        public bool Spare => spent < Budget;
        public void NewTick() => spent = 0;
        // Obstacles changed for this kind of traveller. Foot routes ignore new
        // trenches and tank traps (which only stop vehicles), and vice versa.
        public int RevisionOf(Travel mode) => mode == Travel.Foot ? modeRevision[0] : mode == Travel.Wheel ? modeRevision[1] : 0;
        // Searches run and grid cells expanded, for the benchmark's cost report.
        public int Searches { get; private set; }
        public int Failures { get; private set; }
        public long Expanded { get; private set; }

        static int Cell(Vector2 p) => Mathf.Clamp((int)p.y, 0, Height - 1) * Width
                                   + Mathf.Clamp((int)p.x, 0, Width - 1);
        static Vector2 Center(int cell) => new Vector2(cell % Width + .5f, cell / Width + .5f);
        // Inside already bounds both indices; no need to clamp again.
        public bool Free(Vector2 p, Travel mode) => Battlefield.Inside(p)
                                                 && (blocked[(int)p.y * Width + (int)p.x] & (int)mode) == 0;

        // Supercover grid traversal. A swept segment cannot skip a one-cell
        // obstacle or squeeze diagonally through a closed corner.
        public bool OpenSegment(Vector2 a, Vector2 b, Travel mode)
        {
            if (!Free(a,mode) || !Battlefield.Inside(b)) return false;
            int x = (int)a.x, y = (int)a.y, ex = (int)b.x, ey = (int)b.y;
            if (x == ex && y == ey) return true;
            if ((blocked[ey*Width+ex] & (int)mode) != 0) return false;
            if (mode == Travel.Air) return true;
            int stepX = b.x >= a.x ? 1 : -1, stepY = b.y >= a.y ? 1 : -1;
            float dx = Mathf.Abs(b.x-a.x), dy = Mathf.Abs(b.y-a.y);
            float toX = (stepX > 0 ? x+1-a.x : a.x-x) * dy;
            float toY = (stepY > 0 ? y+1-a.y : a.y-y) * dx;
            while (x != ex || y != ey)
            {
                bool advanceX = x != ex && (y == ey || toX <= toY);
                bool advanceY = y != ey && (x == ex || toY <= toX);
                if (advanceX && advanceY && ((blocked[x+stepX+y*Width] | blocked[x+(y+stepY)*Width]) & (int)mode) != 0)
                    return false;
                if (advanceX) { x += stepX; toX += dy; }
                if (advanceY) { y += stepY; toY += dx; }
                if ((blocked[x+y*Width] & (int)mode) != 0) return false;
            }
            return true;
        }

        public void Block(Vector2 at, float radius, Travel modes)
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
                blocked[i] |= (byte)modes;
                changed |= old != blocked[i];
                if (((old ^ blocked[i]) & (int)Travel.Foot) != 0) foot = true;
                if (((old ^ blocked[i]) & (int)Travel.Wheel) != 0) wheel = true;
            }
            if (changed) ++Revision;
            if (foot) ++modeRevision[0];
            if (wheel) ++modeRevision[1];
        }

        public bool Reachable(Vector2 a, Vector2 b, Travel mode)
        {
            if (mode == Travel.Air) return true;
            var area = Areas(mode);
            return Free(a,mode) && Free(b,mode) && area[Cell(a)] == area[Cell(b)];
        }

        int[] Areas(Travel mode)
        {
            int k = mode == Travel.Foot ? 0 : 1;
            var area = areas[k];
            if (areaRevision[k] == modeRevision[k]) return area;
            areaRevision[k] = modeRevision[k];
            System.Array.Clear(area,0,Count);
            int label = 0, mask = (int)mode;
            var stack = heap;
            for (int first = 0; first < Count; ++first)
            {
                if (area[first] != 0 || (blocked[first] & mask) != 0) continue;
                ++label;
                int top = 0;
                stack[top++] = first;
                area[first] = label;
                while (top > 0)
                {
                    int here = stack[--top];
                    int x = here % Width, y = here / Width;
                    // Four-way flooding matches the search: it never cuts a blocked corner.
                    if (x > 0) Visit(here-1);
                    if (x < Width-1) Visit(here+1);
                    if (y > 0) Visit(here-Width);
                    if (y < Height-1) Visit(here+Width);
                }
                void Visit(int next)
                {
                    if (area[next] != 0 || (blocked[next] & mask) != 0) return;
                    area[next] = label;
                    stack[top++] = next;
                }
            }
            return area;
        }

        // A click on a solid (e.g. the relay tower) means "stand alongside it".
        public bool Nearest(Vector2 at, Travel mode, out Vector2 result, int radius = 12)
        {
            result = Battlefield.Clamp(at);
            if (Free(result, mode)) return true;
            int cell = Cell(result);
            int x = cell % Width, y = cell / Width;
            float best = float.PositiveInfinity;
            int x0 = Mathf.Max(0, x - radius), x1 = Mathf.Min(x + radius, Width - 1);
            int y1 = Mathf.Min(y + radius, Height - 1);
            for (int j = Mathf.Max(0, y - radius); j <= y1; ++j)
            for (int i = x0; i <= x1; ++i)
            {
                if ((blocked[i + j * Width] & (int)mode) != 0) continue;
                var check = new Vector2(i + .5f, j + .5f);
                float d = (check - at).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                result = check;
            }
            return best < float.PositiveInfinity;
        }

        // The reachable point nearest to a goal that lies beyond water, wire or
        // tank traps from the traveller: within the same connected area as the
        // start, searched ring by ring outwards from the goal.
        public bool NearestReachable(Vector2 from, Vector2 to, Travel mode, out Vector2 result, int radius = 48)
        {
            result = Battlefield.Clamp(to);
            if (mode == Travel.Air) return true;
            if (!Nearest(from, mode, out var start, 8)) return false;
            var area = Areas(mode);
            int home = area[Cell(start)];
            int cell = Cell(result);
            if (Free(result,mode) && area[cell]==home) return true;
            int cx = cell % Width, cy = cell / Width;
            float best = float.PositiveInfinity;
            for (int r = 0; r <= radius && r*r < best; ++r)
            for (int j = cy-r; j <= cy+r; ++j)
            {
                if (j < 0 || j >= Height) continue;
                int step = j == cy-r || j == cy+r ? 1 : 2*r;
                for (int i = cx-r; i <= cx+r; i += Mathf.Max(1,step))
                {
                    if (i < 0 || i >= Width || area[i+j*Width] != home) continue;
                    var c = Center(i+j*Width);
                    float d = (c-to).sqrMagnitude;
                    if (d < best) { best = d; result = c; }
                }
            }
            return best < float.PositiveInfinity;
        }

        // Runs from one yard must not all park on the same loading pad.
        readonly List<Vector2> pads = new();
        internal Vector2 LoadingPad(Vector2 origin)
        {
            Nearest(origin,Travel.Wheel,out var first);
            for (int r=0;r<=32;r+=8)
            for (int y=-r;y<=r;y+=8)
            for (int x=-r;x<=r;x+=8)
            {
                if (Mathf.Max(Mathf.Abs(x),Mathf.Abs(y))!=r) continue;
                var pad=first+new Vector2(x,y);
                if (!OpenSegment(first,pad,Travel.Wheel)) continue;
                bool taken=false;
                foreach (var p in pads) if ((pad-p).sqrMagnitude<49) taken=true;
                if (taken) continue;
                pads.Add(pad);
                return pad;
            }
            return first;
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

        internal readonly List<RoadUser> Traffic=new();

        // A parked body is a temporary obstacle for one search, not a
        // terrain revision. Save only the bits we set and never cache them.
        readonly List<int> temporary=new(128);
        internal bool Around(Vector2 start,Vector2 goal,Vector2 center,Vector2 facing,Travel mode,List<Vector2> result,bool pedestrian=false)
        {
            if (!Free(start,mode) || !Free(goal,mode) || !Reachable(start,goal,mode)) return false;
            byte mask=(byte)mode;
            int first=Cell(start),last=Cell(goal);
            try
            {
                if (!Reserve(center,facing,pedestrian)) return false;
                // Route around the whole queue, not alternately through each
                // of two parked neighbours. Ignore the requesting driver.
                foreach (var user in Traffic)
                {
                    if (user.At==start || user.At==center || (user.At-start).sqrMagnitude>32*32 ||
                        (user.Moving && user.Still<60)) continue;
                    if (!Reserve(user.At,user.Facing,false)) return false;
                }
                return Plan(start,goal,mode,result);
            }
            finally
            {
                foreach (int cell in temporary) blocked[cell]&=(byte)~mask;
                temporary.Clear();
            }

            bool Reserve(Vector2 at,Vector2 axis,bool person)
            {
                float margin=mode==Travel.Wheel ? 4.65f : .55f;
                var away=start-at;
                for (int y=Mathf.Max(0,(int)at.y-10);y<=Mathf.Min(Height-1,(int)at.y+10);y++)
                for (int x=Mathf.Max(0,(int)at.x-10);x<=Mathf.Min(Width-1,(int)at.x+10);x++)
                {
                    int cell=x+y*Width;
                    if (cell==first || (blocked[cell]&mask)!=0) continue;
                    var d=Center(cell)-at;
                    // A truck can pivot on a bend. Reserve its half-diagonal
                    // plus half a grid cell around a person who can't step away.
                    if (person ? d.sqrMagnitude>5.2f*5.2f :
                        Mathf.Abs(Vector2.Dot(d,axis))>3+margin ||
                        Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(axis)))>1.5f+margin) continue;
                    // When already inside the buffer leave a way to back out.
                    if (Vector2.Dot(d,away)>=away.sqrMagnitude) continue;
                    if (cell==last) return false;
                    temporary.Add(cell);
                    blocked[cell]|=mask;
                }
                return true;
            }
        }

        // Prefer room on both sides of a vehicle. A narrow compulsory
        // crossing is still valid, but smoothing must not shave off a bend.
        internal bool Cruise(Vector2 from,Vector2 to,Travel mode=Travel.Wheel)
        {
            if (!OpenSegment(from,to,mode)) return false;
            if (mode==Travel.Air) return true;
            var offset=Vector2.Perpendicular((to-from).normalized)*(mode==Travel.Wheel?.68f:.32f);
            return OpenSegment(from+offset,to+offset,mode) && OpenSegment(from-offset,to-offset,mode);
        }

        bool Tight(int cell)
        {
            if (cell<Width || cell>=Count-Width || cell%Width==0 || cell%Width==Width-1) return true;
            return ((blocked[cell-1]|blocked[cell+1]|blocked[cell-Width]|blocked[cell+Width])&(byte)Travel.Wheel)!=0;
        }

        public bool Plan(Vector2 from, Vector2 to, Travel mode, List<Vector2> path)
        {
            path.Clear();
            if (!Nearest(to, mode, out var end) || !Nearest(from, mode, out var start)) return false;
            if (Cruise(start,end,mode))
            {
                if (start != from) path.Add(start);
                path.Add(end);
                return true;
            }
            if (mode != Travel.Air && !Reachable(start,end,mode))
            {
                ++Failures;
                return false;
            }

            if (++search == int.MaxValue) { System.Array.Clear(seen,0,Count); search = 1; }
            ++Searches;
            open = 0;
            int target = Cell(end), first = Cell(start);
            int tx = target % Width, ty = target / Width;
            int mask = (byte)mode;
            Push(first, -1, 0, 0);
            while (open > 0)
            {
                if (temporary.Count!=0 && !Spare) return false;
                int here = Pop();
                ++Expanded;
                ++spent;
                if (here == target)
                {
                    var finish = Center(target);
                    if (finish != end) path.Add(end);
                    path.Add(finish);
                    int lastDir = 0;
                    for (int i = here; i != first; i = previous[i])
                    {
                        int dir = i - previous[i];
                        if (lastDir != 0 && dir != lastDir) path.Add(Center(i));
                        lastDir = dir;
                    }
                    path.Add(Center(first));
                    path.Reverse();
                    Smooth(start,mode,path);
                    if (mode==Travel.Wheel && path.Count>1) RoundCorners(start,path);
                    if (start != from) path.Insert(0,start);
                    return true;
                }
                int x = here % Width, y = here / Width;
                for (int dy = -1; dy <= 1; ++dy)
                for (int dx = -1; dx <= 1; ++dx)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= Width || ny >= Height) continue;
                    int next = nx + ny * Width;
                    if ((blocked[next] & mask) != 0 || (seen[next] == search && position[next] < 0)) continue;
                    bool diagonal = dx != 0 && dy != 0;
                    if (diagonal && ((blocked[here + dx] | blocked[here + dy * Width]) & mask) != 0)
                        continue;
                    int g = cost[here] + (diagonal ? 14 : 10);
                    if (mode==Travel.Wheel)
                    {
                        if (Tight(next)) g+=7;
                        if (here!=first && next-here!=here-previous[here]) g+=4;
                    }
                    if (seen[next] == search && g >= cost[next]) continue;
                    int a = Mathf.Abs(tx - nx), b = Mathf.Abs(ty - ny);
                    // Favour progress on long open stretches instead of expanding an entire
                    // equal-cost front. Smoothing subsequently removes grid-shaped stairs.
                    int estimate = 10*Mathf.Max(a,b)+4*Mathf.Min(a,b);
                    Push(next, here, g, 8*g+9*estimate);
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
                        if (!Cruise(prev,p) || (k==samples && !OpenSegment(p,c,Travel.Wheel))) break;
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

        // Brake for the most restrictive upcoming corner, including a stop
        // at the destination. The route is in metres; speeds are metres/sec.
        internal static float RoadSpeed(List<Vector2> path,int cursor,Vector2 at,float cruise,float brake,float lateral)
        {
            float limit=cruise, distance=0, horizon=cruise*cruise/(2*brake)+2;
            for (int i=cursor;i<path.Count && i<cursor+18;i++)
            {
                var leg=path[i]-at;
                float length=leg.magnitude;
                distance+=length;
                if (distance>horizon) break;
                float exit=0;
                if (i+1<path.Count)
                {
                    var next=path[i+1]-path[i];
                    float turn=(leg.normalized-next.normalized).magnitude;
                    float span=i==cursor && i>0 ? (path[i]-path[i-1]).magnitude : length;
                    float radius=Mathf.Min(5,(span+next.magnitude)*.5f)/Mathf.Max(.01f,turn);
                    exit=turn>1.05f?.45f:Mathf.Sqrt(lateral*radius);
                }
                float room=Mathf.Max(0,distance-.08f);
                limit=Mathf.Min(limit,Mathf.Sqrt(exit*exit+2*brake*room));
                at=path[i];
            }
            return Mathf.Max(.16f,limit);
        }

        void Smooth(Vector2 p, Travel mode, List<Vector2> path)
        {
            int written = 0, first = 0;
            while (first < path.Count)
            {
                int next = first;
                while (next+1 < path.Count && Cruise(p,path[next+1],mode)) ++next;
                p = path[next];
                path[written++] = p;
                first = next+1;
            }
            path.RemoveRange(written,path.Count-written);
        }

        void Put(int slot, int cell)
        {
            heap[slot] = cell;
            position[cell] = slot;
        }

        void Push(int cell, int parent, int g, int f)
        {
            previous[cell] = parent;
            cost[cell] = g;
            priority[cell] = f;
            int slot = seen[cell] == search ? position[cell] : ++open;
            seen[cell] = search;
            while (slot > 1 && priority[heap[slot / 2]] > f)
            {
                Put(slot, heap[slot / 2]);
                slot /= 2;
            }
            Put(slot, cell);
        }

        int Pop()
        {
            int cell = heap[1], last = heap[open--];
            position[cell] = -1;
            if (open == 0) return cell;
            int slot = 1;
            while (slot * 2 <= open)
            {
                int child = slot * 2;
                if (child < open && priority[heap[child + 1]] < priority[heap[child]]) ++child;
                if (priority[heap[child]] >= priority[last]) break;
                Put(slot, heap[child]);
                slot = child;
            }
            Put(slot, last);
            return cell;
        }
    }
}
