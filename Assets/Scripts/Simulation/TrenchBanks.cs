using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A run keeps its seed and side as more cuts arrive. The simulation and
    // the deferred mesh builder use the same survey, independent of camera order.
    internal sealed class TrenchBanks
    {
        internal const float TopHalf=1.17f, LipHalf=1.46f, LipRise=.2f;
        internal const float CrestOuter=LipHalf-.04f, Spill=.45f, JoinRadius=.501f, StepWidth=.57f;

        internal class Line
        {
            internal readonly List<Vector2> Points=new(), Openings=new();
            internal Vector2 Mid;
            internal float Reach;
            internal uint Seed;
            internal int Front;
            internal bool Ring;
            internal bool Closed => Points.Count>1 && Points[0]==Points[^1];

            internal void Begin(Battlefield field,Vector2 a,Vector2 b)
            {
                Seed=Hash(a);
                Points.Add(a);
                // Sandbags go on the side that faces the other side's main FOB.
                var mid = (a+b)*.5f;
                var enemy = (mid-field.Yard).sqrMagnitude < (mid-field.Opposite).sqrMagnitude ? field.Opposite : field.Yard;
                Front = Vector2.Dot(Vector2.Perpendicular(b-a),enemy-mid) >= 0 ? 1 : -1;
            }

            // Record the area tested by this cut, even before its first
            // junction. An opening there can change what the mesh contains.
            internal bool Open(Vector2 p, float reach)
            {
                Reach = Mathf.Max(Reach,(p-Mid).magnitude+reach);
                foreach (var at in Openings)
                    if ((at-p).sqrMagnitude < reach*reach) return true;
                return false;
            }
        }

        internal readonly struct Sack
        {
            internal readonly Vector3 At;
            internal readonly Vector2 Along;
            internal readonly float Half,Tilt,Rise,Width;
            internal readonly int Piece;

            internal Sack(Vector3 at,Vector2 along,float half,float tilt,float rise,float width,int piece)
            {
                At=at;
                Along=along;
                Half=half;
                Tilt=tilt;
                Rise=rise;
                Width=width;
                Piece=piece;
            }
        }

        internal static uint Hash(Vector2 p) =>
            ((uint)Mathf.RoundToInt(p.x*16)*73856093u ^ (uint)Mathf.RoundToInt(p.y*16)*19349663u) | 1u;

        // A repeatable number in [0,1) for one piece of one run.
        internal static float Roll(uint seed, int a, int b = 0)
        {
            uint h = seed ^ (uint)a*0x9E3779B1u ^ (uint)b*0x85EBCA77u;
            h ^= h >> 15; h *= 0x2C1B3C6Du;
            h ^= h >> 12; h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF)/16777216f;
        }

        internal static Vector2 Rotate(Vector2 v, float radians)
        {
            float c = Mathf.Cos(radians), s = Mathf.Sin(radians);
            return new Vector2(v.x*c-v.y*s,v.x*s+v.y*c);
        }

        // The boards can keep their mitre after the wider lip runs out of room.
        internal const float WallInset = .06f;
        internal static (Vector2 floor,Vector2 bank) Joint(Line run, int j)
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
        internal static bool Undercut(Vector2 rim,Vector2 a,Vector2 b,float width) =>
            (rim-Battlefield.NearestOnLine(rim,a,b)).sqrMagnitude < width*width;

        // Keep only points that a later cut could still take away.
        internal static bool Uncut(Vector2 point,List<(Vector2 a,Vector2 b,float width)> nearby,List<Vector2> rims)
        {
            foreach (var (a,b,width) in nearby)
                if (Undercut(point,a,b,width)) return false;
            rims?.Add(point);
            return true;
        }

        // Check the same ribs the bank will use. A junction can expose
        // either end of a bank, including only part of a rounded corner.
        internal static void FindRibs(Vector2 a,Vector2 b,Vector2 start,Vector2 end,float span,
            List<(Vector2 a,Vector2 b,float width)> nearby,List<Vector2> rims,
            List<(Vector2 at,Vector2 edge)> ribs,List<(int first,int last)> exposed)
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
                bool clear=Uncut(at+edge*LipHalf,nearby,rims);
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

        internal static (float width,float height) Crest(uint seed,int key) =>
            (CrestOuter-Roll(seed,key,764)*.09f,LipRise+(Roll(seed,key,765)-.5f)*.12f);

        // Three staggered courses on the same four arcs as the preview.
        // Follow the crest, keeping the landing axes free even before a spur arrives.
        internal static void RingRim(List<Sack> result,Battlefield field,Line run,Vector2 a,Vector2 b,Vector2 outward,int i,float from,float to)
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
                int piece = (int)Hash(spot);
                float y=field.DugHeight(spot)+.064f+row*.146f;
                var along=Rotate(dir,(Roll(run.Seed,i,220+row*2+k)-.5f)*.12f);
                result.Add(new Sack(spot.World(y),along,.34f,0,.081f,.205f,piece));
            }
        }

        // Space bags along the actual crest. Inside a bend there is less room,
        // and outside it the bank runs farther than the centreline.
        internal static void Parapet(List<Sack> result,List<Vector3> crest,Line run, Vector2 dir, Vector2 outward, float length, bool front, int i, int side)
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
            bool stacked = front && Roll(run.Seed,i,740) > .38f;
            Vector3? previous = null;
            for (int k = 0; k < count; ++k)
            {
                float gap = Roll(run.Seed,i*5+side,700+k);
                float t = front ? (k+.5f)/count : Roll(run.Seed,i,710+side);
                var spot = OnBank(t)+outward.World(0)*((Roll(run.Seed,i,720+k)-.5f)*.1f);
                if (gap < (front ? .07f : .55f) || run.Open(spot.Ground(),1.4f))
                {
                    previous = null;
                    continue;
                }
                int piece = (int)Hash(spot.Ground());
                float yaw = (Roll(run.Seed,i,730+k)-.5f)*.35f;
                float tilt = (OnBank(t+half/length).y-OnBank(t-half/length).y)*.5f;
                result.Add(new Sack(spot+Vector3.up*.06f,Rotate(dir,yaw),half,tilt,.065f,.15f,piece));
                if (stacked && previous is Vector3 before)
                {
                    var upper = (before+spot)*.5f+(outward*.04f).World(.18f);
                    if (!run.Open(upper.Ground(),1.4f))
                        result.Add(new Sack(upper,Rotate(dir,(Roll(run.Seed,i,750+k)-.5f)*.3f),.26f,(spot.y-before.y)*.5f,.062f,.145f,piece+1));
                }
                previous = spot;
            }
        }
    }
}
