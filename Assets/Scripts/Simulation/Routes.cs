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
        int open, search;
        public int Revision { get; private set; }
        // Searches run and grid cells expanded, for the benchmark's cost report.
        public int Searches { get; private set; }
        public int Failures { get; private set; }
        public long Expanded { get; private set; }

        static int Cell(Vector2 p) => Mathf.Clamp((int)p.y, 0, Height - 1) * Width
                                   + Mathf.Clamp((int)p.x, 0, Width - 1);
        static Vector2 Center(int cell) => new Vector2(cell % Width + .5f, cell / Width + .5f);
        public bool Free(Vector2 p, Travel mode) => Battlefield.Inside(p)
                                                 && (blocked[Cell(p)] & (int)mode) == 0;

        // Supercover grid traversal. A swept segment cannot skip a one-cell
        // obstacle or squeeze diagonally through a closed corner.
        public bool OpenSegment(Vector2 a, Vector2 b, Travel mode)
        {
            if (!Free(a,mode) || !Free(b,mode)) return false;
            if (mode == Travel.Air) return true;
            int x = (int)a.x, y = (int)a.y, ex = (int)b.x, ey = (int)b.y;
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
            for (int j = Mathf.Max(0, y - radius); j <= Mathf.Min(y + radius, Height - 1); ++j)
            for (int i = Mathf.Max(0, x - radius); i <= Mathf.Min(x + radius, Width - 1); ++i)
            {
                var check = Center(i + j * Width);
                float d = (check - at).sqrMagnitude;
                if (d >= best || !Free(check, mode)) continue;
                best = d;
                result = check;
            }
            return best < float.PositiveInfinity;
        }

        public bool Plan(Vector2 from, Vector2 to, Travel mode, List<Vector2> path)
        {
            path.Clear();
            if (!Nearest(to, mode, out var end) || !Nearest(from, mode, out var start)) return false;
            if (OpenSegment(start,end,mode))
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
                int here = Pop();
                ++Expanded;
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

        void Smooth(Vector2 p, Travel mode, List<Vector2> path)
        {
            int written = 0, first = 0;
            while (first < path.Count)
            {
                int next = first;
                while (next+1 < path.Count && OpenSegment(p,path[next+1],mode)) ++next;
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
