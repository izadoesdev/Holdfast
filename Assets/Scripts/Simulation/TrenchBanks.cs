using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Where the banks, bags, junctions and steps of every dug metre are. A run keeps its
    // seed and side as more cuts arrive. The view draws from this survey and only waits
    // for its turn, so what you see is what stops a round.
    internal sealed class TrenchBanks
    {
        internal const float TopHalf=1.17f, LipHalf=1.46f, LipRise=.2f;
        internal const float CrestOuter=LipHalf-.04f, Spill=.45f, JoinRadius=.501f, StepWidth=.57f;
        internal const float CutReach=3.25f;
        internal const int ChunkCuts=10;

        static float BankReach(float length,Vector2 start,Vector2 end) =>
            length*.5f+(LipHalf+Spill)*Mathf.Max(start.magnitude,end.magnitude)+CrestOuter;
        static float RingReach(float length) => CutReach+LipHalf+length;

        internal sealed class Line
        {
            readonly List<(Vector2 at,(Vector2 floor,Vector2 bank) joint)> points=new();
            internal readonly HashSet<Vector2> Openings=new();
            internal readonly uint Seed;
            internal int Front;
            internal bool Ring;
            internal Batch Tip;
            internal int Count => points.Count;
            internal Vector2 this[int i] => points[i].at;
            internal (Vector2 floor,Vector2 bank) Joint(int i) => points[i].joint;
            internal bool Closed { get; private set; }
            // Dug by several people at once: whose work, and whether a neighbour will still meet it before or behind.
            [LanLocal("Which stretches of one work touch, derived from its ordered cuts")]
            internal Assignment Job;
            [LanLocal("Which stretches of one work touch, derived from its ordered cuts")]
            internal bool Behind,Ahead;

            internal Line(Vector2 a,uint seed,int front)
            {
                Seed=seed;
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
                Close();
            }

            void Close()
            {
                Closed=this[0]==this[^1];
                if (!Closed) return;
                points[0]=(this[0],Mitre(this,0));
                points[^1]=(this[^1],Mitre(this,Count-1));
            }

            // The next stretch begins where this one ends. Its banks go on in this run.
            internal void Weld(Line next)
            {
                int tip=Count-1;
                points.AddRange(next.points.GetRange(1,next.Count-1));
                points[tip]=(this[tip],Mitre(this,tip));
                Openings.UnionWith(next.Openings);
                Tip=next.Tip;
                Ahead=next.Ahead;
                Close();
            }

            // Whether a junction or a landing keeps this place free.
            internal bool Open(Vector2 p, float reach)
            {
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

            internal Sack(Vector3 at,Vector2 along,float half,float tilt,float rise,float width,int piece) =>
                (At,Along,Half,Tilt,Rise,Width,Piece)=(at,along,half,tilt,rise,width,piece);
        }

        // The two ends can gain a mitre as digging advances. Survey and draw from the current joints.
        internal readonly struct BankSection
        {
            internal readonly Vector2 Direction,Left,Start,End;
            internal readonly float Length,Turn;

            internal BankSection(Cut cut)
            {
                var delta=cut.B-cut.A;
                Length=delta.magnitude;
                Direction=delta/Length;
                Left=Vector2.Perpendicular(Direction);
                var start=cut.Entry.bank;
                var end=cut.Exit.bank;
                Start=start==default ? Left : start;
                End=end==default ? Left : end;
                Turn=Vector2.Dot(End-Start,Direction);
            }

            internal float Span(int side) => Length+Turn*side*LipHalf;
        }

        // How a metre looks: the lot of its run, its own place in it, and how far its bay goes back.
        // Everybody who digs along one line gets it from there, so the stretches match where they meet.
        internal readonly struct Look
        {
            internal readonly uint Seed;
            internal readonly int Key,Bay;
            internal readonly float Along;
            internal readonly bool Turn;

            internal Look(uint seed,int key,int bay,float along,bool turn) => (Seed,Key,Bay,Along,Turn)=(seed,key,bay,along,turn);
        }

        internal sealed class Cut
        {
            internal Line Run;
            internal int Index;
            internal Vector2 A => Run[Index];
            internal Vector2 B => Run[Index+1];
            internal (Vector2 floor,Vector2 bank) Entry => Run.Joint(Index);
            internal (Vector2 floor,Vector2 bank) Exit => Run.Joint(Index+1);
            // Appending changes the mitre, never the two surveyed endpoints.
            internal Vector2 Mid;
            internal float Reach;
            internal readonly List<Sack> Bags=new();
            internal bool Pending;
            [LanLocal("Its place in the pattern, derived from the ordered cuts")]
            internal int Key;
            // When hands opened it. Boards and bags go up from then on. A machine's crew brings them along.
            [LanLocal("Only for the picture")]
            internal int Since=int.MinValue/2;
            // The boards change at each turn of the trench.
            internal int Bay;
            internal bool BayStart;
            internal float Along; // metres from the start of its bay
            // Rises whenever the banks or a junction around this cut may have changed.
            internal int Revision;
            internal readonly List<int> Cells=new();
            internal (int building,float top,int bag,Cut bank)[] Wall;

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

        // A metre of a work that several people may be digging from several places.
        internal sealed class Dug
        {
            internal Assignment Job;
            internal Look Look;
            internal bool ByHand,Behind,Ahead;
            internal int Tick;
        }

        // Steps out of a trench, laid with the batch that they lead out of.
        internal sealed class Step
        {
            internal Vector2 Foot,Sill;
            internal Batch Batch;
            internal Structure Gun; // The nest or bunker they lead down into.
        }

        // Neighbouring cuts of one run, drawn as one mesh.
        internal sealed class Batch
        {
            internal readonly List<Cut> Cuts=new(ChunkCuts);
            internal int Surveyed,Revision;
            internal Vector2 Low,High;
            internal bool Near(Vector2 a,Vector2 b) => Battlefield.Overlap(Low,High,a,b);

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
        internal readonly List<Step> Steps=new();
        readonly List<(Vector2 a,Vector2 b,float width)> nearby=new();
        readonly List<(Vector2 at,Vector2 edge)> ribs=new();
        readonly List<(int first,int last)> exposed=new();
        readonly List<Vector3> crest=new(12);
        readonly List<Sack> next=new(8);
        readonly List<(Batch batch,Cut cut)> pending=new(Skirmish.PostRingSides);

        internal TrenchBanks(Battlefield map) => this.map=map;

        // Use the original cuts for feet, before the bank mitres snap to the preceding tips.
        [LanLocal("Nearest centre-line samples derived from the ordered cuts")]
        internal readonly Dictionary<Vector2Int,(Vector2 point,int run)> Posts=new();
        [LanLocal("Connected watch sections derived from neighbouring samples")]
        readonly List<int> runs=new();

        internal int Run(int node)
        {
            while (runs[node]!=node) node=runs[node]=runs[runs[node]];
            return node;
        }

        internal void IndexCuts()
        {
            const int scale=TrenchWalk.SamplesPerMetre;
            while (runs.Count<map.Cuts.Count)
            {
                var (a,b,_)=map.Cuts[runs.Count];
                int run=runs.Count;
                runs.Add(run);
                // Two samples per cell avoid holes at half-cell rounding ties.
                int count=Mathf.Max(1,Mathf.CeilToInt((b-a).magnitude*scale*2));
                var last=new Vector2Int(int.MinValue,0);
                for (int i=0;i<=count;i++)
                {
                    var p=Vector2.Lerp(a,b,i/(float)count);
                    var key=Vector2Int.RoundToInt(p*scale);
                    // Keep the nearest survey point, but join the previous run before replacing its number.
                    var center=(Vector2)key/scale;
                    if (Posts.TryGetValue(key,out var prior) &&
                        (p-center).sqrMagnitude>=(prior.point-center).sqrMagnitude) p=prior.point;
                    if (key!=last)
                    {
                        last=key;
                        for (int y=-1;y<=1;y++)
                        for (int x=-1;x<=1;x++)
                            if (Posts.TryGetValue(key+new Vector2Int(x,y),out var other) && other.run!=run)
                                runs[Run(other.run)]=run;
                    }
                    Posts[key]=(p,run);
                }
            }
        }

        static void Join(Line branch,Vector2 point,Line trunk,Vector2 a,Vector2 b)
        {
            if ((point-Battlefield.NearestOnLine(point,a,b)).sqrMagnitude>JoinRadius*JoinRadius) return;
            branch.Openings.Add(point);
            trunk.Openings.Add(point);
        }

        // A sill can be built after the adjoining trench. Only completed
        // connections remove a bank, irrespective of which side finishes first.
        void Connect(TrenchHub hub,Batch batch,Cut cut)
        {
            if (hub.Plan.Ring || !hub.HasLanding) return;
            float reach=hub.LandingReach;
            if ((hub.Center-cut.A).sqrMagnitude>reach*reach) return;
            for (int i=0;i<hub.Landings;i++)
            {
                var (port,foot,sill,gun)=hub.Landing(i);
                if (Battlefield.DistanceToLine(port,cut.A,cut.B)<=JoinRadius && landings.Add((foot,sill)))
                    AddStep(batch,foot,sill,gun);
            }
        }

        void AddStep(Batch batch,Vector2 foot,Vector2 sill,Structure gun=null)
        {
            batch.Cuts[0].Run.Openings.Add(foot);
            Steps.Add(new Step { Foot=foot,Sill=sill,Batch=batch,Gun=gun });
            batch.Revision++;
        }

        // Hardening keeps the doorway but moves the sill out into the stairway.
        internal void Refit(TrenchHub nest,TrenchHub bunker)
        {
            Disconnect(nest);
            Connect(bunker);
        }

        internal void Disconnect(TrenchHub hub)
        {
            if (hub.Plan.Ring) return;
            for (int face=0;face<hub.Landings;face++)
            {
                var (_,foot,sill,_)=hub.Landing(face);
                if (!landings.Remove((foot,sill))) continue;
                int i=Steps.FindIndex(s=>s.Foot==foot && s.Sill==sill);
                Steps[i].Batch.Revision++;
                Steps.RemoveAt(i);
                Refresh(foot,sill);
            }
            if (hub.Gun) Refresh(hub.Floor.a,hub.Floor.b);
            Flush();
        }

        internal void Connect(TrenchHub hub)
        {
            if (hub.Plan.Ring) return;
            if (hub.Gun)
            {
                // On the line of a trench its bags stand on what was the lip.
                var (a,b,_)=hub.Floor;
                Refresh(a,b);
            }
            if (!hub.HasLanding) { Flush(); return; }
            int before=Steps.Count;
            var pad=Vector2.one*hub.LandingReach;
            var low=hub.Center-pad;
            var high=hub.Center+pad;
            foreach (var batch in Batches)
                if (batch.Near(low,high))
                    foreach (var cut in batch.Cuts) Connect(hub,batch,cut);
            RefreshSteps(before);
            Flush();
        }

        // Only the course under the rifle sets its rest, not a taller bag behind the firer.
        internal float Rim(Vector2 at,Vector2 facing,out float lookout)
        {
            const float reach=2.6f;
            lookout=float.NegativeInfinity;
            var pad=Vector2.one*reach;
            var across=Vector2.Perpendicular(facing);
            float top=float.NegativeInfinity;
            foreach (var batch in Batches)
                if (batch.Near(at-pad,at+pad))
                    foreach (var cut in batch.Cuts)
                    foreach (var bag in cut.Bags)
                    {
                        var off=bag.At.Ground()-at;
                        if (off.sqrMagnitude>=reach*reach || Vector2.Dot(off,facing)<0) continue;
                        float width=bag.Half*Mathf.Abs(Vector2.Dot(across,bag.Along))+
                            bag.Width*Mathf.Abs(Vector2.Dot(facing,bag.Along));
                        // The lookout scans across the row. Only the bags under the rifle support its barrel.
                        float crest=bag.At.y+bag.Rise+Mathf.Abs(bag.Tilt);
                        lookout=Mathf.Max(lookout,crest);
                        if (Mathf.Abs(Vector2.Dot(off,across))<=width) top=Mathf.Max(top,crest);
                    }
            return top;
        }

        void RefreshSteps(int before)
        {
            for (int i=before;i<Steps.Count;i++) Refresh(Steps[i].Foot,Steps[i].Sill);
        }

        Line Reaching(Vector2 a) => lines.Find(line=>!line.Closed && (line[^1]-a).sqrMagnitude<1e-4f);

        // What a line that starts here goes on from.
        internal Look Origin(Vector2 a,Vector2 ahead)
        {
            if (Reaching(a) is not { } run) return new Look(Hash(a),0,0,0,true);
            var last=run.Tip.Cuts[^1];
            var back=last.B-last.A;
            bool turn=BattleMath.Angle(back,ahead)>BayTurn;
            return new Look(run.Seed,last.Key+1,last.Bay+(turn ? 1 : 0),turn ? 0 : last.Along+back.magnitude,turn);
        }
        internal const float BayTurn=12;

        // The work is over. What nobody has met gets its round end.
        internal void Settle(Assignment job)
        {
            foreach (var run in lines)
            {
                if (run.Job!=job) continue;
                run.Job=null;
                if (!run.Behind && !run.Ahead) continue;
                run.Behind=run.Ahead=false;
                foreach (var batch in Batches)
                {
                    if (batch.Cuts[0].Run!=run) continue;
                    foreach (var cut in batch.Cuts)
                        if (cut.Index==0 || cut.Index==run.Count-2) { cut.Revision++; batch.Revision++; }
                }
            }
        }

        internal void Add(Vector2 a,Vector2 b,int front,bool deferBanks=false,Dug dug=null)
        {
            if ((b-a).sqrMagnitude<1e-6f) return;
            var run=Reaching(a);
            var look=dug?.Look ?? Origin(a,b-a);
            if (run==null) lines.Add(run=new Line(a,look.Seed,front) { Behind=dug?.Behind==true });
            a=run[^1];
            if ((b-a).sqrMagnitude<1e-6f) return;
            int index=run.Count-1;
            run.Append(b);
            var low=Vector2.Min(a,b);
            var high=Vector2.Max(a,b);
            var added=new Cut { Run=run,Index=index,Mid=(a+b)*.5f,Reach=(b-a).magnitude*.5f+JoinRadius,Pending=true,
                Key=look.Key,Bay=look.Bay,BayStart=look.Turn,Along=look.Along };
            if (dug!=null)
            {
                run.Job=dug.Job;
                run.Ahead=dug.Ahead;
                if (dug.ByHand) added.Since=dug.Tick;
            }
            if (run.Tip==null || run.Tip.Cuts.Count==ChunkCuts)
                Batches.Add(run.Tip=new Batch { Low=low,High=high });
            var tip=run.Tip;
            tip.Cuts.Add(added);
            tip.Include(added);
            var next=dug==null ? null : lines.Find(line=>line!=run && line.Job==dug.Job && line[0].Equals(b));
            if (next!=null)
            {
                foreach (var batch in Batches)
                {
                    if (batch.Cuts[0].Run!=next) continue;
                    foreach (var cut in batch.Cuts) (cut.Run,cut.Index)=(run,cut.Index+index+1);
                }
                run.Weld(next);
                lines.Remove(next);
            }
            // The steps stand on ground that this cut lowers.
            foreach (var step in Steps)
                if (Battlefield.DistanceToLine(step.Foot,a,b)<=CutReach+(step.Sill-step.Foot).magnitude) step.Batch.Revision++;
            int before=Steps.Count;
            if (run.Closed && index+1==Skirmish.PostRingSides)
                foreach (var hub in map.TrenchHubs)
                {
                    if (!hub.Plan.Ring || Mathf.Abs((hub.Center-b).magnitude-Skirmish.PostRadius)>.01f) continue;
                    // The clockwise ring has an outward lip all the way
                    // around. Open the inner wall at the deck's steps.
                    run.Ring=true;
                    run.Front=1;
                    AddStep(tip,hub.Sill(0),hub.Center+hub.Normal(0)*1.1f);
                    break;
                }
            bool single=pending.Count==0 && !run.Closed && next==null;
            Refresh(a,b,added);
            pending.Add((tip,added));
            foreach (var hub in map.TrenchHubs) Connect(hub,tip,added);
            RefreshSteps(before);
            if (!deferBanks) Flush(single && Steps.Count==before && run.Openings.Count==0 ? added : null);
        }

        // Rings and entrances are dug synchronously. Survey each affected bank once after the last cut.
        internal void Flush(Cut extension=null)
        {
            foreach (var (batch,cut) in pending)
            {
                cut.Pending=false;
                if (Survey(cut,extension))
                {
                    cut.Revision++;
                    batch.Revision++;
                }
                batch.Include(cut);
                batch.Surveyed=batch.Cuts.Count;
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
                // New cuts already await their first survey. Only a different run can add a join.
                var other=batch.Cuts[0].Run;
                // Two stretches of one work are welded once they meet. They never open each other's banks.
                bool joining=added!=null && other!=run && (run.Job==null || other.Job!=run.Job);
                int count=joining ? batch.Cuts.Count : batch.Surveyed;
                if (count==0 || other!=ring && !batch.Near(low,high)) continue;
                for (int i=0;i<count;i++)
                {
                    var cut=batch.Cuts[i];
                    if (joining)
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

        // Everything dug close enough to take a piece of this cut's banks.
        internal void Around(Cut cut,List<(Vector2 a,Vector2 b,float width)> nearby)
        {
            nearby.Clear();
            var pad=Vector2.one*cut.Reach;
            var low=cut.Mid-pad;
            var high=cut.Mid+pad;
            foreach (var batch in Batches)
                if (batch.Near(low,high))
                    foreach (var other in batch.Cuts)
                        if (other!=cut && Battlefield.DistanceToLine(cut.Mid,other.A,other.B)<=cut.Reach)
                            nearby.Add((other.A,other.B,CrestOuter));
            foreach (var hub in map.TrenchHubs)
                if (hub.Gun && hub.Floor is var floor && Battlefield.DistanceToLine(cut.Mid,floor.a,floor.b)<=cut.Reach) nearby.Add(floor);
            foreach (var step in Steps)
                if (Battlefield.DistanceToLine(cut.Mid,step.Foot,step.Sill)<=cut.Reach) nearby.Add((step.Foot,step.Sill,StepWidth));
        }

        // False when this cut is certain to be as it was.
        bool Survey(Cut cut,Cut extension)
        {
            var run=cut.Run;
            int i=cut.Index;
            var a=cut.A;
            var b=cut.B;
            Debug.Assert(cut.Mid.Equals((a+b)*.5f));
            var bank=new BankSection(cut);

            // Only the old tip gained a mitre. Farther back on an open run, a single
            // extension can change it only by cutting one of the sampled ribs, or the round
            // of earth at its start.
            if (extension!=null && run==extension.Run && i+1<extension.Index)
            {
                var from=extension.A;
                var to=extension.B;
                bool Intact(int side)
                {
                    float span=bank.Span(side);
                    if (span<=0) return true;
                    int count=RibCount(span);
                    var first=bank.Start*side;
                    var last=bank.End*side;
                    for (int j=0;j<=count;j++)
                    {
                        var (at,edge)=Rib(a,b,first,last,j,count);
                        // From the crest out to the loose toe.
                        if (Undercut(at+edge*(LipHalf+Spill*.5f),from,to,CrestOuter+Spill*.5f*edge.magnitude)) return false;
                    }
                    return true;
                }
                bool rounded=i==0 || cut.Entry.bank==default;
                if (!(rounded && Undercut(a,from,to,LipHalf+Spill+CrestOuter)) && Intact(-1) && Intact(1)) return false;
            }
            float reach=BankReach(bank.Length,bank.Start,bank.End);
            cut.Reach=run.Ring ? Mathf.Max(reach,RingReach(bank.Length)) : reach;
            Around(cut,nearby);

            next.Clear();
            for (int side=-1;side<=1;side+=2)
            {
                bool front=side==run.Front;
                if (front && run.Ring && RingGap(i)) continue;
                float span=bank.Span(side);
                if (span<=0) continue;
                FindRibs(a,b,bank.Start*side,bank.End*side,span,nearby,ribs,exposed);
                foreach (var (first,last) in exposed)
                {
                    float from=(float)first/(ribs.Count-1), to=(float)last/(ribs.Count-1);
                    if (run.Ring && front)
                    {
                        RingRim(cut,bank.Left*side,from,to);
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
                    Parapet(cut,bank,from,to,side);
                }
            }
            map.SetBank(cut,next);
            return true;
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
            float c = BattleMath.Cos(radians), s = BattleMath.Sin(radians);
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

        internal static bool Uncut(Vector2 point,List<(Vector2 a,Vector2 b,float width)> nearby)
        {
            foreach (var (a,b,width) in nearby)
                if (Undercut(point,a,b,width)) return false;
            return true;
        }

        static int RibCount(float span) => Mathf.Max(1,Mathf.RoundToInt(span/.32f));

        static (Vector2 at,Vector2 edge) Rib(Vector2 a,Vector2 b,Vector2 start,Vector2 end,int i,int count)
        {
            if (i==count) return (b,end);
            float t=(float)i/count;
            return (Vector2.Lerp(a,b,t),Vector2.Lerp(start,end,t));
        }

        // Check the same ribs the bank will use. A junction can expose
        // either end of a bank, including only part of a rounded corner.
        internal static void FindRibs(Vector2 a,Vector2 b,Vector2 start,Vector2 end,float span,
            List<(Vector2 a,Vector2 b,float width)> nearby,
            List<(Vector2 at,Vector2 edge)> ribs,List<(int first,int last)> exposed)
        {
            exposed.Clear();
            ribs.Clear();
            bool rounded=a==b;
            int count=RibCount(span), first=-1;
            for (int i=0;i<=count;i++)
            {
                var (at,edge)=Rib(a,b,start,end,i,count);
                if (rounded && i!=0 && i!=count) edge.Normalize();
                ribs.Add((at,edge));
                bool clear=Uncut(at+edge*LipHalf,nearby);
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

        static bool RingGap(int i)
        {
            const int quarter=Skirmish.PostRingSides/4;
            return i%quarter>=quarter-2;
        }

        // Three staggered courses on the same four arcs as the preview.
        // Follow the crest, keeping the landing axes free even before a spur arrives.
        void RingRim(Cut cut,Vector2 outward,float from,float to)
        {
            var run=cut.Run;
            int i=cut.Index;
            var chord=cut.B-cut.A;
            var dir=chord.normalized;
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
                var spot=cut.Mid+chord*((t-.5f)*(1+lip/Skirmish.PostRadius))+outward*lip;
                if (run.Open(spot,1.15f)) continue;
                int piece = (int)Hash(spot);
                float y=map.DugHeight(spot)+.064f+row*.146f;
                var along=Rotate(dir,(Roll(run.Seed,i,220+row*2+k)-.5f)*.12f);
                next.Add(new Sack(spot.World(y),along,.34f,0,.081f,.205f,piece));
            }
        }

        // Bags lie closed along the crest that faces the enemy: a course across it, and on that a second one along it
        // that comes and goes. A few loose ones lie on the rear. They count from the start of the bay, so a line dug in
        // short pieces gets the same row as one dug by the metre.
        void Parapet(Cut cut,in BankSection bank,float from,float to,int side)
        {
            const float half=.27f, headers=.24f, pitch=.46f, stretch=1.4f, LevelTop=.44f;
            var run=cut.Run;
            bool front=side==run.Front;
            float along=cut.Along, length=bank.Length, span=bank.Span(side);
            var outward=bank.Left*side;
            float runs=along+length+(cut.Index==run.Count-2 && !run.Closed ? 0 : half);
            Vector3 OnBank(float t)
            {
                float p=Mathf.Clamp01((t-from)/(to-from))*(crest.Count-1);
                int j=Mathf.Min((int)p,crest.Count-2);
                return Vector3.LerpUnclamped(crest[j],crest[j+1],p-j);
            }
            for (int course=0;course<(front ? 2 : 1);course++)
            {
                float start=course==0 ? pitch*.5f : pitch, wide=course==0 && front ? headers : half;
                for (int n=Mathf.CeilToInt((along-start)/pitch);n*pitch+start<along+length;n++)
                {
                    if (n<0) continue;
                    float place=n*pitch+start, t=(place-along)/length;
                    int lot=cut.Bay*4099+n;
                    // Keep off the edge of a junction, and never lay the upper one over an end.
                    float room=course==0 ? half : half+pitch*.5f;
                    if (from>0 && (t-from)*span<room || to<1 && (to-t)*span<room || t<from || t>to ||
                        course==1 && place+pitch*.5f>runs) continue;
                    // Low and built-up stretches take turns.
                    int patch=cut.Bay*4099+Mathf.FloorToInt(place/stretch);
                    if (course==1 && (Roll(run.Seed,patch,740)<.35f || Roll(run.Seed,lot,741)<.08f) ||
                        !front && (Roll(run.Seed,patch,742)<.45f || Roll(run.Seed,lot,743)<.25f)) continue;
                    var spot=OnBank(t);
                    if (run.Open(spot.Ground(),1.4f+(course==0 ? 0 : pitch*.5f))) continue;
                    float reach=half/length, tilt=(OnBank(t+reach).y-OnBank(t-reach).y)*.5f;
                    spot+=(outward*((Roll(run.Seed,lot,720+course)-.5f)*.1f)).World(course==0 ? .05f : .165f);
                    // They level the upper course, so that everybody can see over it.
                    if (course==1) spot.y=Mathf.Min(spot.y,map.RootHeight(spot.Ground(),LevelTop)-.062f-Mathf.Abs(tilt));
                    var way=Rotate(bank.Direction,(Roll(run.Seed,lot,730+course)-.5f)*.3f);
                    next.Add(new Sack(spot,way,wide,tilt*wide/half,course==0 ? .065f : .062f,
                        course==0 && front ? headers : .15f,(int)Hash(spot.Ground())+course));
                }
            }
        }
    }
}
