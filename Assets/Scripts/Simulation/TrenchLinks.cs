using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum TrenchShape { Zigzag, Bays, Drawn, Straight }

    // The same four landings are used by the cursor, the work order and the
    // finished boards. Keep the trough and its spoil outside the foundation.
    internal readonly struct TrenchHub
    {
        public const float Apron = 2.35f;
        const float GunLip=.55f;
        // A bunker's own way down runs on past the port, with its stairs in the far end.
        const float Passage=1.5f;
        public readonly Vector2 Center;
        public readonly Blueprint Plan;
        public readonly int Side;
        readonly Vector2 back, right;
        internal readonly Site site;
        readonly Structure host;
        readonly bool main;
        public bool Active => site?.Lost!=true && host?.Collapsed!=true;
        internal bool Gun => Plan.Gun;
        internal int Faces => Gun ? 1 : 4;
        // The second landing of a bunker that dug its own way down climbs to the open ground.
        internal int Landings => Gun && host?.OwnPassage==true ? 2 : Faces;
        internal Structure Entrance => Gun ? host : null;
        internal bool HasLanding => Active && (!Gun || host?.LinkedEntrance==true);
        internal float LandingReach => Plan.Radius+4;
        public string Name => site?.Name ?? Plan.Name;

        public TrenchHub(Blueprint plan,Vector2 center,float yaw,int side,Site site=null,Structure host=null,bool main=false)
        {
            (Plan,Center,Side)=(plan,center,side);
            (this.site,this.host,this.main)=(site,host,main);
            back=Footprint.ToWorld(Vector2.down,Vector2.zero,yaw);
            right=Vector2.Perpendicular(back);
        }

        public Vector2 Normal(int face) => face switch { 0=>back, 1=>right, 2=>-back, _=>-right };
        public Vector2 Sill(int face) => Center+Normal(face)*(Plan.Ring ? Skirmish.PostRadius : Plan.Edge(face));
        public Vector2 Port(int face) => Gun && host is { LinkedEntrance:true } ? host.Door :
            Center+Normal(face)*(main ? Plan.MainApron : Plan.Edge(face)+Apron);

        internal Vector2 GunCutEnd => Sill(0)+back*GunLip;

        // Set on the line of a trench, a nest's own floor takes the place of a stretch of it. The way round behind leaves
        // this far to either side, with room for the bunker it can become, and passes the door.
        internal static float Bypass => Blueprint.Of(Works.Bunker).Width*.5f+Clear;
        static float Clear => Blueprint.Of(Works.Trench).Width*.5f+.04f;

        // The ground a gun stands on, as a line and how far it reaches to each side of it.
        internal (Vector2 a,Vector2 b,float width) Floor
        {
            get
            {
                float half=Plan.Depth*.5f+.2f;
                var end=right*(Plan.Width*.5f+.2f-.5f*half);
                return (Center-end,Center+end,half);
            }
        }

        internal void Behind(Vector2 from,Vector2 to,List<Vector2> path)
        {
            path.Clear();
            var across=right*(Vector2.Dot(to-from,right)<0 ? -1 : 1);
            var corner=Center+back*(Blueprint.Of(Works.Bunker).Depth*.5f+Clear);
            path.Add(from);
            path.Add(corner-across*Bypass);
            path.Add(Port(0)-across*2);
            path.Add(Port(0));
            path.Add(Port(0)+across*2);
            path.Add(corner+across*Bypass);
            path.Add(to);
        }

        // The last grid cell of a gun belongs to its indoor route.
        internal Vector2 Approach(int face) => Gun ? Sill(face)+back*1.45f : Sill(face);

        // Both stairs meet the cut at the port, even when the treads start farther back.
        internal (Vector2 port,Vector2 foot,Vector2 sill,Structure gun) Landing(int face)
        {
            var port=Port(Gun ? 0 : face);
            if (Gun && face==1) return (port,port+back*Battlefield.StairFoot,port+back*(Battlefield.StairTop+.1f),null);
            return (port,port,Sill(face),Entrance);
        }

        public static bool ClearApproach(Battlefield map,Vector2 port,Vector2 sill) =>
            map.Routes.OpenSegment(port,sill,Travel.Foot);

        internal static bool InCutBounds(Vector2 p,Vector2 a,Vector2 b,float radius) =>
            p.x>=Mathf.Min(a.x,b.x)-radius && p.x<=Mathf.Max(a.x,b.x)+radius &&
            p.y>=Mathf.Min(a.y,b.y)-radius && p.y<=Mathf.Max(a.y,b.y)+radius;

        // The line and the post can finish in either order. Only extend a
        // real cut at a landing, never a proposed or cancelled connection.
        public void JoinPost(Battlefield map,Vector2 a,Vector2 b)
        {
            if (Gun ? host is not { LinkedEntrance:false } : !Plan.Ring) return;
            float reach=Plan.Edge(0)+Apron+.51f;
            if (!Active || !InCutBounds(Center,a,b,reach+.01f) || Battlefield.DistanceToLine(Center,a,b)>reach) return;
            for (int face=0;face<Faces;face++)
            {
                var port=Port(face);
                if (Battlefield.DistanceToLine(port,a,b)>TrenchBanks.JoinRadius) continue;
                var sill=Sill(face);
                if (Gun)
                {
                    if (!ClearApproach(map,port,Approach(face))) return;
                    sill=GunCutEnd;
                    host.LinkEntrance(map,port);
                }
                else if (TrenchWalk.OnFloor(map,port,sill) || !ClearApproach(map,port,sill)) continue;
                Cut(map,port,sill);
                map.Banks.Flush();
            }
        }

        void Cut(Battlefield map,Vector2 from,Vector2 to)
        {
            int count=Mathf.CeilToInt((from-to).magnitude);
            var previous=from;
            for (int i=1;i<=count;i++)
            {
                var end=Vector2.Lerp(from,to,i/(float)count);
                map.Dig(previous,end,deferBanks:true,side:Side);
                previous=end;
            }
        }

        // The floor of a bunker lies a metre down. Without a trench at its door it
        // needs a cut of its own, or its crew would sink through the ground.
        internal void DigPassage(Battlefield map)
        {
            var port=Port(0);
            host.LinkEntrance(map,port);
            host.OwnPassage=true;
            map.Dig(port+back*Passage,port,deferBanks:true,side:Side,stairs:true);
            Cut(map,port,GunCutEnd);
            map.Banks.Flush();
        }

        internal Vector2 PassagePoint(float t) => Port(0)+back*(t*(Battlefield.StairTop+.4f));
        public bool Contains(Vector2 p,float margin)
        {
            var d=p-Center;
            return Mathf.Abs(Vector2.Dot(d,right))<=Plan.Width*.5f+margin &&
                Mathf.Abs(Vector2.Dot(d,back))<=Plan.Depth*.5f+margin;
        }
    }

    internal readonly struct TrenchEnd
    {
        public readonly Vector2 Point, Sill;
        public readonly string Name;
        public readonly bool Planned;
        public bool Attached => Name!=null;
        public readonly int Trimmed;
        public TrenchEnd(Vector2 point,string name=null,bool planned=false,Vector2? sill=null,int trimmed=0) =>
            (Point,Name,Planned,Sill,Trimmed)=(point,name,planned,sill ?? point,trimmed);
    }

    // Posts sit on the surveyed centre line, but a walk can also use the
    // floor beside a blocked centre, or where two excavations overlap.
    internal sealed class TrenchWalk
    {
        internal const int SamplesPerMetre=4;
        readonly Queue<Vector2Int> frontier=new();
        // The 1280 by 1024 map uses 5120 by 4096 quarter-metre samples.
        // Pack each coordinate once for the eight neighbour probes per step.
        static int Index(Vector2Int p) => (p.y<<16)|(ushort)p.x;
        readonly Dictionary<int,Vector2Int> parent=new();
        Vector2Int root;
        Vector2 origin;
        PostSearch activePosts;
        bool obstructed;

        static bool DipsBelowFloor(float a,float mid,float b)
        {
            float curve=2*(a+b-2*mid), slope=b-a;
            return curve>Mathf.Abs(slope) && mid-slope*slope/(4*curve)<Battlefield.TrenchFloor;
        }

        internal static bool OnFloor(Battlefield map,Vector2 from,Vector2 to)
        {
            // CutWeight is bilinear in each half-metre brush cell. A line
            // through one cell is quadratic, with at most one interior low.
            static float Boundary(float at,float delta) => delta==0 ? float.PositiveInfinity :
                ((delta>0 ? Mathf.Floor(at)+1 : Mathf.Ceil(at)-1)-at)/delta;
            var span=(to-from)*2;
            float x=Boundary(from.x*2,span.x), y=Boundary(from.y*2,span.y);
            float a=map.CutWeight(from), start=0;
            if (a<Battlefield.TrenchFloor) return false;
            while (true)
            {
                float end=Mathf.Min(1,Mathf.Min(x,y));
                float b=map.CutWeight(end>=1 ? to : Vector2.Lerp(from,to,end));
                if (b<Battlefield.TrenchFloor) return false;
                if (span.x!=0 && span.y!=0)
                {
                    float mid=map.CutWeight(Vector2.Lerp(from,to,(start+end)*.5f));
                    if (DipsBelowFloor(a,mid,b)) return false;
                }
                if (end>=1) return true;
                if (end==x) x+=1/Mathf.Abs(span.x);
                if (end==y) y+=1/Mathf.Abs(span.y);
                start=end;
                a=b;
            }
        }

        // A walker already pressed against a body can back out of contact.
        static bool ClearsBody(Vector2 from,Vector2 to,Person body)
        {
            var away=Skirmish.FromBody(from-body.Position,body.Facing);
            if (Skirmish.FromBody(to-body.Position,body.Facing).sqrMagnitude<Skirmish.BodyGapSquared) return false;
            if (away.sqrMagnitude<Skirmish.BodyGapSquared) return Vector2.Dot(to-from,away)>=0;
            return Skirmish.LaneGap(body,from,to)>=Skirmish.BodyGap;
        }

        internal static bool Open(Battlefield map,Vector2 from,Vector2 to,RoadUser obstacle=null,Person body=null) =>
            OnFloor(map,from,to) && Clear(map,from,to,obstacle,body);

        static bool Clear(Battlefield map,Vector2 from,Vector2 to,RoadUser obstacle,Person body) =>
            map.Routes.OpenSegment(from,to,Travel.Foot) &&
            (obstacle==null || !obstacle.BlocksWalk(from,to)) &&
            (body==null || ClearsBody(from,to,body));

        internal void Begin(Vector2 at)
        {
            // Movement and route drawing can borrow this same walk between previews.
            activePosts=null;
            obstructed=false;
            origin=at;
            root=Vector2Int.RoundToInt(at*SamplesPerMetre);
            frontier.Clear();
            parent.Clear();
            frontier.Enqueue(root);
            parent.Add(Index(root),root);
        }

        Vector2 Point(Vector2Int key) => key==root ? origin : (Vector2)key/SamplesPerMetre;

        internal bool Next(Battlefield map,out Vector2Int key,out Vector2 point,RoadUser obstacle=null,Person body=null,
            bool floorOnly=false,int stride=1)
        {
            if (!frontier.TryDequeue(out key)) { point=default; return false; }
            point=Point(key);
            // Adjacent quarter-metre grid samples share one brush cell. Only
            // a diagonal can dip between them. The exact root can be off-grid.
            bool adjacent=stride==1 && key!=root;
            float a=adjacent ? map.CutWeight(point) : 0;
            for (int y=-1;y<=1;y++)
            for (int x=-1;x<=1;x++)
            {
                if (x==0 && y==0) continue;
                var near=key+new Vector2Int(x*stride,y*stride);
                int index=Index(near);
                if (parent.ContainsKey(index)) continue;
                var end=(Vector2)near/SamplesPerMetre;
                if (adjacent)
                {
                    float b=map.CutWeight(end);
                    if (a<Battlefield.TrenchFloor || b<Battlefield.TrenchFloor ||
                        x!=0 && y!=0 && DipsBelowFloor(a,map.CutWeight((point+end)*.5f),b)) continue;
                }
                else if (!OnFloor(map,point,end)) continue;
                if (!floorOnly && !Clear(map,point,end,obstacle,body))
                {
                    obstructed=true;
                    continue;
                }
                parent.Add(index,key);
                frontier.Enqueue(near);
            }
            return true;
        }

        internal enum Passage { Separate, Clear, Blocked }

        // Only the reverse graph is shared. Each member still tests its own join.
        internal sealed class PostSearch
        {
            internal readonly TrenchWalk Floor=new();
            internal bool Started,FloorStarted;
            (Vector2 post,(int,int,int) terrain) target;

            internal void Prepare(Battlefield map,Vector2 post)
            {
                var next=(post,map.RefugeTerrain);
                if (target.Equals(next)) return;
                target=next;
                Started=FloorStarted=false;
            }
        }

        bool Joined(Battlefield map,Vector2 from,bool floorOnly)
        {
            const float radius=Battlefield.TrenchFloorRadius;
            var low=Vector2Int.CeilToInt((from-Vector2.one*radius)*SamplesPerMetre);
            var high=Vector2Int.FloorToInt((from+Vector2.one*radius)*SamplesPerMetre);
            // The exact, possibly off-grid root was already tested by the direct join.
            for (int y=low.y;y<=high.y;y++)
            for (int x=low.x;x<=high.x;x++)
            {
                var key=new Vector2Int(x,y);
                if (!parent.ContainsKey(Index(key))) continue;
                var point=Point(key);
                if ((point-from).sqrMagnitude<=radius*radius &&
                    (floorOnly ? OnFloor(map,from,point) : Open(map,from,point))) return true;
            }
            return false;
        }

        internal Passage PassageTo(Battlefield map,Vector2 from,Vector2 to,List<Vector2> path,PostSearch posts=null)
        {
            // An occupied destination must still stop the order, even across a gap.
            if (!map.MayShareFloor(from,to) && map.Routes.Free(to,Travel.Foot)) return Passage.Separate;
            if (Plan(map,from,to,path,posts:posts)) return Passage.Clear;
            if (map.CutWeight(from)<Battlefield.TrenchFloor || map.CutWeight(to)<Battlefield.TrenchFloor)
                return Passage.Separate;
            // Only a gap in the excavation permits a crossing over open ground.
            if (!map.Routes.Free(to,Travel.Foot) || OnFloor(map,from,to)) return Passage.Blocked;
            // With no obstructed edges the failed walk exhausted the entire floor.
            // Shared searches can still have untested joins from another walker.
            if (posts==null && !obstructed && map.Routes.Free(from,Travel.Foot)) return Passage.Separate;
            var floor=posts?.Floor ?? this;
            if (posts==null || !posts.FloorStarted)
            {
                floor.Begin(to);
                if (posts!=null) posts.FloorStarted=true;
            }
            else if (floor.Joined(map,from,true)) return Passage.Blocked;
            const float radius=Battlefield.TrenchFloorRadius;
            while (floor.Next(map,out _,out var point,floorOnly:true))
                if ((point-from).sqrMagnitude<=radius*radius && OnFloor(map,from,point)) return Passage.Blocked;
            return Passage.Separate;
        }

        // Search back from the exact destination. Only straighten a bend if the
        // entire shortcut is both on the floor and clear of foot obstacles.
        internal bool Plan(Battlefield map,Vector2 from,Vector2 to,List<Vector2> path,RoadUser obstacle=null,Person body=null,
            PostSearch posts=null)
        {
            if (map.CutWeight(from)<Battlefield.TrenchFloor || map.CutWeight(to)<Battlefield.TrenchFloor ||
                obstacle!=null && obstacle.Touches(to) || body!=null && !ClearsBody(to,to,body) ||
                !map.Routes.Free(to,Travel.Foot) || !map.Routes.Free(from,Travel.Foot)) return false;
            if (Open(map,from,to,obstacle,body))
            {
                path?.Clear();
                path?.Add(to);
                return true;
            }
            if (posts==null || !posts.Started || activePosts!=posts)
            {
                Begin(to);
                activePosts=posts;
                if (posts!=null) posts.Started=true;
            }
            else if (Joined(map,from,false)) return true;
            float join=body!=null ? Skirmish.BodyGap+1f/SamplesPerMetre : Battlefield.TrenchFloorRadius;
            while (Next(map,out var key,out var point,obstacle,body))
            {
                if ((point-from).sqrMagnitude>join*join || !OnFloor(map,from,point)) continue;
                if (!Clear(map,from,point,obstacle,body))
                {
                    obstructed=true;
                    continue;
                }
                if (path!=null) Trace(map,from,key,path,obstacle,body);
                return true;
            }
            return false;
        }

        void Trace(Battlefield map,Vector2 from,Vector2Int key,List<Vector2> path,RoadUser obstacle=null,Person body=null,
            bool includeStart=false)
        {
            path.Clear();
            if (includeStart) path.Add(from);
            var point=Point(key);
            while (key!=root)
            {
                key=parent[Index(key)];
                var next=Point(key);
                if (!Open(map,from,next,obstacle,body))
                {
                    path.Add(point);
                    from=point;
                }
                point=next;
            }
            path.Add(origin);
        }

        readonly List<Vector2> span=new(), approach=new();

        static Vector2 Landing(Battlefield map,Vector2 at,float reach,int side)
        {
            if (side==0 && map.CutWeight(at)>=Battlefield.TrenchFloor) return at;
            float nearest=reach*reach;
            var landing=side==0 ? at : default;
            foreach (var cut in map.Cuts)
            {
                if (side!=0 && (cut.side==0 || map.Layout.Alliance(cut.side)!=map.Layout.Alliance(side))) continue;
                var point=Battlefield.NearestOnLine(at,cut.a,cut.b);
                float gap=(point-at).sqrMagnitude;
                if (gap>=nearest || !map.Routes.Free(point,Travel.Foot)) continue;
                landing=point;
                nearest=gap;
            }
            return landing;
        }

        // Two friendly landings can be linked by a captured or hostile branch.
        bool FriendlyFloor(Battlefield map,int side)
        {
            map.Banks.IndexCuts();
            for (int i=1;i<span.Count;i++)
            {
                int steps=Mathf.CeilToInt(Vector2.Distance(span[i-1],span[i])/Battlefield.TrenchFloorRadius);
                for (int j=0;j<steps;j++)
                {
                    var at=Vector2.Lerp(span[i-1],span[i],j/(float)steps);
                    var key=Vector2Int.RoundToInt(at*SamplesPerMetre);
                    if (!Friendly(key)) return false;
                }
            }
            return true;

            bool Friendly(Vector2Int key)
            {
                int reach=Mathf.CeilToInt(Battlefield.TrenchFloorRadius*SamplesPerMetre);
                for (int y=-reach;y<=reach;y++)
                for (int x=-reach;x<=reach;x++)
                {
                    if (!map.Banks.Posts.TryGetValue(key+new Vector2Int(x,y),out var post)) continue;
                    int owner=map.Cuts[post.run].side;
                    if (owner!=0 && map.Layout.Alliance(owner)==map.Layout.Alliance(side)) return true;
                }
                return false;
            }
        }

        // A runner can leave the cut early. Remember the closest reachable
        // floor on this side if the other landing is beyond a gap.
        bool RunnerSpan(Battlefield map,Vector2 start,Vector2 end,Vector2 goal,int budget)
        {
            span.Clear();
            if (Open(map,end,start))
            {
                span.Add(end);
                span.Add(start);
                return true;
            }
            Begin(start);
            var nearest=root;
            float gap=(goal-start).sqrMagnitude;
            // Sample every half metre and bound the work by the length of the trip.
            while (budget-- > 0 && Next(map,out var key,out var point,stride:2))
            {
                if ((point-end).sqrMagnitude<.5f && Open(map,end,point))
                {
                    Trace(map,end,key,span,includeStart:true);
                    return true;
                }
                float distance=(point-goal).sqrMagnitude;
                if (distance>=gap) continue;
                nearest=key;
                gap=distance;
            }
            if (nearest!=root)
            {
                var stop=Point(nearest);
                Trace(map,stop,nearest,span,includeStart:true);
            }
            return false;
        }

        // Start at either end. A disconnected ring, an unfinished spur or a
        // closed bend can still leave a useful stretch on the other side.
        internal bool RunnerPath(Battlefield map,Vector2 from,Vector2 to,List<Vector2> path,
            out (Vector2 entry,Vector2 exit) link,int marchingSide=0)
        {
            link=default;
            float direct=Vector2.Distance(from,to);
            var nav=map.Routes;
            if (direct<3 || !nav.Free(from,Travel.Foot) || !nav.Free(to,Travel.Foot)) return false;
            bool march=marchingSide!=0;
            var entry=Landing(map,from,march ? Battlefield.CutRadius : direct,marchingSide);
            if (entry==default) return false;
            if (march && map.CutWeight(from)>=Battlefield.TrenchFloor) entry=from;
            var exit=Landing(map,to,direct,marchingSide);
            if (entry==exit || map.CutWeight(entry)<Battlefield.TrenchFloor ||
                map.CutWeight(exit)<Battlefield.TrenchFloor) return false;

            bool Join(Vector2 a,Vector2 b,bool first,ref float cost)
            {
                if (a==b) return true;
                if (nav.OpenSegment(a,b,Travel.Foot))
                {
                    cost+=Vector2.Distance(a,b);
                    if (!first) span.Add(b);
                    return true;
                }
                if (!nav.TryFootDetour(a,b,approach)) return false;
                cost+=Vector2.Distance(a,approach[0])+Assignment.PathLength(approach);
                if (first)
                {
                    // The approach ends at the first covered point. Only prepend detour bends.
                    span[0]=approach[^1];
                    approach.RemoveAt(approach.Count-1);
                    if (approach.Count>0) span.InsertRange(0,approach);
                }
                else span.AddRange(approach);
                return true;
            }

            // A metre exposed costs twice a metre in cover. Keep the open
            // walk when the detour saves less than a metre of exposure.
            const float coveredCost=.5f;
            float best=direct-1;
            bool found=false;
            int budget=Mathf.CeilToInt(direct*16);
            // A march must start on our connected stretch. A runner can also join from the far side.
            for (int side=march ? 1 : 0;side<2;side++)
            {
                bool joined=side==0 ? RunnerSpan(map,exit,entry,from,budget) : RunnerSpan(map,entry,exit,to,budget);
                if (span.Count==0) continue;
                if (side!=0) span.Reverse();
                float length=Assignment.PathLength(span);
                float cost=length*coveredCost;
                var enter=span[0];
                var leave=span[^1];
                if (cost+Vector2.Distance(from,enter)+Vector2.Distance(leave,to)<best &&
                    (!march || FriendlyFloor(map,marchingSide)) &&
                    Join(from,enter,true,ref cost) && Join(leave,to,false,ref cost) && cost<best &&
                    // Spend at most the runner's cover saving on the direct trip as extra walking distance.
                    (!march || cost+length*(1-coveredCost)<=direct*(2-coveredCost)))
                {
                    best=cost;
                    path.Clear();
                    if (from!=enter) path.AddRange(span);
                    else for (int i=1;i<span.Count;i++) path.Add(span[i]);
                    Debug.Assert(path.Contains(leave) && path[^1]==to);
                    link=(enter,leave);
                    found=true;
                }
                if (joined) break;
            }
            return found;
        }
    }

    internal sealed partial class Section
    {
        internal TrenchWalk TrenchPaths;
    }

    // What a trench occupant is doing while nothing is ordered of them.
    internal enum Vigil : byte { None, Resting, Watching, Alert }

    internal sealed partial class Person
    {
        bool trenchRoute;
        (Vector2 entry,Vector2 exit)? runnerCut;
        (int cuts,int foot) triedTrench;
        int postOrder=-1;
        bool OwnPost => postOrder==LastOrder || Team.TrenchOrder==LastOrder && Goal==MarchGoal;
        internal bool FollowingTrench => trenchRoute && Walking;

        void FollowTrench(bool covered=true)
        {
            cursor=0;
            tailCursor=-1;
            trenchRoute=InPassage=covered;
            Leg=(steps[0]-Position).normalized;
            Blocker=null;
        }

        bool RunningErrand => Posting==PostDuty.Runner && Errand!=RunnerLeg.None && ErrandOrder==LastOrder;

        bool RunnerRoute(Battlefield map,Vector2 point,int marchingSide=0)
        {
            triedTrench=(map.Cuts.Count,map.Routes.RevisionOf(Travel.Foot));
            // After a sustained jam, let the ordinary foot planner go around it.
            if (map.Cuts.Count==0 || Delayed) return false;
            Team.TrenchPaths ??= new TrenchWalk();
            if (!Team.TrenchPaths.RunnerPath(map,Position,point,steps,out var link,marchingSide)) return false;
            runnerCut=link;
            FollowTrench(Position==link.entry);
            return true;
        }

        // A trench is hardly wider than one man. Whoever already stands at his post in a comrade's way moves up to the further
        // one, and the comrade takes the post he leaves.
        bool ShoveUp(Battlefield map,int tick)
        {
            var mate=Blocker;
            if (!TrenchDuty || mate.Team!=Team || !mate.AtTrench || !mate.CanRelieve(tick)) return false;
            (MarchGoal,mate.MarchGoal)=(mate.MarchGoal,MarchGoal);
            mate.Accept(map,mate.MarchGoal,LastOrder);
            Accept(map,MarchGoal,LastOrder);
            return true;
        }

        // A body or vehicle can force a different bend. Preserve the open
        // walk from the end of the boards to the actual door.
        bool PassInTrench(Battlefield map,RoadUser obstacle=null,Person body=null)
        {
            if (runnerCut is not {} link)
                return Team.TrenchPaths.Plan(map,Position,destination,steps,obstacle,body);
            int end=steps.IndexOf(link.exit,cursor);
            bypass ??= new(12);
            if (end<0 || !Team.TrenchPaths.Plan(map,Position,link.exit,bypass,obstacle,body)) return false;
            steps.RemoveRange(0,end+1);
            steps.InsertRange(0,bypass);
            return true;
        }

        // InTrench describes a stationary pose. Check the actual ground
        // instead, including a new order received halfway round a bend.
        bool UseTrenchRoute(Battlefield map,Vector2 point,Duty next)
        {
            trenchRoute=false;
            runnerCut=null;
            triedTrench=default;
            if (next==Duty.Moving && RunningErrand)
            {
                if (!RunnerRoute(map,point)) return false;
                Duty=next;
                return true;
            }
            bool exact=ExactFootStop(point,next) || next==Duty.Moving && point==Goal &&
                Building is { LinkedEntrance:true } && point==Building.Door;
            if (!exact && (next!=Duty.Moving || point!=Goal || !OnMarch)) return false;
            if (map.CutWeight(Position)<Battlefield.TrenchFloor || map.CutWeight(point)<Battlefield.TrenchFloor)
            {
                if (exact || Team.Accepted.Purpose!=MovePurpose.Direct || Team.RunOrder==LastOrder ||
                    map.CutWeight(Position)<=0 || !RunnerRoute(map,point,Team.Side)) return false;
                Duty=next;
                return true;
            }
            triedTrench=(map.Cuts.Count,map.Routes.RevisionOf(Travel.Foot));
            Team.TrenchPaths ??= new TrenchWalk();
            if (exact)
            {
                var route=Team.TrenchPaths.PassageTo(map,Position,point,steps);
                if (route==TrenchWalk.Passage.Separate) return false;
                if (route==TrenchWalk.Passage.Blocked)
                {
                    BlockedFootStop(point,next);
                    return true;
                }
            }
            else if (!Team.TrenchPaths.Plan(map,Position,point,steps)) return false;
            FollowTrench();
            Duty=next;
            return true;
        }

        // A new cut may join two runs while a normal foot route is queued.
        void RejoinTrench(Battlefield map)
        {
            if (map.CutWeight(Position)<Battlefield.TrenchFloor)
            {
                triedTrench=default;
                return;
            }
            var target=Duty==Duty.Moving ? Goal : destination;
            if (triedTrench==(map.Cuts.Count,map.Routes.RevisionOf(Travel.Foot)) ||
                !UseTrenchRoute(map,target,Duty)) return;
            pendingFoot=startingOrder=false;
            if (!trenchRoute) return;
            destination=target;
            Short=false;
            plannedAt=triedTrench.foot;
            if (patient!=null) aidDistance=float.PositiveInfinity;
        }

        internal Vigil Vigil { get; private set; }
        // Intended bearing. Observation still uses the direction actually reached.
        internal Vector2 Outlook { get; private set; }
        internal int TrenchRun { get; private set; } = -1;
        internal int WatchSection;
        internal bool Watched;
        Vector2 surveyedAt=new(float.NaN,0), alertFace;
        int surveyRevision, openGround, openMask, watchUntil, relievedAt, standToAt, standDownAt;

        internal const int WatchRange=40;
        const int Handover=16;
        internal static readonly Vector2[] Compass=
        {
            Vector2.up, new Vector2(.7071f,.7071f), Vector2.right, new Vector2(.7071f,-.7071f),
            Vector2.down, new Vector2(-.7071f,-.7071f), Vector2.left, new Vector2(-.7071f,.7071f)
        };

        // Neighbours settling in can nudge someone without changing the view.
        internal bool Surveyed(Battlefield map) => surveyRevision==map.SightRevision && (Position-surveyedAt).sqrMagnitude<1;
        internal float WatchReach => 34-2*openGround;
        internal bool SharesOutlook(Person other) =>
            openMask==0 || other.openMask==0 || (other.openMask&openMask)!=0;
        // Alarmed, or already looking at or engaging a contact of their own.
        internal int RousedUntil(int tick) => Mathf.Max(alarmUntil,
            Target!=null || tick<LookUntil || tick<FireUntil ? tick+1 : 0);
        internal bool ShiftOver(int tick) => tick>=watchUntil;
        internal bool HandedOver(int tick) => Vigil==Vigil.Watching && Watched && tick>=watchUntil+Handover;

        internal bool CanRelieve(int tick) => HasTeamOrder && Duty==Duty.Waiting && !TravelPending &&
            Health==Condition.Fit && Target==null && CanBreakOff(tick) && !Serving && !UnderPressure;

        internal bool QuietGuard(int tick) => (!InTrench || Vigil==Vigil.Watching && CanWatch(tick)) &&
            Team.Stats.Human && !Team.Stats.Unarmed &&
            Team.Party<0 && !Team.Isolated && HasTeamOrder && Mobile &&
            Health==Condition.Fit && Stance!=Stance.Prone && !Serving && Team.Smoker!=this &&
            !Ducked && !DirectedTarget.HasValue && !(Team.Flight>0 && Team.Leader==this) &&
            QuietAt(tick);

        internal void FaceWatch(Vector2 direction)
        {
            Outlook=direction;
            face=Vector2.Dot(Facing,direction)<.9999f ? direction : Vector2.zero;
        }

        internal bool OpenLane(Battlefield map,int i,bool close=false) =>
            !close && InTrench ? (openMask & (1<<i))!=0 : ClearLane(map,i,close ? Look.Close : WatchRange);

        bool ClearLane(Battlefield map,int i,float range)
        {
            var far=Position+Compass[i]*range;
            if (!map.Size.Inside(far,1)) far=Position+Compass[i]*Look.Close;
            // On watch he looks from up at the parapet.
            float eye=InTrench ? WatchHeight(map,null,Position,Compass[i],Team.Stats.Eye) : Team.Stats.Eye;
            return map.Size.Inside(far,1) && map.ClearView(Position,eye,far,1);
        }

        // A trench needs the whole panorama to choose who stands watch.
        internal void Survey(Battlefield map,int run)
        {
            surveyedAt=Position;
            surveyRevision=map.SightRevision;
            TrenchRun=run;
            openMask=openGround=0;
            for (int i=0;i<Compass.Length;i++)
            {
                if (!ClearLane(map,i,WatchRange)) continue;
                openMask|=1<<i;
                ++openGround;
            }
        }

        internal bool CanWatch(int tick) => InTrench && Duty==Duty.Waiting && Health==Condition.Fit &&
            Stance==Stance.Crouch && Team.OrderedStance==null && CanSetPosture &&
            tick>=DiveUntil && tick>=ThrowUntil && !UnderFire(tick);

        // Up at the lip: a watcher, or anyone roused who is not being shot at.
        internal bool AtParapet(int tick) => !Reloading(tick) && !Braced(tick) && !Ducked &&
            (Vigil==Vigil.Watching ? CanWatch(tick) :
            Vigil==Vigil.Alert && InTrench && Stance==Stance.Crouch && Team.OrderedStance==null &&
            CanSetPosture && tick>=DiveUntil && tick>=ThrowUntil && !UnderPressure);

        // The post stays on the surveyed line. Only the occupant steps across the floor.
        Vector2 ParapetFooting(Battlefield map)
        {
            var cut=map.Cuts[TrenchRun];
            var normal=Vector2.Perpendicular((cut.b-cut.a).normalized);
            var post=AtTrench ? Goal : Battlefield.NearestOnLine(Position,cut.a,cut.b);
            // Under a near miss and for a new magazine he gets his head down where he stands. He steps back after his watch.
            if (Vigil<Vigil.Watching) return post;
            // Along the trench no bank is in his way, so he stays where he is and aims.
            float side=Vector2.Dot(normal,Target!=null ? Target.Position-post : Outlook*WatchRange);
            if (Mathf.Abs(side)<=Battlefield.CutRadius) return Position;
            const float room=Battlefield.TrenchFloorRadius-Skirmish.BodyGap/2;
            return post+normal*(Mathf.Sign(side)*room);
        }

        // Prefer the widest view, then whoever has been down longest.
        internal float WatchScore(int tick) => openGround*30-Fatigue*120+ScanTurn%7+
            (Vigil==Vigil.Watching ? 0 : Mathf.Min(tick-relievedAt,1800)*.25f);

        internal void TakeWatch(int tick)
        {
            watchUntil=tick+300+ScanTurn*37%120;
            SetVigil(Vigil.Watching,tick);
        }

        // Word of an alarm passes along the run at about eight metres a
        // second. Whoever raised it is already up. Each settles in their own time.
        internal bool Heed(Person source,int until,int tick)
        {
            if (source!=null)
            {
                if (tick>=standDownAt)
                {
                    standToAt=tick+Mathf.Min(100,Mathf.RoundToInt((source.Position-Position).magnitude*2.5f))+ScanTurn*3%5;
                    alertFace=Facing;
                }
                if (RousedUntil(tick)>tick)
                {
                    source=this;
                    standToAt=Mathf.Min(standToAt,tick);
                }
                standDownAt=Mathf.Max(standDownAt,until+120+ScanTurn*37%60);
                // A brief call can end before this person's animation starts.
                var toward=tick<source.alarmUntil ? source.danger-Position : source.LookFacing;
                if (toward.sqrMagnitude>.01f) alertFace=toward.normalized;
            }
            if (tick<standToAt || tick>=standDownAt) return false;
            if (QuietAt(tick) && !DirectedTarget.HasValue && CanWatch(tick)) FaceWatch(alertFace);
            else Outlook=alertFace;
            return true;
        }

        internal void SetVigil(Vigil vigil,int tick)
        {
            if (Vigil==vigil) return;
            if (Vigil==Vigil.Watching) relievedAt=tick;
            Vigil=vigil;
            if (vigil<Vigil.Watching) Outlook=Vector2.zero;
        }

        internal void LeaveTrench(int tick)
        {
            if (Vigil==Vigil.None) return;
            SetVigil(Vigil.None,tick);
            TrenchRun=-1;
            standToAt=standDownAt=0;
            surveyedAt=new Vector2(float.NaN,0);
        }
    }

    public sealed partial class Skirmish
    {
        internal const int PostRingSides=24;
        internal const float PostRadius=3.75f;
        internal static Vector2 PostRingPoint(Vector2 center,float yaw,int i)
        {
            float angle=(yaw+i%PostRingSides*(360f/PostRingSides))*Mathf.Deg2Rad;
            return center+new Vector2(BattleMath.Sin(angle),BattleMath.Cos(angle))*PostRadius;
        }

        void DigPost(TrenchHub hub,float yaw)
        {
            int existing=Map.Cuts.Count;
            // Close the loop between entrances so a spur never extends its end.
            var last=PostRingPoint(hub.Center,yaw,1);
            for (int i=2;i<=PostRingSides+1;i++)
            {
                var next=PostRingPoint(hub.Center,yaw,i);
                Map.Dig(last,next,deferBanks:true,side:hub.Side);
                last=next;
            }
            Map.Banks.Flush();
            for (int i=0;i<existing;i++)
                hub.JoinPost(Map,Map.Cuts[i].a,Map.Cuts[i].b);
        }

        // Aim the entrance at the cut, on the side the player is pointing at.
        // At an end, continue along the run. On the run, try either bank.
        // A manual turn locks the yaw, not the location of the landing.
        internal Vector2 Settle(Works type,Vector2 at,float fallback,float? turn,bool free,
            out float yaw,out TrenchEnd landing)
        {
            var plan=Blueprint.Of(type);
            landing=default;
            yaw=turn ?? fallback;
            if (plan.Line || !plan.Placeable) return at;
            if (!free)
            {
                float offset=plan.Depth*.5f+TrenchHub.Apron;
                if (plan.Gun &&
                    GunSocket(Own,plan,at,turn,out var socket,out var direction))
                {
                    yaw=turn ?? BattleMath.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;
                    landing=socket;
                    return socket.Point+direction*offset;
                }
                var cut=NearestTrench(Own,at,Mathf.Max(plan.Width,plan.Depth)*.5f+TrenchHub.Apron+2.5f,out var axis);
                if (cut.Attached)
                {
                    var delta=at-cut.Point;
                    var normal=Vector2.Perpendicular(axis);
                    if (Vector2.Dot(normal,delta)<0) normal=-normal;
                    if (Vector2.Dot(axis,delta)<0) axis=-axis;
                    // A gun can be pointed directly at the bank. Buildings snap only within a metre.
                    bool gun=plan.Gun;
                    float best=gun ? offset*offset+.001f : 1.001f;
                    var spot=at;
                    float angle=yaw;
                    TrenchEnd found=default;
                    // With the pointer on the trench itself the nest goes into its line.
                    if (gun && delta.sqrMagnitude<TrenchBanks.LipHalf*TrenchBanks.LipHalf)
                    {
                        float facing=turn ?? DefaultYaw(type,cut.Point,fallback);
                        var ahead=Footprint.ToWorld(Vector2.up,Vector2.zero,facing);
                        if (!turn.HasValue)
                        {
                            if (Vector2.Dot(normal,ahead)<0) normal=-normal;
                            facing=BattleMath.Atan2(normal.x,normal.y)*Mathf.Rad2Deg;
                        }
                        if (InLine(Own,plan,cut.Point,facing,staffAccess,out _) && Placement(Own,type,cut.Point,facing)==null)
                        {
                            yaw=facing;
                            landing=new TrenchEnd(new TrenchHub(plan,cut.Point,facing,Viewer).Port(0),cut.Name,cut.Planned);
                            return cut.Point;
                        }
                    }
                    void Try(Vector2 direction,float reach,float rotation)
                    {
                        var center=cut.Point+direction*reach;
                        float distance=(center-at).sqrMagnitude;
                        if (distance>=best || Placement(Own,type,center,rotation)!=null) return;
                        float stepIn=plan.Ring ? reach-PostRadius : TrenchHub.Apron;
                        var sill=cut.Point+direction*stepIn;
                        if ((plan.Ring || gun) && !ApproachOpen(cut.Point,sill)) return;
                        best=distance;
                        spot=center;
                        angle=rotation;
                        found=new TrenchEnd(cut.Point,cut.Name,cut.Planned,sill);
                    }
                    if (turn.HasValue)
                    {
                        var hub=new TrenchHub(plan,at,turn.Value,Viewer);
                        for (int i=0;i<hub.Faces;i++)
                            Try(-hub.Normal(i),(hub.Port(i)-at).magnitude,turn.Value);
                    }
                    else
                    {
                        void Face(Vector2 n) => Try(n,offset,BattleMath.Atan2(n.x,n.y)*Mathf.Rad2Deg);
                        Face(normal);
                        Face(-normal);
                        Face(axis);
                        Face(-axis);
                        if (delta.sqrMagnitude>.01f) Face(delta.normalized);
                    }
                    if (found.Attached)
                    {
                        landing=found;
                        yaw=angle;
                        return spot;
                    }
                }
            }
            yaw=turn ?? (free ? fallback : DefaultYaw(type,at,fallback));
            return at;
        }

        bool GunSocket(Force owner,Blueprint plan,Vector2 at,float? turn,out TrenchEnd landing,out Vector2 outward)
        {
            landing=default;
            outward=default;
            float reach=plan.Depth*.5f+TrenchHub.Apron;
            float best=reach*reach+.001f;
            var locked=turn.HasValue ? Footprint.ToWorld(Vector2.up,Vector2.zero,turn.Value) : default;
            foreach (var hub in Map.TrenchHubs)
            {
                if (hub.Side!=owner.Side || !hub.Plan.Hub || !hub.Active ||
                    (at-hub.Center).sqrMagnitude>18*18) continue;
                for (int face=0;face<hub.Faces;face++)
                {
                    var normal=hub.Normal(face);
                    var direction=turn.HasValue ? locked : normal;
                    if (Vector2.Dot(direction,normal)<.8f) continue;
                    var port=hub.Port(face);
                    var center=port+direction*reach;
                    float gap=(center-at).sqrMagnitude;
                    if (gap>=best || !PortOpen(hub,face,port)) continue;
                    var sill=port+direction*TrenchHub.Apron;
                    float yaw=turn ?? BattleMath.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;
                    if (!ApproachOpen(port,sill) || Placement(owner,plan.Type,center,yaw)!=null) continue;
                    best=gap;
                    outward=direction;
                    landing=new TrenchEnd(port,hub.Name,sill:sill);
                }
            }
            return landing.Attached;
        }

        // Never consult the other commander's queue. Finished cuts, like the
        // terrain they deform, are public. A planned branch can itself be a root.
        TrenchEnd NearestTrench(Force owner,Vector2 p,float radius,out Vector2 axis)
        {
            float best=radius*radius;
            Vector2 along=default;
            var end=new TrenchEnd(p);
            void Consider(Vector2 a,Vector2 b,bool planned)
            {
                var q=Battlefield.NearestOnLine(p,a,b);
                float d=(q-p).sqrMagnitude;
                if (d>=best) return;
                best=d;
                end=new TrenchEnd(q,"Trench",planned);
                along=b-a;
            }
            foreach (var cut in Map.Cuts)
            {
                if (!TrenchHub.InCutBounds(p,cut.a,cut.b,radius)) continue;
                Consider(cut.a,cut.b,false);
                if (best==0) break;
            }
            foreach (var job in owner.Works)
            {
                if (best==0) break;
                if (job.Type==Works.Trench)
                    for (int i=1;i<job.Path.Count && best>0;i++) Consider(job.Path[i-1],job.Path[i],true);
            }
            axis=along.normalized;
            return end;
        }

        // Whether a trench runs in at one side of a gun placed here and out at the other, finished or in one of the owner's
        // own plans before the digging gets there. Gives the way round behind it.
        bool InLine(Force owner,Blueprint plan,Vector2 at,float yaw,List<Vector2> around,out Assignment planned)
        {
            planned=null;
            if (!plan.Gun) return false;
            // While a squad has a line open in several places it can't be led another way.
            foreach (var job in owner.Works)
                if (job.Type==Works.Trench && job.Faces.Count>1 && job.Completed>0 && job.Away(at)<=plan.Depth*.5f) return false;
            var hub=new TrenchHub(plan,at,yaw,owner.Side);
            Vector2 left=default, right=default;
            float leftGap=plan.Depth*.5f, rightGap=leftGap;
            void Cross(Vector2 a,Vector2 b)
            {
                Vector2 from=Footprint.ToLocal(a,at,yaw), to=Footprint.ToLocal(b,at,yaw);
                Side(-TrenchHub.Bypass,ref left,ref leftGap);
                Side(TrenchHub.Bypass,ref right,ref rightGap);

                void Side(float x,ref Vector2 found,ref float gap)
                {
                    if ((from.x-x)*(to.x-x)>0 || from.x==to.x) return;
                    float t=(x-from.x)/(to.x-from.x), off=Mathf.Abs(Mathf.Lerp(from.y,to.y,t));
                    if (off>=gap) return;
                    gap=off;
                    found=Vector2.Lerp(a,b,t);
                }
            }
            bool Both() => leftGap<plan.Depth*.5f && rightGap<plan.Depth*.5f;
            float reach=TrenchHub.Bypass+plan.Depth;
            foreach (var cut in Map.Cuts)
                if (TrenchHub.InCutBounds(at,cut.a,cut.b,reach)) Cross(cut.a,cut.b);
            if (!Both())
                foreach (var job in owner.Works)
                {
                    if (job.Type!=Works.Trench || job.Away(at)>plan.Depth*.5f) continue;
                    leftGap=rightGap=plan.Depth*.5f;
                    for (int i=1;i<job.Path.Count;i++) Cross(job.Path[i-1],job.Path[i]);
                    if (!Both() || Mathf.Min(job.At(left),job.At(right))<job.Metres+1) continue;
                    planned=job;
                    break;
                }
            if (planned==null && !Both()) return false;
            if (planned!=null && planned.At(left)>planned.At(right)) (left,right)=(right,left);
            hub.Behind(left,right,around);
            return true;
        }

        // The road survey is a one-metre mask. Fit a local straight edge across
        // nine rows so diagonal shoulders don't turn at every cell boundary.
        internal bool RoadShoulder(Vector2 at,out Vector2 edge,out Vector2 normal)
        {
            var cell=new Vector2(Mathf.Floor(at.x)+.5f,Mathf.Floor(at.y)+.5f);
            bool inside=Map.OnRoad(cell);
            edge=normal=default;
            float closest=6;
            for (int face=0;face<4;face++)
            {
                var dir=face switch { 0=>Vector2.up, 1=>Vector2.right, 2=>Vector2.down, _=>Vector2.left };
                for (int j=1;j<=5;j++)
                {
                    if (Map.OnRoad(cell+dir*j)==inside) continue;
                    var boundary=cell+dir*(j-.5f);
                    float d=Mathf.Abs(Vector2.Dot(boundary-at,dir));
                    if (d>=closest) break;
                    closest=d;
                    edge=boundary;
                    normal=inside ? dir : -dir;
                    break;
                }
            }
            if (normal==Vector2.zero || inside && closest>1) return false;
            var tangent=Vector2.Perpendicular(normal);
            float sum=0, slope=0;
            System.Span<int> heights=stackalloc int[9];
            for (int row=-4;row<=4;row++)
            {
                var p=edge+tangent*row;
                int h=0;
                while (h<=4 && Map.OnRoad(p+normal*(h+.5f))) h++;
                while (h>=-4 && !Map.OnRoad(p+normal*(h-.5f))) h--;
                if (Mathf.Abs(h)>4) return false;
                heights[row+4]=h;
                sum+=h;
                slope+=row*h;
            }
            float mean=sum/9;
            slope/=60; // sum of the squared row offsets
            for (int row=-4;row<=4;row++)
                if (Mathf.Abs(heights[row+4]-mean-row*slope)>.8f) return false;
            edge+=normal*mean;
            normal=(normal-tangent*slope).normalized;
            return true;
        }

        // Cursor assistance only. The host still validates the submitted polyline as drawn.
        internal Vector2 DefencePoint(Works type,Vector2 at,out Vector2 normal)
        {
            normal=default;
            float best=1.25f*1.25f;
            var end=at;
            bool joined=false;
            void End(Vector2 point)
            {
                float d=(point-at).sqrMagnitude;
                if (d>=best) return;
                best=d;
                end=point;
                joined=true;
            }
            foreach (var wall in Map.Defences)
                if (wall.side==Viewer)
                {
                    End(wall.a);
                    End(wall.b);
                }
            foreach (var job in Own.Works)
                if (job.Line && job.Type!=Works.Trench && job.Path.Count>=2)
                {
                    End(job.Start);
                    End(job.End);
                    for (int i=1;i<job.Path.Count-1;i++)
                    {
                        var p=job.Path[i];
                        if ((p-at).sqrMagnitude<best && Battlefield.DistanceToLine(p,job.Path[i-1],job.Path[i+1])>.1f)
                            End(p);
                    }
                }
            if (joined) return end;
            // No loose end close by. Meet the centre line of a wall's side instead.
            foreach (var wall in Map.Defences)
                if (wall.side==Viewer) End(Battlefield.NearestOnLine(at,wall.a,wall.b));
            foreach (var job in Own.Works)
                if (job.Line && job.Type!=Works.Trench)
                    for (int i=1;i<job.Path.Count;i++) End(Battlefield.NearestOnLine(at,job.Path[i-1],job.Path[i]));
            if (joined) return end;

            float half=Blueprint.Of(type).Radius;
            const float bank=TrenchBanks.LipHalf+TrenchBanks.Spill;
            if (PostFace(at,half,3.2f,out var fit,out var face,out _)) { normal=face; return fit; }

            float reach=bank+half;
            var cut=NearestTrench(Own,at,reach+1.5f,out var axis);
            if (cut.Attached && axis!=Vector2.zero && Mathf.Abs(Vector2.Dot(at-cut.Point,axis))<1)
            {
                normal=Vector2.Perpendicular(axis);
                float gap=Vector2.Dot(at-cut.Point,normal);
                if (gap<0) normal=-normal;
                return at+normal*(reach-Mathf.Abs(gap));
            }
            if (RoadShoulder(at,out var edge,out var outward))
            {
                float gap=half-Vector2.Dot(at-edge,outward);
                if (Mathf.Abs(gap)<=1.5f)
                {
                    normal=outward;
                    return at+normal*gap;
                }
            }
            return at;
        }

        // The outpost's square foundation extends beyond its circular cut. Planned posts count too.
        bool PostFace(Vector2 at,float half,float reach,out Vector2 fit,out Vector2 normal,out bool planned)
        {
            const float bank=TrenchBanks.LipHalf+TrenchBanks.Spill;
            float best=reach;
            var (point,face,job)=(at,Vector2.zero,false);
            void Post(TrenchHub hub,bool plan)
            {
                var delta=at-hub.Center;
                if (delta.sqrMagnitude>12*12) return;
                float offset=Mathf.Max(hub.Plan.Width*.5f,PostRadius+bank)+half;
                for (int i=0;i<4;i++)
                {
                    var n=hub.Normal(i);
                    float gap=offset-Vector2.Dot(delta,n);
                    if (Mathf.Abs(gap)>=best || gap< -1.5f ||
                        Mathf.Abs(Vector2.Dot(delta,Vector2.Perpendicular(n)))>offset+1) continue;
                    best=Mathf.Abs(gap);
                    (point,face,job)=(at+n*gap,n,plan);
                }
            }
            foreach (var hub in Map.TrenchHubs)
                if (hub.Plan.Ring && hub.Side==Viewer && hub.Active) Post(hub,false);
            foreach (var work in Own.Works)
                if (work.Plan.Ring && (work.Start-at).sqrMagnitude<=12*12)
                    Post(new TrenchHub(work.Plan,work.Start,work.Yaw,work.Side),true);
            (fit,normal,planned)=(point,face,job);
            return face!=Vector2.zero;
        }

        // What an end of the planned line touches, for the marks on the ground.
        internal TrenchEnd DefenceJoin(Works type,Vector2 at)
        {
            foreach (var wall in Map.Defences)
                if (wall.side==Viewer && Battlefield.DistanceToLine(at,wall.a,wall.b)<.05f)
                    return new TrenchEnd(at,Blueprint.Of(wall.type).Name);
            foreach (var job in Own.Works)
                if (job.Line && job.Type!=Works.Trench)
                    for (int i=1;i<job.Path.Count;i++)
                        if (Battlefield.DistanceToLine(at,job.Path[i-1],job.Path[i])<.05f)
                            return new TrenchEnd(at,job.Plan.Name,true);
            const float bank=TrenchBanks.LipHalf+TrenchBanks.Spill;
            float reach=Blueprint.Of(type).Radius+.08f;
            float half=Blueprint.Of(type).Radius;
            if (PostFace(at,half,.08f,out _,out var face,out bool planned))
                return new TrenchEnd(at,Blueprint.Of(Works.Outpost).Name,planned,at-face*half);
            var cut=NearestTrench(Own,at,bank+reach,out var axis);
            if (cut.Attached && axis!=Vector2.zero)
                return new TrenchEnd(at,cut.Name,cut.Planned,cut.Point+(at-cut.Point).normalized*bank);
            return RoadShoulder(at,out var edge,out _) && (at-edge).sqrMagnitude<reach*reach ?
                new TrenchEnd(at,"Road",sill:edge) : new TrenchEnd(at);
        }

        // Straighten the live run only. Earlier pins and deliberate freehand bends stay put.
        internal bool FitDefence(Works type,List<Vector2> path,int pinned)
        {
            int start=Mathf.Max(0,pinned-1);
            if (start+1>=path.Count) return false;
            var a=path[start];
            var b=path[^1];
            var from=DefencePoint(type,a,out var normal);
            // A wall can finish under a chained start between two clicks.
            if (pinned>1 || pinned==1 && (normal!=Vector2.zero || Map.Routes.Buildable(a) || OnDefence(Viewer,a,out _))) from=a;
            var to=DefencePoint(type,b,out var other);
            var origin=a;
            // A drag resumed at the same cursor starts on its previous snap.
            // Measure the stroke against the raw press so the offset isn't a bend.
            if (pinned>0 && path.Count>pinned+1 && (path[pinned]-a).sqrMagnitude<12 &&
                (DefencePoint(type,path[pinned],out _)-a).sqrMagnitude<.04f)
            {
                origin=path[pinned];
                path.RemoveAt(pinned);
            }
            if (from==a && to==b && normal==Vector2.zero && other==Vector2.zero) return origin!=a;
            bool straight=true;
            for (int i=start+1;i<path.Count-1;i++)
                if (Battlefield.DistanceToLine(path[i],origin,b)>.7f) { straight=false; break; }
            if (straight && normal!=Vector2.zero && other!=Vector2.zero &&
                Vector2.Dot(normal,other)>.97f && Mathf.Abs(Vector2.Dot(to-from,normal))<.45f)
                to-=normal*Vector2.Dot(to-from,normal);
            if (straight)
            {
                float length=Vector2.Distance(from,to);
                float minimum=MinimumLine(type);
                if (length>LineLimit || length<minimum && pinned<=1 && Vector2.Distance(origin,b)>=minimum ||
                    SegmentError(Own,type,from,to,length,null,out _)!=null) return false;
                path.RemoveRange(start+1,path.Count-start-1);
                path.Add(to);
            }
            else
            {
                if (SegmentError(Own,type,from,path[start+1],Vector2.Distance(from,path[start+1]),null,out _)!=null ||
                    SegmentError(Own,type,path[^2],to,Vector2.Distance(path[^2],to),null,out _)!=null) return false;
                path[^1]=to;
            }
            path[start]=from;
            return true;
        }

        readonly TrenchWalk trenchPaths=new();
        readonly TrenchWalk.PostSearch postSearch=new();
        readonly List<Vector2> reservedLine=new();
        readonly TrenchWalk postWalk=new();
        (Vector2Int start,(int,int,int) terrain) postOptionsAt;
        readonly List<Vector2> postOptions=new();

        // A neighbour covers half the vacant interval. The body and the far
        // half stay clear, and another review cannot halve the gap again.
        void RelieveLine(Section team)
        {
            if (!team.Stats.Human || team.MarchOrder!=team.LastOrder || team.Work!=null || team.Garrison!=null) return;
            var posts=team.TrenchOrder==team.LastOrder ? team.Accepted.TrenchPosts : null;
            // A front the player drew keeps everybody where he put them. An empty post is still taken.
            bool drawn=team.ArrivalOrder==team.LastOrder;
            foreach (var p in team.People)
            {
                if (!p.CanRelieve(Ticks)) continue;
                if (posts is { Length:>0 } && p.MarchGoal==default && p.Mobile)
                {
                    // A recruit, or whoever came without a post, takes the nearest one none of his mates holds.
                    if (!TakeFreePost(p,posts) && !p.Sheltered)
                    {
                        // A digger still clearing the bank may have occupied the reserve's place at delivery.
                        var shelter=TrenchCover(p,posts[0],posts);
                        if (shelter!=p.Position && Map.Sheltered(shelter)) p.Accept(Map,shelter,p.LastOrder);
                    }
                    continue;
                }
                if (drawn || !p.OnMarch || (p.Position-p.Goal).sqrMagnitude>=Person.AtPostSquared ||
                    !p.AtTrench && !Map.AtBags(p.Goal)) continue;
                if (p.MarchThreat(Ticks) is Vector2 enemy && ShiftToSee(p,enemy)) return;
                foreach (var lost in team.People)
                {
                    if (lost.Mobile || !lost.HasTeamOrder || lost.MarchGoal==default ||
                        (lost.MarchGoal-lost.Position).sqrMagnitude>Person.AtPostSquared) continue;
                    var gap=lost.MarchGoal-p.Goal;
                    if (gap.sqrMagnitude<4*Battlefield.SlotGapSquared ||
                        gap.sqrMagnitude>Adjacent*Adjacent) continue;
                    var fill=p.Goal+gap*.5f;
                    if (p.AtTrench ? !TrenchWalk.Open(Map,p.Position,lost.MarchGoal) :
                        !Map.AtBags(fill) || !Map.Routes.OpenSegment(p.Position,fill,Travel.Foot)) continue;
                    if (!Map.RoomFor(p,fill,reserved:true)) continue;
                    bool adjacent=true;
                    foreach (var mate in team.People)
                        if (mate!=p && mate.Mobile && (mate.MarchGoal-fill).sqrMagnitude<gap.sqrMagnitude*.25f)
                            adjacent=false;
                    if (!adjacent) continue;
                    p.MarchGoal=fill;
                    p.Accept(Map,fill,p.LastOrder);
                    return;
                }
            }
        }

        bool TakeFreePost(Person p,Vector2[] posts)
        {
            Vector2 free=default;
            float nearest=float.PositiveInfinity;
            foreach (var post in posts)
            {
                float gap=DistanceSquared(p.Position,post);
                if (gap>=nearest || !Map.RoomFor(p,post,reserved:true)) continue;
                bool held=false;
                foreach (var mate in p.Team.People) held|=mate!=p && mate.Health!=Condition.Dead && DistanceSquared(mate.MarchGoal,post)<1;
                // Nobody is sent to stand on a man who lies there.
                if (held || FallenAt(people,post)!=null) continue;
                (free,nearest)=(post,gap);
            }
            if (free==default) return false;
            p.MarchGoal=free;
            p.Accept(Map,free,p.LastOrder);
            return true;
        }

        // The alarm already turns a guard. Only leave a sound post if the report is masked here. Then he goes along
        // the same work to the nearest free place that shows it, on his squad's own stretch.
        bool ShiftToSee(Person p,Vector2 enemy)
        {
            SurveyForSuppression(p.Team.Side);
            bool Sees(Vector2 at) => Map.ClearSight(at,
                Person.WatchHeight(Map,suppressionSurvey,at,(enemy-at).normalized,p.Team.Stats.Eye),
                enemy,1.4f,survey:suppressionSurvey,smoke:false);
            if ((enemy-p.Goal).sqrMagnitude>p.RangeSquared || Sees(p.Goal)) return false;
            bool Take(Vector2 point)
            {
                if (!Map.RoomFor(p,point,reserved:true) || !Sees(point)) return false;
                p.MarchGoal=point;
                return p.Accept(Map,point,p.LastOrder);
            }
            if (p.AtTrench)
            {
                var tried=p.Goal;
                trenchPaths.Begin(p.Goal);
                while (NextPost(trenchPaths,out var point))
                {
                    if (!NearPlace(p.Goal,point)) return false;
                    if ((point-tried).sqrMagnitude<1 || BeyondNeighbours(p,point)) continue;
                    tried=point;
                    if (Take(point)) return true;
                }
                return false;
            }
            var axis=Vector2.Perpendicular(p.Team.Heading);
            if (Vector2.Dot(axis,enemy-p.Goal)<0) axis=-axis;
            for (float along=FightingInterval;along<=LocalReach;along+=FightingInterval)
                for (int sign=1;sign>=-1;sign-=2)
                {
                    var point=p.Goal+axis*(sign*along);
                    if (Map.AtBags(point) && Map.Routes.OpenSegment(p.Position,point,Travel.Foot) && Take(point)) return true;
                }
            return false;
        }

        // Stagger open-ground reviews. Trench reliefs need their bearings
        // as soon as they come up, including guards on separate nearby runs.
        void KeepFieldWatch()
        {
            const int interval=16;
            foreach (var team in Map.Residents)
                if ((Ticks+team.ScanStart)%Person.PressureMemory==0) RelieveLine(team);
            foreach (var team in Map.Residents)
            for (int i=(Ticks-team.ScanStart)&(interval-1);i<team.People.Length;i+=interval)
            {
                var p=team.People[i];
                if (!p.InTrench && (p.QuietGuard(Ticks) || p.TakingPost(Ticks))) AssignWatch(p);
            }
            if (Ticks%WatchInterval!=0 || Map.Cuts.Count==0) return;
            KeepTrenchWatch();
            foreach (var p in watchRoll)
                if (p.QuietGuard(Ticks)) AssignWatch(p);
        }

        void AssignWatch(Person p)
        {
            var team=p.Team;
            if (team.ArrivalOrder==p.LastOrder)
            {
                p.FaceWatch(team.Heading);
                return;
            }

            // Every second man keeps an eye on the place they were last shot at from, unless somebody nearer is reported. The others
            // look out all round.
            float nearest=float.MaxValue;
            Vector2 bearing=default;
            if (team.Answer.Watched is { } place && p.EverySecond && place.at!=p.Position)
            {
                bearing=place.at-p.Position;
                nearest=bearing.sqrMagnitude;
            }
            // A fading fix gives a bearing, never a firing lock.
            if (!p.OnMarch && RadioOverride(team.Side,p.Position)!=false)
                foreach (var report in Desk(team.Side).Contacts.Values)
                {
                    var delta=report.Position-p.Position;
                    float d=delta.sqrMagnitude;
                    if (d>=nearest || d==0 || !report.Located(Ticks)) continue;
                    nearest=d;
                    bearing=delta;
                }
            if (nearest<float.MaxValue) { p.FaceWatch(bearing.normalized); return; }

            // Just out of a transport they stand round it without a front. Each looks away from the others.
            if (!p.InTrench && team.GotOut==p.LastOrder && team.People.Length>1)
            {
                Vector2 middle=default;
                foreach (var mate in team.People) middle+=mate.Goal/team.People.Length;
                int outward=0;
                for (int i=1;i<Person.Compass.Length;i++)
                    if (Vector2.Dot(Person.Compass[i]-Person.Compass[outward],p.Position-middle)>0) outward=i;
                if (p.OpenLane(Map,outward,true)) { p.FaceWatch(Person.Compass[outward]); return; }
            }

            var away=(p.Position-Home(Map.Layout,team.Side)).normalized;
            bool marching=p.OnMarch;
            bool advance=marching && team.Heading!=Vector2.zero && Vector2.Dot(team.Heading,away)>=0;
            bool posted=!p.InTrench && p.Duty==Duty.Waiting && team.Lookout!=Vector2.zero && team.MarchOrder==p.LastOrder;
            var front=posted ? team.Lookout : advance ? team.Heading : (away+.6f*(Map.Front(team.Side)-p.Position).normalized).normalized;
            var across=Vector2.Perpendicular(front);
            float wing=Vector2.Dot(p.Position-team.Position,across);
            bool rear=team.RearWatch==p && team.People.Length>=4;
            // The second lookout of a trench has his back to the first.
            if (p.InTrench)
            {
                int before=0;
                foreach (var q in watchRoll)
                    if (q!=p && q.WatchSection==p.WatchSection && q.QuietGuard(Ticks) &&
                        (q.Slot<p.Slot || q.Slot==p.Slot && q.Team.Id<p.Team.Id)) ++before;
                rear=before==1;
            }
            var compass=Person.Compass;
            int half=compass.Length/2;
            System.Span<float> scores=stackalloc float[compass.Length];
            scores.Clear();
            // Leaders choose first across squads, then their wings. Dependencies
            // only go one way so two neighbours never chase each other's changes.
            const float reach=32;
            foreach (var q in PeopleNear(p.Position,reach,SideBit(team.Side)))
            {
                if (q==p || q.Team.Side!=team.Side) continue;
                if (q.Team.ArrivalOrder!=q.LastOrder && (q.Slot>p.Slot || q.Slot==p.Slot && q.Team.Id>p.Team.Id)) continue;
                var outlook=q.Outlook;
                if (outlook==Vector2.zero) continue;
                var offset=p.Position-q.Position;
                float gap=offset.sqrMagnitude;
                if (gap>reach*reach || !q.QuietGuard(Ticks) && !(q.Team==team && q.TakingPost(Ticks))) continue;
                if (q.Team!=team)
                {
                    if (q.Team.Id<team.Id && !p.InTrench) rear=false;
                    if (q==q.Team.Leader) wing+=Vector2.Dot(offset,across)*.1f;
                }
                float penalty=q.Team==team ? 2f : 1.25f-.6f*gap/(reach*reach);
                // The second half of the compass is the exact reverse of the first.
                for (int i=0;i<half;i++)
                {
                    float dot=Vector2.Dot(compass[i],outlook);
                    if (dot>.85f) scores[i]-=penalty;
                    else if (dot<-.85f) scores[i+half]-=penalty;
                }
            }

            var preferred=front+across*Mathf.Clamp(.18f*wing,-.65f,.65f);
            for (int i=0;i<compass.Length;i++)
            {
                var direction=compass[i];
                float outward=Vector2.Dot(direction,away);
                // An exposed tail takes the rear quarter, never the line to HQ.
                if (outward<(rear ? -.85f : -.4f) || !rear && marching && Vector2.Dot(direction,team.Heading)<-.4f)
                    scores[i]=float.NegativeInfinity;
                else if (rear) scores[i]=.25f*(scores[i]+outward)-2*Mathf.Abs(Vector2.Dot(team.Heading,direction)+.75f);
                else scores[i]+=Vector2.Dot(preferred,direction);
                if (direction==p.Outlook) scores[i]+=.08f;
            }

            // Probe the best lane first. A short view down a street still
            // matters if no useful direction clears the full distance.
            int near=-1;
            for (;;)
            {
                int best=-1;
                float high=float.NegativeInfinity;
                for (int i=0;i<scores.Length;i++)
                    if (scores[i]>high) { best=i; high=scores[i]; }
                if (best<0) { p.FaceWatch(near<0 ? front : compass[near]); return; }
                if (p.OpenLane(Map,best)) { p.FaceWatch(compass[best]); return; }
                if (near<0 && p.OpenLane(Map,best,true)) near=best;
                scores[best]=float.NegativeInfinity;
            }
        }

        // Quiet occupants rest below the lip while a few keep watch for the
        // whole connected run. An alarm travels along the line from whoever
        // raised it and each person settles in their own time.
        const int WatchInterval=4, SurveysPerWatch=4;
        readonly List<Person> watchRoll=new(64);

        void KeepTrenchWatch()
        {
            watchRoll.Clear();
            // A plan on one player's screen indexes the same cuts, so the guards never wait for them.
            Map.Banks.IndexCuts();
            int surveys=SurveysPerWatch;
            foreach (var team in Map.Residents)
            foreach (var p in team.People)
            {
                if (p.FallenNearby is { Count:>0 } && p.Walking && p.Duty==Duty.Moving && p.TrenchDuty && !p.Climbing)
                    ReplaceBlockedPost(p);
                if (!p.InTrench || team.Party>=0 || !p.Mobile)
                {
                    p.LeaveTrench(Ticks);
                    continue;
                }
                // Spread the first look around over a few steps.
                if (surveys>0 && !p.Surveyed(Map))
                {
                    --surveys;
                    p.Survey(Map,NearestPost(p.Position,out _,watch:true));
                }
                if (p.TrenchRun<0)
                {
                    p.SetVigil(Vigil.Resting,Ticks);
                    continue;
                }
                p.WatchSection=Map.Banks.Run(p.TrenchRun)*4+(MatchRules.IndexOf(team.Side)^1);
                int at=watchRoll.Count;
                while (at>0 && watchRoll[at-1].WatchSection>p.WatchSection) --at;
                watchRoll.Insert(at,p);
            }
            for (int from=0;from<watchRoll.Count;)
            {
                int to=from+1;
                while (to<watchRoll.Count && watchRoll[to].WatchSection==watchRoll[from].WatchSection) ++to;
                KeepWatch(from,to);
                from=to;
            }
        }

        void KeepWatch(int from,int to)
        {
            System.Span<int> alarms=stackalloc int[to-from];
            int raised=0;
            for (int i=from;i<to;i++)
            {
                watchRoll[i].Watched=false;
                if (watchRoll[i].RousedUntil(Ticks)>Ticks) alarms[raised++]=i;
            }
            // One pair of eyes to the front and one to the rear, if there are enough to take turns.
            int uncovered=to-from, wanted=to-from>=4 ? 2 : 1;
            for (int i=from;i<to;i++)
            {
                var p=watchRoll[i];
                // Each looks to the nearest alarm. An attack on the other end is for those over there.
                Person source=null;
                foreach (int k in alarms[..raised])
                    if (source==null || (watchRoll[k].Position-p.Position).sqrMagnitude<(source.Position-p.Position).sqrMagnitude)
                        source=watchRoll[k];
                if (p.Heed(source,source?.RousedUntil(Ticks) ?? Ticks,Ticks)) p.SetVigil(Vigil.Alert,Ticks);
                else if (p.Vigil!=Vigil.Watching || !p.CanWatch(Ticks)) p.SetVigil(Vigil.Resting,Ticks);
                // Anyone roused or still on their shift looks after those nearby.
                if (p.Vigil!=Vigil.Alert && (p.Vigil!=Vigil.Watching || p.ShiftOver(Ticks))) continue;
                --wanted;
                uncovered-=Cover(from,to,p);
            }
            // Open ground needs more eyes. Enclosed stretches share one. A
            // finished shift carries on only when nobody else can take it.
            for (;uncovered>0 || wanted>0;--wanted)
            {
                Person next=null;
                float best=float.NegativeInfinity;
                for (int i=from;i<to;i++)
                {
                    var p=watchRoll[i];
                    if (uncovered>0 && p.Watched || p.Vigil==Vigil.Alert || !p.CanWatch(Ticks) ||
                        p.Vigil==Vigil.Watching && !p.ShiftOver(Ticks)) continue;
                    float score=p.WatchScore(Ticks);
                    if (score<=best) continue;
                    best=score;
                    next=p;
                }
                if (next==null) break;
                // With two up, the one whose turn is over gets down first. The other still watches.
                Person over=null;
                int up=0;
                for (int i=from;i<to;i++)
                {
                    if (watchRoll[i].Vigil!=Vigil.Watching) continue;
                    ++up;
                    if (watchRoll[i].ShiftOver(Ticks)) over=watchRoll[i];
                }
                if (up>1 && next.Vigil!=Vigil.Watching) over?.SetVigil(Vigil.Resting,Ticks);
                next.TakeWatch(Ticks);
                uncovered-=Cover(from,to,next);
            }
            // The relief is up before the old watch gets down.
            for (int i=from;i<to;i++)
            {
                var p=watchRoll[i];
                Debug.Assert(uncovered>0 || p.Watched);
                if (p.HandedOver(Ticks)) p.SetVigil(Vigil.Resting,Ticks);
            }
        }

        int Cover(int from,int to,Person watcher)
        {
            float reach=watcher.WatchReach;
            int covered=0;
            for (int i=from;i<to;i++)
            {
                var p=watchRoll[i];
                if (!p.Watched && (p.Position-watcher.Position).sqrMagnitude<=reach*reach && watcher.SharesOutlook(p))
                {
                    p.Watched=true;
                    ++covered;
                }
            }
            return covered;
        }

        // Survey a guard's floor cell and its neighbours, or search up to two metres from a click.
        // A guard keeps the cut number so that a later junction can extend its watch.
        int NearestPost(Vector2 at,out Vector2Int start,List<Group> selection=null,Vector2Int rejected=default,
            bool watch=false)
        {
            const int reach=2;
            int radius=watch ? 3 : reach*TrenchWalk.SamplesPerMetre;
            float best=watch ? float.PositiveInfinity : reach*reach;
            var banks=Map.Banks;
            var center=Vector2Int.RoundToInt(at*TrenchWalk.SamplesPerMetre);
            start=center;
            int found=-1, run=selection==null ? -1 : banks.Run(banks.Posts[rejected].run);
            for (int y=-radius;y<=radius;y++)
            for (int x=-radius;x<=radius;x++)
            {
                var key=center+new Vector2Int(x,y);
                if (!banks.Posts.TryGetValue(key,out var post)) continue;
                float d=(post.point-at).sqrMagnitude;
                if (d>=best || run>=0 && (key==rejected || banks.Run(post.run)!=run ||
                    !Map.Routes.Free(post.point,Travel.Foot) || !CanReachPosts(selection,post.point))) continue;
                start=key;
                best=d;
                found=post.run;
            }
            return found;
        }

        const float CloseGapSquared=1.15f*1.15f;

        bool NextPost(TrenchWalk walk,out Vector2 point,Person body=null)
        {
            while (walk.Next(Map,out var key,out var floor,body:body))
                if (Map.Banks.Posts.TryGetValue(key,out var post) && TrenchWalk.Open(Map,floor,post.point,body:body))
                {
                    point=post.point;
                    return true;
                }
            point=default;
            return false;
        }

        // A clear spot beyond another squad belongs to its stretch of the line.
        bool BeyondNeighbours(Person man,Vector2 point)
        {
            foreach (var team in Teams(man.Team.Side))
            {
                if (team==man.Team || team.Wiped || team.TrenchOrder!=team.LastOrder ||
                    team.Accepted.TrenchPosts==null) continue;
                foreach (var post in team.Accepted.TrenchPosts)
                    if (Battlefield.DistanceToLine(post,man.Goal,point)<Battlefield.TrenchFloorRadius) return true;
            }
            return false;
        }

        static Person FallenAt(List<Person> candidates,Vector2 point)
        {
            foreach (var b in candidates) if (b.LiesOn(point)) return b;
            return null;
        }

        // Only a casualty on the assigned post changes it. A blocked bend still gets a detour.
        void ReplaceBlockedPost(Person p)
        {
            var casualty=FallenAt(p.FallenNearby,p.Goal);
            if (casualty==null) return;
            // Inside a narrow cut, search from this side of the casualty.
            trenchPaths.Begin(p.FollowingTrench ? p.Position : p.Goal);
            while (NextPost(trenchPaths,out var point,p.FollowingTrench ? casualty : null))
            {
                if (FallenAt(people,point)!=null || !Map.RoomFor(p,point,reserved:true) || BeyondNeighbours(p,point)) continue;
                p.MarchGoal=point;
                if (p.Accept(Map,point,p.LastOrder)) return;
                break;
            }
            p.MarchGoal=default;
            p.EndApproach(Map);
        }

        // A move beside a line is a request to man it. A move out of it, through it
        // or beyond the end is still a move. Use only our own reports and works.
        const float PostReach=2*FightingInterval;
        const float Adjacent=FightingInterval+1f/TrenchWalk.SamplesPerMetre;
        Vector2[] NearbyPosts(Group unit,Vector2 at,out Structure host,List<MovePlace> company=null,bool issue=false)
        {
            host=null;
            if (!unit.Ready || !unit.Stats.Human || !unit.HasReports || unit.Garrison>=0 ||
                Profile.Battery(unit.Role) ||
                Map.CutWeight(unit.Position)>=Battlefield.TrenchFloor || Map.AtBags(at)) return null;
            float best=PostReach*PostReach;
            Vector2 line=default;
            foreach (var site in Of(unit.Side).Sites)
            {
                if (site.Lost || site.Host is not { Holdable:true } works ||
                    !site.Plan.Ring && site.Type!=Works.ForwardBase) continue;
                float gap=(site.Position-at).sqrMagnitude;
                if (gap>=best || Vector2.Dot(at-site.Position,unit.Position-site.Position)<0) continue;
                int room=0;
                for (int i=0;i<works.Holders.Length;i++)
                    if (works.SafePost(i) && (works.Holders[i]==null || works.Holders[i].Team.Side!=unit.Side)) ++room;
                foreach (var other in Desk(unit.Side).Units)
                    if (other!=unit && other.Pending && other.Target==works.Id) room-=other.Present;
                if (company!=null)
                    foreach (var prior in company)
                        foreach (var post in prior.Places)
                            if (post.Post>=0 && post.Post<works.Holders.Length && post.At==works.Post(post.Post)) --room;
                if (room>=unit.Present) { host=works; best=gap; }
            }
            if (host!=null) return null;
            foreach (var cut in Map.Cuts)
            {
                if (cut.side!=unit.Side) continue;
                var point=Battlefield.NearestOnLine(at,cut.a,cut.b);
                float gap=(point-at).sqrMagnitude;
                if (gap>=best || Vector2.Dot(at-point,unit.Position-point)<0 ||
                    !Map.Routes.OpenSegment(at,point,Travel.Foot)) continue;
                if (gap>Battlefield.TrenchFloorRadius*Battlefield.TrenchFloorRadius &&
                    Mathf.Abs(Vector2.Dot((at-point).normalized,(cut.b-cut.a).normalized))>.707107f) continue;
                best=gap;
                line=point;
            }
            if (line==default) return null;
            trenchGuard.Clear();
            trenchGuard.Add(unit);
            var shared=SharedLine(trenchGuard,line,company);
            if (shared!=null)
                foreach (var (g,posts) in shared)
                    if (g==unit && posts.Length==unit.Present)
                    {
                        if (issue) ShiftNeighbours(trenchGuard,shared);
                        return posts;
                    }
            FindPosts(trenchGuard,line,guardPosts,company);
            return guardPosts.Count==unit.Present ? guardPosts.ToArray() : null;
        }

        Vector2 PostFront(Group unit,Vector2 at)
        {
            if (unit.Reports[unit.LeaderSlot].News(Ticks) is { } news && news.Position!=at)
                return (news.Position-at).normalized;
            Map.Banks.IndexCuts();
            int run=NearestPost(at,out _);
            if (run>=0)
            {
                var cut=Map.Cuts[run];
                if (cut.side==unit.Side) return Vector2.Perpendicular(cut.b-cut.a).normalized*cut.front;
            }
            return default;
        }

        // Only reports and the company's own pending orders are known here.
        // Reuse this preview for the order so each ring means one real place.
        internal int PlanOccupation(List<Group> selection,Vector2 at,List<Vector2> places,List<MovePlace> company=null)
        {
            var shared=SharedLine(selection,at,company);
            if (shared!=null)
            {
                places.Clear();
                foreach (var (g,posts) in shared) if (selection.Contains(g)) places.AddRange(posts);
                return places.Count;
            }
            return FindPosts(selection,at,places,company);
        }

        int FindPosts(List<Group> selection,Vector2 at,List<Vector2> places,List<MovePlace> company=null)
        {
            places.Clear();
            if (!Map.TrenchHere(at)) return 0;
            int needed=InfantryCount(selection);
            if (needed==0) return 0;

            Map.Banks.IndexCuts();
            if (NearestPost(at,out var start)<0) return 0;
            // A footprint can cover the nearest sample. Stay on the clicked
            // line when looking for a usable place beside it.
            var first=Map.Banks.Posts[start].point;
            if (!Map.Routes.Free(first,Travel.Foot) || !CanReachPosts(selection,first))
            {
                var rejected=start;
                if (NearestPost(at,out start,selection,rejected)<0) return needed;
            }
            first=Map.Banks.Posts[start].point;
            ReservePosts(selection);
            if (company!=null)
                foreach (var prior in company)
                    if (prior.Unit!=selection[0])
                        foreach (var post in prior.Places) reservedLine.Add(post.At);
            int occupied=reservedLine.Count;
            // Keep only the terrain walk. Reservations can change even within one tick.
            var survey=(start,Map.RefugeTerrain);
            if (!postOptionsAt.Equals(survey))
            {
                postOptionsAt=survey;
                postOptions.Clear();
                postWalk.Begin(Map.Banks.Posts[start].point);
            }
            // A short straight frontage belongs to this file. Do not extend one
            // wing around a corner while a tighter file fits on the same face.
            var cut=Map.Cuts[Map.Banks.Posts[start].run];
            var axis=(cut.b-cut.a).normalized;
            const int scale=TrenchWalk.SamplesPerMetre;
            int Span(int dir)
            {
                int cells=0;
                while (cells<needed*scale*FightingInterval)
                {
                    var point=first+axis*(dir*(cells+1f)/scale);
                    if (!Map.Banks.Posts.ContainsKey(Vector2Int.RoundToInt(point*scale))) break;
                    cells++;
                }
                return cells;
            }
            int left=Span(-1), right=Span(1);
            float pitch=SquadInterval(((left+right)/needed)/(float)scale,posted:true);
            // Keep both wings available around the ordered point when the shorter one has room.
            float wing=(Mathf.Min(left,right)/Mathf.Max(1,(needed-1)/2))/(float)scale;
            if (wing*wing>=Battlefield.SlotGapSquared) pitch=Mathf.Min(pitch,wing);
            // Never pack below the existing bay clearance. A curved run can
            // spread out too when there is no straight front to fill.
            bool straight=pitch*pitch>=Battlefield.SlotGapSquared;
            for (float gap=straight ? pitch : FightingInterval;gap>=1;gap-=1f/scale)
            {
                int next=0;
                reservedLine.RemoveRange(occupied,reservedLine.Count-occupied);
                while (reservedLine.Count-occupied<needed)
                {
                    if (next==postOptions.Count)
                    {
                        if (!NextPost(postWalk,out var point)) break;
                        postOptions.Add(point);
                    }
                    var spot=postOptions[next++];
                    if (straight && !TrenchWalk.OnFloor(Map,first,spot)) continue;
                    ClaimPost(spot,Mathf.Max(CloseGapSquared,gap*gap));
                }
                if (reservedLine.Count-occupied<=places.Count) continue;
                places.Clear();
                for (int i=occupied;i<reservedLine.Count;i++) places.Add(reservedLine[i]);
                if (places.Count==needed) return needed;
            }
            // On a short stub a centre post can leave half a place unused
            // at each end. Pack inwards before assigning the reserve.
            for (int pass=0;pass<2 && places.Count<needed;pass++)
            {
                reservedLine.RemoveRange(occupied,reservedLine.Count-occupied);
                for (int i=0;i<postOptions.Count;i++)
                {
                    var point=postOptions[pass==0 ? i : postOptions.Count-1-i];
                    if (ClaimPost(point,CloseGapSquared) && reservedLine.Count-occupied==needed) break;
                }
                if (reservedLine.Count-occupied<=places.Count) continue;
                places.Clear();
                for (int i=occupied;i<reservedLine.Count;i++) places.Add(reservedLine[i]);
                if (pass==1) places.Reverse();
            }
            // The preview and the order contain only real posts. An empty run still shows the shortage.
            return places.Count>0 ? places.Count : needed;
        }

        bool CanTakePosts(Group g) => Able(g,aboard:true) && g.Stats.Human;

        bool CanReachPosts(List<Group> selection,Vector2 post)
        {
            postSearch.Prepare(Map,post);
            foreach (var g in selection)
            {
                if (!CanTakePosts(g)) continue;
                foreach (ref readonly var person in g.Reports)
                {
                    if (person.Condition is Condition.Dead or Condition.Unable) continue;
                    var from=person.Building>=0 ? Structures[person.Building].Door : person.Position;
                    if (!Map.Routes.Nearest(from,Travel.Foot,out var open)) return false;
                    var route=trenchPaths.PassageTo(Map,open,post,null,postSearch);
                    if (route==TrenchWalk.Passage.Blocked ||
                        route==TrenchWalk.Passage.Separate && !Map.Routes.Reachable(open,post,Travel.Foot)) return false;
                }
            }
            return true;
        }

        void ReservePosts(List<Group> selection)
        {
            reservedLine.Clear();
            foreach (var g in Desk(selection[0].Side).Units)
            {
                if (g.Safe) continue;
                bool moving=selection.Contains(g) && CanTakePosts(g);
                // The old assignment still stands if the next order is refused.
                if (!moving && g.Pending && g.Dead<g.Reports.Length)
                {
                    if (g.TrenchPosts!=null) reservedLine.AddRange(g.TrenchPosts);
                    if (g.SupersededPosts!=null)
                        foreach (var request in g.SupersededPosts) reservedLine.AddRange(request.posts);
                }
                bool assigned=!moving && g.ReportedPosts!=null;
                if (assigned && g.Trench.pending) reservedLine.AddRange(g.ReportedPosts);
                // ResolveBodies still sees a casualty until a carrier takes them away.
                foreach (ref readonly var person in g.Reports)
                {
                    if (assigned && !g.Trench.pending && person.Condition!=Condition.Dead && person.TrenchPost!=default)
                    {
                        reservedLine.Add(person.TrenchPost);
                        // A drop beside the post still blocks a second patch of floor.
                        if (person.Position.Equals(person.TrenchPost)) continue;
                    }
                    if ((!moving || person.Condition is Condition.Unable or Condition.Dead) && person.Building<0 &&
                        !person.Recovered && person.Duty!=Duty.Evacuated && Map.CutWeight(person.Position)>1.09f)
                        reservedLine.Add(person.Position);
                }
            }
        }

        bool ClaimPost(Vector2 point,float gapSquared)
        {
            foreach (var taken in reservedLine)
                if ((point-taken).sqrMagnitude<gapSquared) return false;
            reservedLine.Add(point);
            return true;
        }

        internal int InfantryCount(List<Group> selection)
        {
            int total=0;
            foreach (var g in selection)
                if (CanTakePosts(g)) total+=g.Present;
            return total;
        }

        List<(Group unit,Vector2[] posts)> Frontages(List<Group> units,List<Vector2> places)
        {
            var line=new List<(Group unit,Vector2[] posts)>();
            var file=units.FindAll(CanTakePosts);
            if (file.Count==1) { line.Add((file[0],places.ToArray())); return line; }
            Map.Banks.IndexCuts();
            places=LinePosts(places);
            // Squads already on the line should not have to cross one another.
            int Nearest(Group g)
            {
                int nearest=0;
                for (int i=1;i<places.Count;i++)
                    if ((places[i]-g.Position).sqrMagnitude<(places[nearest]-g.Position).sqrMagnitude) nearest=i;
                return nearest;
            }
            file.Sort((a,b)=>
            {
                int order=Nearest(a)-Nearest(b);
                return order!=0 ? order : a.Id.CompareTo(b.Id);
            });
            int total=InfantryCount(file),men=0,start=0;
            foreach (var g in file)
            {
                men+=g.Present;
                int end=(men*places.Count+total/2)/total;
                var posts=new Vector2[end-start];
                places.CopyTo(start,posts,0,posts.Length);
                if (posts.Length>1) (posts[0],posts[posts.Length/2])=(posts[posts.Length/2],posts[0]);
                line.Add((g,posts));
                start=end;
            }
            return line;
        }

        // Rebuild from settled reports on receipt too. Only the arriving squads'
        // places travel over the wire. A stale offer must never displace a new order.
        List<(Group unit,Vector2[] posts)> SharedLine(List<Group> selection,Vector2 at,List<MovePlace> company=null,bool receipt=false)
        {
            if (selection.Count==0 || !Map.TrenchHere(at)) return null;
            List<Group> together=null;
            int incoming=InfantryCount(selection);
            // A small team can use individual vacancies without moving a whole file.
            if (incoming==0 || !selection.Exists(g=>(g.Stats.AssaultSquad || g.Stats.EngineeringTools) && CanTakePosts(g))) return null;
            Map.Banks.IndexCuts();
            if (NearestPost(at,out var key)<0) return null;
            var first=Map.Banks.Posts[key].point;
            Vector2 center=default;
            int count=0;
            foreach (var g in Desk(selection[0].Side).Units)
            {
                if (g.Pending || g.Trench.pending || g.Trench.posted==0 || g.TrenchPosts is not { Length:>0 } ||
                    selection.Contains(g) || !CanTakePosts(g)) continue;
                float reach=(incoming+g.Present)*FightingInterval;
                if ((g.TrenchPosts[0]-first).sqrMagnitude>reach*reach ||
                    !TrenchWalk.OnFloor(Map,first,g.TrenchPosts[0])) continue;
                if (!receipt)
                {
                    bool overlaps=false;
                    float wing=incoming*FightingInterval*.5f;
                    foreach (var post in g.TrenchPosts)
                        if ((post-first).sqrMagnitude<=wing*wing) { overlaps=true; break; }
                    if (!overlaps) continue;
                }
                together??=new List<Group>(selection);
                together.Add(g);
                foreach (var p in g.TrenchPosts) { center+=p; ++count; }
            }
            if (count==0) return null;
            var all=new List<Vector2>();
            FindPosts(together,center/count,all,company);
            if (all.Count<together.Count) return null;
            var line=Frontages(together,all);
            foreach (var entry in line) if (entry.posts.Length==0) return null;
            return line;
        }

        void ShiftNeighbours(List<Group> selection,List<(Group unit,Vector2[] posts)> line)
        {
            foreach (var (unit,posts) in line)
                if (!selection.Contains(unit)) Transmit(Team(unit),Intent.Move,posts[0],"Occupy trench",posts:posts);
        }

        static bool SameOffer(List<Group> selection,List<Vector2> places,List<(Group unit,Vector2[] posts)> line)
        {
            int i=0;
            foreach (var (unit,posts) in line)
                if (selection.Contains(unit))
                    foreach (var post in posts)
                        if (i>=places.Count || !post.Equals(places[i++])) return false;
            return i==places.Count;
        }

        // The preview expands outwards from the click. Walk back from its far end
        // so neighbours along a bend stay together, even on parallel returns.
        List<Vector2> LinePosts(List<Vector2> places)
        {
            var pending=new HashSet<Vector2>(places);
            var line=new List<Vector2>(places.Count);
            trenchPaths.Begin(places[^1]);
            while (pending.Count>0 && NextPost(trenchPaths,out var at))
                if (pending.Remove(at)) line.Add(at);
            // An order in flight can predate a centre-line survey change.
            foreach (var at in places) if (pending.Contains(at)) line.Add(at);
            return line;
        }

        internal bool OccupyTrench(List<Group> selection,List<Vector2> places,bool run,Vector2 arrival=default)
        {
            int needed=InfantryCount(selection);
            if (places.Count==0 || places.Count>needed || !CanReachPosts(selection,places[0])) return false;
            var center=places[0];
            var armour=selection.FindAll(g=>!g.Stats.Human && Able(g));
            var support=SupportPlaces(armour,center,arrival);
            var line=SharedLine(selection,places[0],receipt:true);
            if (line!=null && SameOffer(selection,places,line)) ShiftNeighbours(selection,line);
            else
            {
                ReservePosts(selection);
                foreach (var post in places)
                    if (!ClaimPost(post,CloseGapSquared) || !trenchPaths.Plan(Map,post,places[0],null,posts:postSearch)) return false;
                line=Frontages(selection,places);
            }
            foreach (var (g,posts) in line)
                if (selection.Contains(g))
                    Transmit(Team(g),Intent.Move,posts.Length>0 ? posts[0] : places[0],"Occupy trench",
                        run:run || Team(g).Tempo==Tempo.Fast,arrival:arrival.normalized,posts:posts);
            // A vehicle that finds no place behind the trench stays where it is.
            foreach (var p in support) if (p.Refusal==null) Move(p.Unit,p.Point,false,(center-p.Point).normalized,null);
            return true;
        }

        // Choose at local delivery so earlier walkers already claim their destinations.
        // Keep the current position if the only alternatives are open ground or another cut.
        Vector2 TrenchCover(Person member,Vector2 post,Vector2[] posts)
        {
            if (!member.Mobile) return member.Position;
            var best=member.Position;
            // A reserve can shelter on the rear slope without claiming a floor post.
            float depth=Battlefield.CutRadius-(Battlefield.TrenchFloor+Battlefield.TrenchBank)*.5f;
            foreach (var bay in posts)
            {
                int run=NearestPost(bay,out _);
                if (run<0) continue;
                var cut=Map.Cuts[run];
                var back=-Vector2.Perpendicular(cut.b-cut.a).normalized*cut.front;
                var point=bay+back*depth;
                if (!Map.Sheltered(point,out bool floor) || floor || !Map.StepClear(member,point,reserved:true) ||
                    !Map.Routes.OpenSegment(bay,point,Travel.Foot)) continue;
                bool taken=false;
                foreach (var p in member.Team.People)
                    if (p!=member && p.Mobile && p.MarchGoal==default && (p.Goal-point).sqrMagnitude<CloseGapSquared)
                    { taken=true; break; }
                if (!taken) return point;
            }
            float distance=12*12;
            if ((member.InTrench || member.Inside) && (post-best).sqrMagnitude<=distance) return best;
            for (int r=1;(r-1)*(r-1)<distance;r++)
            for (int y=-r;y<=r;y++)
            for (int x=-r;x<=r;x+=Mathf.Abs(y)==r ? 1 : 2*r)
            {
                var point=Map.Routes.WallSlot(new Vector2((int)post.x+x+.5f,(int)post.y+y+.5f),post);
                float gap=(post-point).sqrMagnitude;
                if (gap<Battlefield.SlotGapSquared || gap>=distance ||
                    !Map.RefugeGround(point,out _,out bool floor,member.Team.Side) || floor ||
                    !member.CoveredHere(Map,point,Ticks) || !Map.Routes.OpenSegment(post,point,Travel.Foot) ||
                    !Map.RoomFor(member,point,reserved:true)) continue;
                best=point;
                distance=gap;
            }
            return best;
        }

        bool ApproachOpen(Vector2 port,Vector2 sill) =>
            TrenchHub.ClearApproach(Map,port,sill) &&
            !DeliveryLane((port+sill)*.5f,0);

        internal bool PortOpen(TrenchHub hub,int face) =>
            (uint)face<hub.Faces && PortOpen(hub,face,hub.Port(face));

        bool PortOpen(TrenchHub hub,int face,Vector2 port) =>
            Map.Size.Inside(port,1) && Map.Routes.Buildable(port) && !DeliveryLane(port,0) &&
            (!hub.Plan.Garrison || ApproachOpen(port,hub.Approach(face)));

        // The way down stays clear of roads, rails, rock, paving and planned work. Where it
        // doesn't fit the crew walks to the door over open ground.
        void DigPassage(Force f,TrenchHub gun)
        {
            if (gun.Entrance.LinkedEntrance || !PortOpen(gun,0)) return;
            // The way round behind it is still being dug and will pass the door.
            foreach (var job in f.Works)
                if (job.Type==Works.Trench && job.Away(gun.Port(0))<TrenchBanks.JoinRadius) return;
            for (int i=0;i<=8;i++)
            {
                var p=gun.PassagePoint(i/8f);
                if (!Map.Size.Inside(p,1.5f) || !Map.Routes.Free(p,Travel.Foot) || Map.OnRoad(p) || Map.Rail(p) ||
                    Map.CutWeight(p)>.13f || DeliveryLane(p,0)) return;
                foreach (var job in f.Works)
                    if (!job.Line && job.Building==null && InRect(p,job.Start,job.Yaw,job.Plan.Width,job.Plan.Depth,1.2f)) return;
            }
            gun.DigPassage(Map);
        }

        // A cardinal outpost socket and the gun's rear socket share a single landing.
        void PairGun(TrenchHub gun,TrenchHub post)
        {
            if (!gun.Gun || !gun.Active || gun.Entrance is not { } host || host.LinkedEntrance && !host.OwnPassage ||
                !post.Plan.Hub || post.Side!=gun.Side || !post.Active) return;
            var rear=gun.Port(0);
            for (int i=0;i<post.Faces;i++)
            {
                var port=post.Port(i);
                if ((port-rear).sqrMagnitude>.01f || !PortOpen(post,i,port) || !PortOpen(gun,0,rear)) continue;
                // The FOB already has a surface yard. Keep its foundation and delivery lane intact.
                if (post.Plan.Ring) post.JoinPost(Map,port,port);
                gun.JoinPost(Map,port,port);
                return;
            }
        }

        TrenchEnd Join(Force owner,List<Vector2> drawn,bool reverse,TrenchHub? draft=null)
        {
            int index=reverse ? drawn.Count-1 : 0, step=reverse ? -1 : 1;
            var p=drawn[index];
            var result=NearestTrench(owner,p,3.6f,out _);
            float best=result.Attached ? (result.Point-p).sqrMagnitude : 3*3;
            bool Distant(Blueprint plan,Vector2 center) => (center-p).sqrMagnitude>Laws.Square(plan.Radius+6);
            void Consider(TrenchHub hub,bool planned)
            {
                bool inside=hub.Contains(p,.65f);
                // A drag sampled through a roof should leave by the side it
                // crosses, not double back through the building after snapping.
                Vector2 toward=default;
                if (inside)
                {
                    int next=index;
                    while ((uint)(next+step)<drawn.Count && hub.Contains(drawn[next],TrenchHub.Apron)) next+=step;
                    toward=(drawn[next]-hub.Center).normalized;
                }
                int chosen=-1;
                for (int face=0;face<hub.Faces;face++)
                {
                    var q=hub.Port(face);
                    float score=(q-p).sqrMagnitude;
                    if (inside) score=-10-Vector2.Dot(toward,hub.Normal(face))+.002f*score;
                    if (score>=best || !PortOpen(hub,face,q)) continue;
                    best=score;
                    chosen=face;
                }
                if (chosen<0) return;
                int trim=index;
                float margin=Blueprint.Of(Works.Trench).Width*.5f;
                while ((uint)(trim+step)<drawn.Count && hub.Contains(drawn[trim+step],margin)) trim+=step;
                result=new TrenchEnd(hub.Port(chosen),hub.Name,planned,hub.Sill(chosen),System.Math.Abs(trim-index));
            }
            foreach (var hub in Map.TrenchHubs)
                if (hub.Side==owner.Side && hub.Active && !Distant(hub.Plan,hub.Center)) Consider(hub,false);
            foreach (var job in owner.Works)
                if (!job.Line && job.Building==null && job.Plan.Placeable && !Distant(job.Plan,job.Start))
                    Consider(new TrenchHub(job.Plan,job.Start,job.Yaw,job.Side),true);
            if (draft is TrenchHub draftHub && !Distant(draftHub.Plan,draftHub.Center)) Consider(draftHub,true);
            return result;
        }

        readonly List<Vector2> lineEnds=new(2);
        List<Vector2> Endpoints(Vector2 a,Vector2 b)
        {
            lineEnds.Clear();
            lineEnds.Add(a);
            lineEnds.Add(b);
            return lineEnds;
        }

        // Prefer the nearest cut or base. Access shares the excavation rate.
        internal const int AccessLimit=60;
        readonly List<Vector2> staffAccess=new(12);
        internal int PreviewAccess(Works type,Vector2 at,float yaw,List<Vector2> route,
            out TrenchEnd from,out TrenchEnd to,Force owner=null)
        {
            owner??=Own;
            from=to=default;
            route.Clear();
            var plan=Blueprint.Of(type);
            if (!plan.Hub && !plan.Gun) return 0;
            var draft=new TrenchHub(plan,at,yaw,owner.Side);
            if (plan.Gun)
            {
                if (!InLine(owner,plan,at,yaw,route,out var line) || PathError(owner,Works.Trench,route,true,draft)!=null)
                {
                    route.Clear();
                    return 0;
                }
                from=new TrenchEnd(draft.Port(0),"Trench",line!=null);
                to=new TrenchEnd(route[^1],"Trench",line!=null);
                return line==null ? Mathf.CeilToInt(Assignment.PathLength(route)) : Mathf.Max(1,Longer(line,route));
            }
            float reach=AccessLimit+plan.Radius+TrenchHub.Apron;
            var cut=NearestTrench(owner,at,reach,out _);
            Vector2? site=null;
            float best=reach+8;
            void Consider(Works kind,Vector2 point,float radius)
            {
                if (!Blueprint.Of(kind).Hub) return;
                float gap=(point-at).magnitude-radius-TrenchHub.Apron;
                if (gap>=best) return;
                best=gap;
                site=point;
            }
            foreach (var hub in Map.TrenchHubs)
                if (hub.Side==owner.Side && hub.Active) Consider(hub.Plan.Type,hub.Center,hub.Plan.Radius);
            foreach (var w in owner.Works)
                if (!w.Line) Consider(w.Type,w.Start,w.Plan.Radius);

            bool cutFirst=cut.Attached && (!site.HasValue || (cut.Point-at).magnitude<=best);
            for (int i=0;i<2;i++)
            {
                bool trench=(i==0)==cutFirst;
                if (trench ? !cut.Attached : !site.HasValue) continue;
                var ends=Endpoints(at,trench ? cut.Point : site.Value);
                if (PlanLine(owner,Works.Trench,ends,out _,out var a,out var b,route,draft,TrenchShape.Zigzag)!=null ||
                    !a.Planned || a.Sill==a.Point || !b.Attached) continue;
                int metres=Mathf.CeilToInt(Assignment.PathLength(route));
                if (metres>AccessLimit) continue;
                from=a;
                to=b;
                return metres;
            }
            route.Clear();
            return 0;
        }

        internal OrderCheck BuildLinked(Force owner,Works type,Vector2 at,float yaw)
        {
            PreviewAccess(type,at,yaw,staffAccess,out _,out _,owner);
            return PlaceConnected(owner,type,at,yaw,null,false,staffAccess,out _);
        }

        internal OrderCheck PlaceConnected(Force f,Works type,Vector2 at,float yaw,IList<Group> builders,bool queue,
            List<Vector2> preview,out bool linked)
        {
            var plan=Blueprint.Of(type);
            linked=false;
            if (plan.Gun && preview.Count>=2)
            {
                // The trench can have changed since the player saw it.
                if (!InLine(f,plan,at,yaw,bypass,out var line) || !Same(bypass,preview)) return new OrderCheck(TrenchInWay);
                var allowed=Commission(f,type,at,null,yaw,builders,queue,joined:true);
                if (!allowed.Success) return allowed;
                linked=true;
                if (line!=null) Reroute(f,line,preview);
                else
                {
                    var way=new Assignment { Type=Works.Trench,Side=f.Side };
                    way.Path.AddRange(preview);
                    Lead(f,f.Works[^1],way);
                }
                return allowed;
            }
            var check=Commission(f,type,at,null,yaw,builders,queue);
            linked=check.Success && preview.Count>=2 && plan.Hub && AddAccess(f,preview);
            return check;
        }

        static bool Same(List<Vector2> a,List<Vector2> b)
        {
            if (a.Count!=b.Count) return false;
            for (int i=0;i<a.Count;i++) if (a[i]!=b[i]) return false;
            return true;
        }

        // What it adds to a planned trench to go round instead of straight on, in paid metres.
        static int Longer(Assignment line,List<Vector2> around) =>
            Mathf.CeilToInt(line.Length-(line.At(around[^1])-line.At(around[0]))+Assignment.PathLength(around))-Mathf.CeilToInt(line.Length);

        void Reroute(Force owner,Assignment line,List<Vector2> around)
        {
            int more=Longer(line,around)*line.Plan.Cost;
            float from=line.At(around[0]), to=line.At(around[^1]), done=line.Metres, walked=0;
            int first=line.Path.Count, last=0;
            for (int i=0;i<line.Path.Count;i++)
            {
                if (i>0) walked+=(line.Path[i]-line.Path[i-1]).magnitude;
                if (walked>from && walked<to) last++;
                if (walked>from && first==line.Path.Count) first=i;
            }
            line.Path.RemoveRange(first,last);
            line.Path.InsertRange(first,around);
            line.Measure();
            line.Done=done/line.Length;
            // Before the first spade everybody gets a new stretch. Whoever digs from its beginning goes on to the new end.
            if (done<=0) line.Faces.Clear();
            foreach (var face in line.Faces)
            {
                face.To=line.Length;
                face.Share=line.Completed;
            }
            line.Paid+=more;
            if (line.Funded) owner.Supplies-=more;
        }

        void Lead(Force owner,Assignment site,Assignment access)
        {
            access.Measure();
            site.Access=access;
            access.AccessFor=site;
            Book(owner,access);
        }

        // Recheck the previewed spur against the new foundation.
        bool AddAccess(Force owner,List<Vector2> preview)
        {
            var site=owner.Works[^1];
            // Reuse the previewed landing, not the roof centre. Turning a
            // diagonal centre-to-centre line into a centre-to-port line can
            // otherwise select the adjacent face on release.
            var hub=new TrenchHub(site.Plan,site.Start,site.Yaw,owner.Side);
            bool matches=false;
            for (int face=0;face<4;face++) matches|=hub.Port(face)==preview[0];
            if (!matches) return false;
            var ends=Endpoints(preview[0],preview[^1]);
            var job=new Assignment { Type=Works.Trench, Side=owner.Side };
            if (PlanLine(owner,Works.Trench,ends,out _,out var from,out var to,job.Path,shape:TrenchShape.Zigzag)!=null ||
                !from.Planned || !to.Attached || job.Path.Count!=preview.Count) return false;
            if (!Same(job.Path,preview) || Assignment.PathLength(job.Path)>AccessLimit) return false;
            Lead(owner,site,job);
            return true;
        }

        // A second click on the same connection shouldn't buy the same work
        // twice. Look along the actual bends, not the chord between the ends.
        bool Covered(Force owner,List<Vector2> path)
        {
            // The spoil from the ends of a narrow gap can meet before the
            // centre lines do. Use actual segments for these small splices.
            if (path.Count==2 && (path[1]-path[0]).sqrMagnitude<3*3)
                return NearestTrench(owner,(path[0]+path[1])*.5f,.15f,out _).Attached;
            for (int i=1;i<path.Count;i++)
            {
                var a=path[i-1];
                var b=path[i];
                int count=Mathf.Max(1,Mathf.CeilToInt((b-a).magnitude));
                for (int j=0;j<count;j++)
                {
                    var p=Vector2.Lerp(a,b,(j+.5f)/count);
                    if (Map.CutWeight(p)>1.6f) continue;
                    bool planned=false;
                    foreach (var job in owner.Works)
                        if (job.Type==Works.Trench && job.Away(p)<.25f) { planned=true; break; }
                    if (!planned) return false;
                }
            }
            return true;
        }

        // Scratch is local to this match and never returned or kept by a job.
        readonly List<Vector2> centerline=new(40);
        readonly List<Vector2> bypass=new(4);

        // A short, bounded dogleg on either side of an obstruction. Only for
        // point-to-point links; a player who drew a bend chose their own route.
        bool Bypass(Force owner,Vector2 a,Vector2 b,List<Vector2> route,TrenchHub? draft)
        {
            var d=b-a;
            if (d.sqrMagnitude<7*7 || d.sqrMagnitude>LineLimit*LineLimit) return false;
            var across=Vector2.Perpendicular(d).normalized;
            for (int width=4;width<=8;width+=4)
            for (int side=-1;side<=1;side+=2)
            {
                var shift=across*(side*width);
                bypass.Clear();
                bypass.Add(a);
                bypass.Add(a+d*.25f+shift);
                bypass.Add(b-d*.25f+shift);
                bypass.Add(b);
                if (PathError(owner,Works.Trench,bypass,true,draft)!=null) continue;
                route.Clear();
                route.AddRange(bypass);
                return true;
            }
            return false;
        }

        Site RingSpur(Force owner,Vector2 sill,Vector2 port)
        {
            const float reach=PostRadius+.01f;
            foreach (var post in owner.Sites)
            {
                if (!post.Plan.Ring || post.Lost || post.Host==null || post.Host.Collapsed ||
                    (post.Position-sill).sqrMagnitude>reach*reach) continue;
                var hub=new TrenchHub(post.Plan,post.Position,post.Yaw,owner.Side,post,post.Host);
                for (int face=0;face<4;face++)
                    if (sill==hub.Sill(face) && port==hub.Port(face) && PortOpen(hub,face)) return post;
            }
            return null;
        }

        // A click names a place to dig, not a line. The cut shifts a few metres, facing as asked, then turns, until it lies
        // clear of rocks, fences and walls. It turns past 45 degrees only when nothing flatter fits. Dragged lines stay as drawn.
        internal List<Vector2> DigLine(Force owner,Vector2 at,Vector2 right,TrenchShape shape,List<Vector2> line)
        {
            // Of two turns alike, the one that faces the nearest known enemy comes first.
            var front=Vector2.Perpendicular(right);
            float lean=1, near=float.PositiveInfinity;
            foreach (var seen in Desk(owner.Side).Contacts.Values)
                if (seen.Located(Ticks) && DistanceSquared(at,seen.Position) is var far && far<near)
                    (near,lean)=(far,BattleMath.SignedAngle(front,seen.Position-at)<0 ? -1 : 1);
            void Lay(Vector2 middle,Vector2 along)
            {
                line.Clear();
                line.Add(middle-along*4);
                line.Add(middle+along*4);
            }
            // Turns in steps of 22.5 degrees. Places: the one asked for, then eight round it at 2, 4 and 6 m.
            for (int from=0;from<=3;from+=from==0 ? 1 : 2)
            for (int place=0;place<=24;place++)
            for (int turn=from;turn<=(from==0 ? 0 : from+1);turn++)
            for (int side=turn==0 ? 1 : -1;side<=1;side+=2)
            {
                var shift=place==0 ? default : Person.Rotate(right,(place-1)%8*45)*(2*(1+(place-1)/8));
                Lay(at+shift,turn==0 ? right : Person.Rotate(right,-side*lean*turn*22.5f));
                if (PlanLine(owner,Works.Trench,line,out _,out _,out _,digDraft,shape:shape)==null) return line;
            }
            // Nothing near fits: the line asked for says why.
            Lay(at,right);
            return line;
        }
        [LanLocal("preview")] readonly List<Vector2> digDraft=new(24);

        // Resolve geometry before pricing: having fewer supplies must never
        // change the physical path between preview and commission.
        internal string PlanLine(Force owner,Works type,List<Vector2> raw,out List<Vector2> route,
            out TrenchEnd from,out TrenchEnd to,List<Vector2> buffer=null,TrenchHub? draft=null,
            TrenchShape shape=TrenchShape.Drawn) =>
            CheckLine(owner,type,raw,out route,out from,out to,buffer,draft,shape).Error;

        OrderCheck CheckLine(Force owner,Works type,List<Vector2> raw,out List<Vector2> route,
            out TrenchEnd from,out TrenchEnd to,List<Vector2> buffer=null,TrenchHub? draft=null,
            TrenchShape shape=TrenchShape.Drawn)
        {
            from=to=default;
            route=raw;
            if (raw==null || raw.Count<2) return new OrderCheck("Drag a line");
            var plan=Blueprint.Of(type);
            if (!plan.Line) return new OrderCheck("Choose a line");
            float rawLength=Assignment.PathLength(raw);
            if (!float.IsFinite(rawLength)) return new OrderCheck("Invalid line");
            string error;
            if (type==Works.Trench)
            {
                // A straight drag chooses the same building faces as two clicks.
                if (shape==TrenchShape.Straight && raw.Count>2) raw=Endpoints(raw[0],raw[raw.Count-1]);
                from=Join(owner,raw,false,draft);
                // Before the first click both ends of the hover preview are the same sample.
                to=!draft.HasValue && raw.Count==2 && raw[0].Equals(raw[1]) ? from : Join(owner,raw,true);
                // Only a stroke through a foundation needs trimming. Nearby cuts
                // may snap an endpoint but must never erase a freehand corner.
                int first=from.Trimmed;
                int last=raw.Count-1-to.Trimmed;
                centerline.Clear();
                centerline.Add(from.Point);
                for (int i=first+1;i<last;i++) centerline.Add(raw[i]);
                centerline.Add(to.Point);
                // A caller without a preview buffer owns the result across subsequent plans.
                route=buffer ?? new List<Vector2>(shape is TrenchShape.Zigzag or TrenchShape.Bays ? 24 : centerline.Count);
                bool link=from.Attached && to.Attached;
                // Two clicks describe one connection in either direction.
                // Seed bends and choose the detour from a canonical end, then
                // restore the direction the player actually picked.
                bool reverse=link && raw.Count==2 && (from.Point.x>to.Point.x ||
                    from.Point.x==to.Point.x && from.Point.y>to.Point.y);
                if (reverse) centerline.Reverse();
                if (shape==TrenchShape.Zigzag) Zigzag(centerline,route);
                else if (shape==TrenchShape.Bays) TrenchBays(centerline,route);
                else
                {
                    route.Clear();
                    route.AddRange(centerline);
                }
                error=PathError(owner,type,route,link,draft);
                if (error!=null && shape==TrenchShape.Zigzag && (from.Attached || to.Attached) && route.Count>2)
                {
                    // Snapping shifts the bends. Try their mirror before flattening the branch.
                    Zigzag(centerline,route,mirror:true);
                    error=PathError(owner,type,route,link,draft);
                    if (error!=null && PathError(owner,type,centerline,link,draft)==null)
                    {
                        route.Clear();
                        route.AddRange(centerline);
                        error=null;
                    }
                    else if (error!=null && link && raw.Count==2 && Bypass(owner,centerline[0],centerline[1],route,draft)) error=null;
                }
                if (reverse)
                {
                    route.Reverse();
                    if (error!=null) error=PathError(owner,type,route,link,draft);
                }
                if (link && error==null && Covered(owner,route)) return new OrderCheck("Already connected");
            }
            else
            {
                if (buffer!=null && buffer!=raw)
                {
                    buffer.Clear();
                    buffer.AddRange(raw);
                    route=buffer;
                }
                error=PathError(owner,type,route);
            }
            if (error!=null) return new OrderCheck(error);
            int price=plan.Cost==0 ? 0 : Price(type,type==Works.Trench ? Assignment.PathLength(route) : rawLength);
            return owner.Payable(price,0);
        }
    }
}
