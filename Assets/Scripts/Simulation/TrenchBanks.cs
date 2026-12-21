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
        internal const float CutReach=3.25f;
        internal const int ChunkCuts=10;

        internal static float BankReach(float length,Vector2 start,Vector2 end) =>
            length*.5f+(LipHalf+Spill)*Mathf.Max(start.magnitude,end.magnitude)+CrestOuter;
        internal static float RingReach(float length) => CutReach+LipHalf+length;

        internal class Line
        {
            readonly List<(Vector2 at,(Vector2 floor,Vector2 bank) joint)> points=new();
            internal readonly List<Vector2> Openings=new();
            internal Vector2 Mid;
            internal float Reach;
            internal uint Seed;
            internal int Front;
            internal bool Ring;
            internal int Count => points.Count;
            internal Vector2 this[int i] => points[i].at;
            internal (Vector2 floor,Vector2 bank) Joint(int i) => points[i].joint;
            internal bool Closed { get; private set; }

            internal static T Continuation<T>(List<T> lines,Vector2 a) where T:Line
            {
                foreach (var line in lines)
                    if (!line.Closed && (line[^1]-a).sqrMagnitude<1e-4f) return line;
                return null;
            }

            internal void Begin(Vector2 a,int front)
            {
                Seed=Hash(a);
                points.Add((a,default));
                Front=front;
            }

            // Only the old tip gains a neighbour. On closure the two ends may
            // be within the join tolerance without being bit-for-bit identical.
            internal void Append(Vector2 b)
            {
                int tip=Count-1;
                points.Add((b,default));
                if (tip>0) points[tip]=(this[tip],Mitre(this,tip));
                Closed=this[0]==b;
                if (!Closed) return;
                points[0]=(this[0],Mitre(this,0));
                points[tip+1]=(b,Mitre(this,tip+1));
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

        internal sealed class Cut
        {
            internal Line Run;
            internal int Index;
            internal Vector2 A => Run[Index];
            internal Vector2 B => Run[Index+1];
            // Appending changes the mitre, never the two surveyed endpoints.
            internal Vector2 Mid;
            internal float Reach;
            internal readonly List<Sack> Bags=new();
            internal bool Pending;
            internal readonly List<int> Cells=new();
            internal (Structure building,float top,int bag,Cut bank)[] Wall;

            internal bool Unchanged(List<Sack> next)
            {
                if (Bags.Count!=next.Count) return false;
                for (int i=0;i<next.Count;i++)
                {
                    var a=Bags[i];
                    var b=next[i];
                    if (!a.At.Equals(b.At) || !a.Along.Equals(b.Along) || a.Tilt!=b.Tilt ||
                        a.Half!=b.Half || a.Rise!=b.Rise || a.Width!=b.Width) return false;
                }
                return true;
            }
        }

        internal sealed class Batch
        {
            internal readonly List<Cut> Cuts=new(ChunkCuts);
            internal Vector2 Low,High;
            internal bool Near(Vector2 a,Vector2 b) =>
                Low.x<=b.x && Low.y<=b.y && High.x>=a.x && High.y>=a.y;

            internal void Include(Cut cut)
            {
                var pad=Vector2.one*(cut.Reach+.01f);
                Low=Vector2.Min(Low,cut.Mid-pad);
                High=Vector2.Max(High,cut.Mid+pad);
            }
        }

        readonly Battlefield map;
        readonly List<Line> lines=new();
        internal readonly List<Batch> Batches=new();
        readonly HashSet<(Vector2 foot,Vector2 sill)> landings=new();
        readonly List<(Vector2 a,Vector2 b,float width)> steps=new(),nearby=new();
        readonly List<(Vector2 at,Vector2 edge)> ribs=new();
        readonly List<(int first,int last)> exposed=new();
        readonly List<Vector3> crest=new(12);
        readonly List<Sack> next=new(8);
        readonly List<(Batch batch,Cut cut)> pending=new(Skirmish.PostRingSides);

        internal TrenchBanks(Battlefield map) => this.map=map;

        static void Join(Line branch,Vector2 point,Line trunk,Vector2 a,Vector2 b)
        {
            if ((point-Battlefield.NearestOnLine(point,a,b)).sqrMagnitude>JoinRadius*JoinRadius) return;
            if (!branch.Openings.Contains(point)) branch.Openings.Add(point);
            if (!trunk.Openings.Contains(point)) trunk.Openings.Add(point);
        }

        // A sill can be built after the adjoining trench. Only completed
        // connections remove a bank, irrespective of which side finishes first.
        void Connect(TrenchHub hub,Cut cut)
        {
            if (hub.Plan.Type==Works.Outpost || !hub.HasLanding) return;
            float reach=hub.LandingReach;
            var a=cut.A;
            if ((hub.Center-a).sqrMagnitude>reach*reach) return;
            var b=cut.B;
            for (int i=0;i<hub.Faces;i++)
            {
                if (!hub.ClaimLanding(i,a,b,landings,out var p,out var sill)) continue;
                if (!cut.Run.Openings.Contains(p)) cut.Run.Openings.Add(p);
                steps.Add((p,sill,StepWidth));
            }
        }

        internal int LandingRevision { get; private set; }

        // Hardening keeps the doorway but moves the sill out into the stairway.
        internal void Refit(TrenchHub nest,TrenchHub bunker)
        {
            var foot=nest.Port(0);
            var sill=nest.Sill(0);
            if (landings.Remove((foot,sill)))
            {
                steps.Remove((foot,sill,StepWidth));
                Refresh(foot,sill);
            }
            Connect(bunker);
            LandingRevision++;
        }

        internal void Connect(TrenchHub hub)
        {
            if (hub.Plan.Type==Works.Outpost) return;
            if (!hub.HasLanding) { Flush(); return; }
            int before=steps.Count;
            var pad=Vector2.one*hub.LandingReach;
            var low=hub.Center-pad;
            var high=hub.Center+pad;
            foreach (var batch in Batches)
                if (batch.Near(low,high))
                    foreach (var cut in batch.Cuts) Connect(hub,cut);
            RefreshSteps(before);
            Flush();
        }

        void RefreshSteps(int before)
        {
            for (int i=before;i<steps.Count;i++) Refresh(steps[i].a,steps[i].b);
        }

        internal void Add(Vector2 a,Vector2 b,int front,bool deferBanks=false)
        {
            if ((b-a).sqrMagnitude<1e-6f) return;
            var run=Line.Continuation(lines,a);
            if (run==null)
            {
                run=new Line();
                run.Begin(a,front);
                lines.Add(run);
            }
            a=run[^1];
            if ((b-a).sqrMagnitude<1e-6f) return;
            int index=run.Count-1;
            run.Append(b);
            int before=steps.Count;
            if (run.Closed && index+1==Skirmish.PostRingSides)
                foreach (var hub in map.TrenchHubs)
                {
                    if (hub.Plan.Type!=Works.Outpost || Mathf.Abs((hub.Center-b).magnitude-Skirmish.PostRadius)>.01f) continue;
                    run.Ring=true;
                    run.Front=1;
                    var foot=hub.Sill(0);
                    run.Openings.Add(foot);
                    steps.Add((foot,hub.Center+hub.Normal(0)*1.1f,StepWidth));
                    break;
                }
            var low=Vector2.Min(a,b);
            var high=Vector2.Max(a,b);
            var added=new Cut { Run=run,Index=index,Mid=(a+b)*.5f,Reach=(b-a).magnitude*.5f+JoinRadius };
            if (Batches.Count==0 || Batches[^1].Cuts.Count==ChunkCuts || Batches[^1].Cuts[^1].Run!=run)
                Batches.Add(new Batch { Low=low,High=high });
            Batches[^1].Cuts.Add(added);
            Batches[^1].Include(added);
            bool single=pending.Count==0 && !run.Closed;
            Refresh(a,b,added);
            foreach (var hub in map.TrenchHubs) Connect(hub,added);
            RefreshSteps(before);
            if (!deferBanks) Flush(single && steps.Count==before && run.Openings.Count==0 ? added : null);
        }

        // Rings and entrances are dug synchronously. Survey each affected bank once after the last cut.
        internal void Flush() => Flush(null);

        void Flush(Cut extension)
        {
            foreach (var (batch,cut) in pending)
            {
                cut.Pending=false;
                Survey(cut,extension);
                batch.Include(cut);
            }
            pending.Clear();
        }

        void Refresh(Vector2 a,Vector2 b,Cut added=null)
        {
            var low=Vector2.Min(a,b);
            var high=Vector2.Max(a,b);
            var run=added?.Run;
            var ring=run!=null && run.Ring ? run : null;
            foreach (var batch in Batches)
            {
                if (batch.Cuts[0].Run!=ring && !batch.Near(low,high)) continue;
                foreach (var cut in batch.Cuts)
                {
                    // A deferred cut can gain another opening before its survey.
                    var other=cut.Run;
                    if (added!=null && other!=run)
                    {
                        var start=cut.A;
                        var end=cut.B;
                        if (added.Index==0) Join(run,a,other,start,end);
                        Join(run,b,other,start,end);
                        if (cut.Index==0) Join(other,start,run,a,b);
                        if (cut.Index==other.Count-2) Join(other,end,run,a,b);
                    }
                    if (cut.Pending || other!=ring && Battlefield.DistanceToLine(cut.Mid,a,b)>cut.Reach) continue;
                    cut.Pending=true;
                    pending.Add((batch,cut));
                }
            }
        }

        void Survey(Cut cut,Cut extension)
        {
            var run=cut.Run;
            int i=cut.Index;
            var a=cut.A;
            var b=cut.B;
            Debug.Assert(cut.Mid.Equals((a+b)*.5f));
            float length=(b-a).magnitude;
            var dir=(b-a)/length;
            var left=Vector2.Perpendicular(dir);
            var start=run.Joint(i).bank;
            var end=run.Joint(i+1).bank;
            if (start==default) start=left;
            if (end==default) end=left;
            float ReadBank(int side)
            {
                float span=length+Vector2.Dot(end-start,dir)*side*LipHalf;
                if (span>0) FindRibs(a,b,start*side,end*side,span,nearby,null,ribs,exposed);
                return span;
            }

            // Only the old tip gained a mitre. Farther back on an open run, a single
            // extension can change the bags only by cutting one of the sampled ribs.
            if (extension!=null && run==extension.Run && i+1<extension.Index)
            {
                nearby.Clear();
                nearby.Add((extension.A,extension.B,CrestOuter));
                bool Intact(int side) => ReadBank(side)<=0 || exposed.Count==1 && exposed[0]==(0,ribs.Count-1);
                if (Intact(-1) && Intact(1)) return;
            }
            run.Mid=cut.Mid;
            run.Reach=BankReach(length,start,end);
            var pad=Vector2.one*run.Reach;
            var low=run.Mid-pad;
            var high=run.Mid+pad;
            nearby.Clear();
            foreach (var batch in Batches)
                if (batch.Near(low,high))
                    foreach (var other in batch.Cuts)
                    {
                        if (other==cut) continue;
                        var from=other.A;
                        var to=other.B;
                        if (Battlefield.DistanceToLine(run.Mid,from,to)<=run.Reach) nearby.Add((from,to,CrestOuter));
                    }
            foreach (var step in steps)
                if (Battlefield.DistanceToLine(run.Mid,step.a,step.b)<=run.Reach) nearby.Add(step);

            next.Clear();
            for (int side=-1;side<=1;side+=2)
            {
                float span=ReadBank(side);
                if (span<=0) continue;
                foreach (var (first,last) in exposed)
                {
                    float from=(float)first/(ribs.Count-1), to=(float)last/(ribs.Count-1);
                    if (run.Ring && side==run.Front)
                    {
                        RingRim(next,map,run,a,b,left*side,i,from,to);
                        continue;
                    }
                    crest.Clear();
                    for (int j=first;j<=last;j++)
                    {
                        var (at,edge)=ribs[j];
                        var lip=Crest(run.Seed,(int)Hash(at+edge*LipHalf));
                        var p=at+edge*lip.width;
                        crest.Add(p.World(map.RootHeight(p,lip.height)));
                    }
                    Parapet(next,crest,run,dir,left*side,span*(to-from),side==run.Front,i,side);
                }
            }
            cut.Reach=run.Ring ? Mathf.Max(run.Reach,RingReach(length)) : run.Reach;
            map.SetBank(cut,next);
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
        static (Vector2 floor,Vector2 bank) Mitre(Line points,int j)
        {
            int last = points.Count-1;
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
            bool rounded=a==b;
            int count=Mathf.Max(1,Mathf.RoundToInt(span/.32f)), first=-1;
            for (int i=0;i<=count;i++)
            {
                float t=(float)i/count;
                var at=i==count ? b : Vector2.Lerp(a,b,t);
                var edge=i==count ? end : Vector2.Lerp(start,end,t);
                if (rounded && i!=0 && i!=count) edge.Normalize();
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
                // DigPost starts at guard 1. Each pair of chords runs from
                // guard to guard. Step the four base bags up to three and
                // then two between them, leaving a firing notch at each end.
                int slot=2*(i&1)+k;
                if (row>0 && slot==0 || row==2 && slot==3) continue;
                float t=k*.5f+(row==1 ? 0 : .25f);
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
            float offset=half/length;
            var across=outward.World(0);
            // Break the line into low and built-up stretches. Keep the upper
            // course supported by both bags below it, including at open ends.
            bool stacked = front && Roll(run.Seed,i,740) > .38f;
            Vector3? previous = null;
            for (int k = 0; k < count; ++k)
            {
                float gap = Roll(run.Seed,i*5+side,700+k);
                if (gap < (front ? .07f : .55f)) { previous=null; continue; }
                float t = front ? (k+.5f)/count : Roll(run.Seed,i,710+side);
                var spot = OnBank(t)+across*((Roll(run.Seed,i,720+k)-.5f)*.1f);
                if (run.Open(spot.Ground(),1.4f))
                {
                    previous = null;
                    continue;
                }
                int piece = (int)Hash(spot.Ground());
                float yaw = (Roll(run.Seed,i,730+k)-.5f)*.35f;
                float tilt = (OnBank(t+offset).y-OnBank(t-offset).y)*.5f;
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
