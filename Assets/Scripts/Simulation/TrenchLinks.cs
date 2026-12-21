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
        public readonly Vector2 Center;
        public readonly Blueprint Plan;
        public readonly int Side;
        readonly Vector2 back, right;
        readonly Site site;
        readonly Structure host;
        readonly bool main;
        public bool Active => site?.Lost!=true && host?.Collapsed!=true;
        internal bool Gun => Plan.Type is Works.MGNest or Works.Bunker;
        internal int Faces => Gun ? 1 : 4;
        internal Structure Entrance => Gun ? host : null;
        internal bool HasLanding => Active && (!Gun || host?.LinkedEntrance==true);
        internal float LandingReach => Plan.Radius+4;
        public string Name => site?.Name ?? Plan.Name;

        public TrenchHub(Blueprint plan,Vector2 center,float yaw,int side,Site site=null,Structure host=null,bool main=false)
        {
            Plan=plan;
            Center=center;
            Side=side;
            this.site=site;
            this.host=host;
            this.main=main;
            back=Footprint.ToWorld(Vector2.down,Vector2.zero,yaw);
            right=Vector2.Perpendicular(back);
        }

        public Vector2 Normal(int face) => face switch { 0=>back, 1=>right, 2=>-back, _=>-right };
        float Edge(int face) => (face&1)==0 ? Plan.Depth*.5f : Plan.Width*.5f;
        public Vector2 Sill(int face) => Center+Normal(face)*(Plan.Type==Works.Outpost ? Skirmish.PostRadius : Edge(face));
        // The starting yards have a circular keep-clear area outside the model.
        public Vector2 Port(int face) => Gun && host is { LinkedEntrance:true } ? host.Door :
            Center+Normal(face)*(main ? 7.65f : Edge(face)+Apron);

        internal Vector2 GunCutEnd => Sill(0)+back*GunLip;

        // The last grid cell of a gun belongs to its indoor route.
        internal Vector2 Approach(int face) => Gun ? Sill(face)+back*1.45f : Sill(face);

        // Both the clearance survey and the visible steps claim a port on first contact.
        internal bool ClaimLanding(int face,Vector2 a,Vector2 b,HashSet<(Vector2 foot,Vector2 sill)> landings,
            out Vector2 foot,out Vector2 sill)
        {
            foot=Port(face);
            sill=default;
            if (Battlefield.DistanceToLine(foot,a,b)>TrenchBanks.JoinRadius) return false;
            sill=Sill(face);
            return landings.Add((foot,sill));
        }

        public static bool ClearApproach(Battlefield map,Vector2 port,Vector2 sill) =>
            map.Routes.OpenSegment(port,sill,Travel.Foot);

        // The line and the post can finish in either order. Only extend a
        // real cut at a landing, never a proposed or cancelled connection.
        public void JoinPost(Battlefield map,Vector2 a,Vector2 b)
        {
            if (Gun ? host is not { LinkedEntrance:false } : Plan.Type!=Works.Outpost) return;
            if (!Active || Battlefield.DistanceToLine(Center,a,b)>Edge(0)+Apron+.51f) return;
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
                int count=Mathf.CeilToInt((port-sill).magnitude);
                for (int i=0;i<count;i++)
                    map.Dig(Vector2.Lerp(port,sill,i/(float)count),Vector2.Lerp(port,sill,(i+1f)/count),deferBanks:true,side:Side);
                map.Banks.Flush();
            }
        }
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
        public TrenchEnd(Vector2 point,string name=null,bool planned=false,Vector2? sill=null,int trimmed=0)
        {
            Point=point;
            Name=name;
            Planned=planned;
            Sill=sill ?? point;
            Trimmed=trimmed;
        }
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
        static bool ClearsBody(Vector2 from,Vector2 to,Vector2 body)
        {
            const float gap=Skirmish.BodyGap*Skirmish.BodyGap;
            return (to-body).sqrMagnitude>=gap &&
                (Battlefield.NearestOnLine(body,from,to)-body).sqrMagnitude>=Mathf.Min(gap,(from-body).sqrMagnitude);
        }

        internal static bool Open(Battlefield map,Vector2 from,Vector2 to,RoadUser obstacle=null,Vector2? body=null) =>
            OnFloor(map,from,to) && Clear(map,from,to,obstacle,body);

        static bool Clear(Battlefield map,Vector2 from,Vector2 to,RoadUser obstacle,Vector2? body) =>
            map.Routes.OpenSegment(from,to,Travel.Foot) &&
            (obstacle==null || !obstacle.BlocksStep(from,to)) &&
            (!body.HasValue || ClearsBody(from,to,body.Value));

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

        internal bool Next(Battlefield map,out Vector2Int key,out Vector2 point,RoadUser obstacle=null,Vector2? body=null,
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
        internal bool Plan(Battlefield map,Vector2 from,Vector2 to,List<Vector2> path,RoadUser obstacle=null,Vector2? body=null,
            PostSearch posts=null)
        {
            if (map.CutWeight(from)<Battlefield.TrenchFloor || map.CutWeight(to)<Battlefield.TrenchFloor ||
                obstacle!=null && obstacle.Contains(to) || body.HasValue && !ClearsBody(to,to,body.Value) ||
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
            float join=body.HasValue ? Skirmish.BodyGap+1f/SamplesPerMetre : Battlefield.TrenchFloorRadius;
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

        void Trace(Battlefield map,Vector2 from,Vector2Int key,List<Vector2> path,RoadUser obstacle=null,Vector2? body=null,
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

        static Vector2 Landing(Battlefield map,Vector2 at,float reach)
        {
            if (map.CutWeight(at)>=Battlefield.TrenchFloor) return at;
            float nearest=reach*reach;
            var landing=at;
            foreach (var (a,b,_) in map.Cuts)
            {
                var point=Battlefield.NearestOnLine(at,a,b);
                float gap=(point-at).sqrMagnitude;
                if (gap>=nearest || !map.Routes.Free(point,Travel.Foot)) continue;
                landing=point;
                nearest=gap;
            }
            return landing;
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
            out (Vector2 entry,Vector2 exit) link)
        {
            link=default;
            float direct=Vector2.Distance(from,to);
            var nav=map.Routes;
            if (direct<3 || !nav.Free(from,Travel.Foot) || !nav.Free(to,Travel.Foot)) return false;
            var entry=Landing(map,from,direct);
            var exit=Landing(map,to,direct);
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
            float best=direct-1;
            bool found=false;
            int budget=Mathf.CeilToInt(direct*16);
            for (int side=0;side<2;side++)
            {
                bool joined=side==0 ? RunnerSpan(map,exit,entry,from,budget) : RunnerSpan(map,entry,exit,to,budget);
                if (span.Count==0) continue;
                if (side!=0) span.Reverse();
                float cost=Assignment.PathLength(span)*.5f;
                var enter=span[0];
                var leave=span[^1];
                if (cost+Vector2.Distance(from,enter)+Vector2.Distance(leave,to)<best &&
                    Join(from,enter,true,ref cost) && Join(leave,to,false,ref cost) && cost<best)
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

        bool RunnerRoute(Battlefield map,Vector2 point)
        {
            triedTrench=(map.Cuts.Count,map.Routes.RevisionOf(Travel.Foot));
            // After a sustained jam, let the ordinary foot planner go around it.
            if (map.Cuts.Count==0 || Delayed) return false;
            Team.TrenchPaths ??= new TrenchWalk();
            if (!Team.TrenchPaths.RunnerPath(map,Position,point,steps,out var link)) return false;
            runnerCut=link;
            FollowTrench(Position==link.entry);
            return true;
        }

        // A body or vehicle can force a different bend. Preserve the open
        // walk from the end of the boards to the actual door.
        bool PassInTrench(Battlefield map,RoadUser obstacle=null,Vector2? body=null)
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
            if (next==Duty.Moving && Sapping && point==Goal)
            {
                // A blocked bend must never reroute the detail across the berm.
                Team.TrenchPaths ??= new TrenchWalk();
                if (!Team.TrenchPaths.Plan(map,Position,point,steps)) BlockedFootStop(point,next);
                else { FollowTrench(); Duty=next; }
                return true;
            }
            bool exact=ExactFootStop(point,next) || next==Duty.Moving && point==Goal &&
                Building is { LinkedEntrance:true } && point==Building.Door;
            if (!exact && (next!=Duty.Moving || point!=Goal || !OnMarch)) return false;
            if (map.CutWeight(Position)<Battlefield.TrenchFloor) return false;
            triedTrench=(map.Cuts.Count,map.Routes.RevisionOf(Travel.Foot));
            if (map.CutWeight(point)<Battlefield.TrenchFloor) return false;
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
        internal int VigilSince { get; private set; }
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

        internal bool QuietGuard(int tick) => (!InTrench || Vigil==Vigil.Watching && CanWatch(tick)) &&
            Team.Stats.Human && Team.Stats!=Profile.Runner &&
            Team.Party<0 && !Team.Isolated && Team.Garrison==null && HasTeamOrder && Mobile &&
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
            return map.Size.Inside(far,1) && map.ClearView(Position,Team.Stats.Eye,far,1);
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
        internal bool AtParapet(int tick) => Vigil==Vigil.Watching ? CanWatch(tick) :
            Vigil==Vigil.Alert && InTrench && Stance==Stance.Crouch && Team.OrderedStance==null &&
            CanSetPosture && tick>=DiveUntil && tick>=ThrowUntil && Strain<.25f;

        // Prefer the widest view, then whoever has been down longest.
        internal float WatchScore(int tick) => openGround*30-Fatigue*120+Key%7+
            (Vigil==Vigil.Watching ? 0 : Mathf.Min(tick-relievedAt,1800)*.25f);

        internal void TakeWatch(int tick)
        {
            watchUntil=tick+300+Key*37%120;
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
                    standToAt=tick+Mathf.Min(100,Mathf.RoundToInt((source.Position-Position).magnitude*2.5f))+Key*3%5;
                    alertFace=Facing;
                }
                if (RousedUntil(tick)>tick)
                {
                    source=this;
                    standToAt=Mathf.Min(standToAt,tick);
                }
                standDownAt=Mathf.Max(standDownAt,until+120+Key*37%60);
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
            VigilSince=tick;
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
            return center+new Vector2(Mathf.Sin(angle),Mathf.Cos(angle))*PostRadius;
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

        public Vector2 Settle(Works type,Vector2 at,float fallback,out float yaw) =>
            Settle(type,at,fallback,null,false,out yaw,out _);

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
                if (type is Works.Bunker or Works.MGNest &&
                    GunSocket(Own,plan,at,turn,out var socket,out var direction))
                {
                    yaw=turn ?? Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;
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
                    bool gun=type is Works.Bunker or Works.MGNest;
                    float best=gun ? offset*offset+.001f : 1.001f;
                    var spot=at;
                    float angle=yaw;
                    TrenchEnd found=default;
                    void Try(Vector2 direction,float reach,float rotation)
                    {
                        var center=cut.Point+direction*reach;
                        float distance=(center-at).sqrMagnitude;
                        if (distance>=best || Placement(Own,type,center,rotation)!=null) return;
                        float stepIn=type==Works.Outpost ? reach-PostRadius : TrenchHub.Apron;
                        var sill=cut.Point+direction*stepIn;
                        if ((type==Works.Outpost || gun) && !ApproachOpen(cut.Point,sill)) return;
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
                        void Face(Vector2 n) => Try(n,offset,Mathf.Atan2(n.x,n.y)*Mathf.Rad2Deg);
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
                if (hub.Side!=owner.Side || hub.Plan.Type is not (Works.Outpost or Works.ForwardBase) || !hub.Active ||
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
                    float yaw=turn ?? Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;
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
                if (p.x<Mathf.Min(cut.a.x,cut.b.x)-radius || p.x>Mathf.Max(cut.a.x,cut.b.x)+radius ||
                    p.y<Mathf.Min(cut.a.y,cut.b.y)-radius || p.y>Mathf.Max(cut.a.y,cut.b.y)+radius) continue;
                Consider(cut.a,cut.b,false);
            }
            foreach (var job in owner.Works)
                if (job.Type==Works.Trench)
                    for (int i=1;i<job.Path.Count;i++) Consider(job.Path[i-1],job.Path[i],true);
            axis=along.normalized;
            return end;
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
        internal Vector2 DefencePoint(Works type,Vector2 at,Vector2 toward,out Vector2 normal)
        {
            normal=default;
            float best=1.25f*1.25f;
            Vector2 end=at, extension=default;
            void End(Vector2 point,Vector2 other)
            {
                float d=(point-at).sqrMagnitude;
                if (d>=best) return;
                best=d;
                end=point;
                extension=point-other;
            }
            foreach (var wall in Map.Defences)
                if (wall.side==Viewer)
                {
                    End(wall.a,wall.b);
                    End(wall.b,wall.a);
                }
            foreach (var job in Own.Works)
                if (job.Line && job.Type!=Works.Trench && job.Path.Count>=2)
                {
                    End(job.Start,job.Path[1]);
                    End(job.End,job.Path[^2]);
                    for (int i=1;i<job.Path.Count-1;i++)
                    {
                        var p=job.Path[i];
                        if ((p-at).sqrMagnitude<best && Battlefield.DistanceToLine(p,job.Path[i-1],job.Path[i+1])>.1f)
                            End(p,job.Path[i-1]);
                    }
                }
            if (extension!=Vector2.zero)
            {
                if (Map.Routes.Buildable(end)) return end;
                // Finished wire and walls occupy their own end cell. Stop on
                // the first buildable ground along the incoming leg.
                var direction=((toward-end).sqrMagnitude>1 ? toward-end : extension).normalized;
                for (int i=1;i<=32;i++)
                {
                    var p=end+direction*(i*.05f);
                    if (Map.Routes.Buildable(p)) return p;
                }
                return at;
            }

            float half=Blueprint.Of(type).Radius;
            const float bank=TrenchBanks.LipHalf+TrenchBanks.Spill;
            // The outpost's square foundation extends beyond its circular cut.
            Vector2 face=default;
            best=3.2f;
            var fit=at;
            bool NearPost(Vector2 center) => (at-center).sqrMagnitude<=12*12;
            void Post(TrenchHub hub)
            {
                var delta=at-hub.Center;
                float offset=Mathf.Max(hub.Plan.Width*.5f,PostRadius+bank)+half;
                for (int i=0;i<4;i++)
                {
                    var n=hub.Normal(i);
                    float gap=offset-Vector2.Dot(delta,n);
                    if (Mathf.Abs(gap)>=best || gap< -1.5f ||
                        Mathf.Abs(Vector2.Dot(delta,Vector2.Perpendicular(n)))>offset+1) continue;
                    best=Mathf.Abs(gap);
                    fit=at+n*gap;
                    face=n;
                }
            }
            foreach (var hub in Map.TrenchHubs)
                if (hub.Plan.Type==Works.Outpost && hub.Side==Viewer && hub.Active && NearPost(hub.Center)) Post(hub);
            foreach (var job in Own.Works)
                if (job.Type==Works.Outpost && job.Side==Viewer && NearPost(job.Start))
                    Post(new TrenchHub(job.Plan,job.Start,job.Yaw,job.Side));
            if (face!=Vector2.zero) { normal=face; return fit; }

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

        // Straighten the live run only. Earlier pins and deliberate freehand bends stay put.
        internal bool FitDefence(Works type,List<Vector2> path,int pinned)
        {
            int start=Mathf.Max(0,pinned-1);
            if (start+1>=path.Count) return false;
            var a=path[start];
            var b=path[^1];
            var from=DefencePoint(type,a,b,out var normal);
            // A wall can finish under a chained start between two clicks.
            if (pinned>1 || pinned==1 && (normal!=Vector2.zero || Map.Routes.Buildable(a))) from=a;
            var to=DefencePoint(type,b,a,out var other);
            var origin=a;
            // A drag resumed at the same cursor starts on its previous snap.
            // Measure the stroke against the raw press so the offset isn't a bend.
            if (pinned>0 && path.Count>pinned+1 && (path[pinned]-a).sqrMagnitude<12 &&
                (DefencePoint(type,path[pinned],b,out _)-a).sqrMagnitude<.04f)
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

        // Index the line as excavation advances. Adjacent cells join
        // bends and branches, but never jump across a bank to a parallel trench.
        const int SamplesPerMetre=TrenchWalk.SamplesPerMetre;
        readonly Dictionary<Vector2Int,Vector2> trenchLine=new();
        readonly TrenchWalk trenchPaths=new();
        readonly TrenchWalk.PostSearch postSearch=new();
        readonly List<Vector2> reservedLine=new();
        readonly TrenchWalk postWalk=new();
        (Vector2Int start,(int,int,int) terrain) postOptionsAt;
        readonly List<Vector2> postOptions=new();
        int indexedCuts;

        // Cuts that touch share a run, so a watch can span squads on one line.
        readonly Dictionary<Vector2Int,int> lineRun=new();
        readonly List<int> runs=new();

        int Run(int node)
        {
            while (runs[node]!=node) node=runs[node]=runs[runs[node]];
            return node;
        }

        void IndexCuts(int limit)
        {
            for (;indexedCuts<Map.Cuts.Count && limit>0;limit--)
            {
                var (a,b,_)=Map.Cuts[indexedCuts++];
                int run=runs.Count;
                runs.Add(run);
                // Two samples per cell avoid holes at half-cell rounding ties.
                int count=Mathf.Max(1,Mathf.CeilToInt((b-a).magnitude*SamplesPerMetre*2));
                var last=new Vector2Int(int.MinValue,0);
                for (int i=0;i<=count;i++)
                {
                    var p=Vector2.Lerp(a,b,i/(float)count);
                    var key=Vector2Int.RoundToInt(p*SamplesPerMetre);
                    // Keep the closest survey sample, independent of which
                    // end was dug first. Half-cell ties otherwise skew spacing.
                    var center=(Vector2)key/SamplesPerMetre;
                    if (!trenchLine.TryGetValue(key,out var prior) ||
                        (p-center).sqrMagnitude<(prior-center).sqrMagnitude) trenchLine[key]=p;
                    if (key==last) continue;
                    last=key;
                    // This cut stays the root until the next cut is indexed.
                    for (int y=-1;y<=1;y++)
                    for (int x=-1;x<=1;x++)
                        if (lineRun.TryGetValue(key+new Vector2Int(x,y),out int other) && other!=run)
                            runs[Run(other)]=run;
                    lineRun[key]=run;
                }
            }
        }

        // The floor is wider than the indexed centre line.
        int RunAt(Vector2 at)
        {
            var center=Vector2Int.RoundToInt(at*SamplesPerMetre);
            int found=-1;
            float best=float.PositiveInfinity;
            for (int y=-3;y<=3;y++)
            for (int x=-3;x<=3;x++)
            {
                var key=center+new Vector2Int(x,y);
                if (!lineRun.TryGetValue(key,out int run)) continue;
                float d=(trenchLine[key]-at).sqrMagnitude;
                if (d>=best) continue;
                best=d;
                found=run;
            }
            return found;
        }

        // Stagger open-ground reviews. Trench reliefs need their bearings
        // as soon as they come up, including guards on separate nearby runs.
        void KeepFieldWatch()
        {
            const int interval=16;
            for (int i=Ticks%interval;i<people.Count;i+=interval)
            {
                var p=people[i];
                if (!p.InTrench && p.QuietGuard(Ticks)) AssignWatch(p);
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

            var away=(p.Position-Home(Map.Layout,team.Side)).normalized;
            bool marching=p.OnMarch;
            bool advance=marching && team.Heading!=Vector2.zero && Vector2.Dot(team.Heading,away)>=0;
            var front=advance ? team.Heading : (away+.6f*(Map.Front(team.Side)-p.Position).normalized).normalized;
            var across=Vector2.Perpendicular(front);
            float wing=Vector2.Dot(p.Position-team.Position,across);
            bool rear=team.RearWatch==p && team.People.Length>=4;
            var compass=Person.Compass;
            int half=compass.Length/2;
            System.Span<float> scores=stackalloc float[compass.Length];
            scores.Clear();
            // Leaders choose first across squads, then their wings. Dependencies
            // only go one way so two neighbours never chase each other's changes.
            const float reach=32;
            int friendly=SideBit(team.Side);
            var (first,stop,width)=SectorRows(p.Position,reach);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var q=(occupants[cell]&friendly)!=0 ? sectors[cell] : null;q!=null;q=q.NextInSector)
            {
                if (q==p || q.Team.Side!=team.Side) continue;
                if (q.Team.ArrivalOrder!=q.LastOrder && (q.Slot>p.Slot || q.Slot==p.Slot && q.Key>p.Key)) continue;
                var outlook=q.Outlook;
                if (outlook==Vector2.zero) continue;
                var offset=p.Position-q.Position;
                float gap=offset.sqrMagnitude;
                if (gap>reach*reach || !q.QuietGuard(Ticks)) continue;
                if (q.Team!=team)
                {
                    if (q.Team.Id<team.Id) rear=false;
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
        const int WatchInterval=4, CutsPerWatch=48, SurveysPerWatch=4;
        readonly List<Person> watchRoll=new(64);

        void KeepTrenchWatch()
        {
            watchRoll.Clear();
            int surveys=-1;
            foreach (var team in Map.Residents)
            foreach (var p in team.People)
            {
                if (!p.InTrench || team.Party>=0 || !p.Mobile)
                {
                    p.LeaveTrench(Ticks);
                    continue;
                }
                if (surveys<0)
                {
                    IndexCuts(CutsPerWatch);
                    surveys=indexedCuts<Map.Cuts.Count ? 0 : SurveysPerWatch;
                }
                // Spread the first look around over a few steps.
                if (surveys>0 && !p.Surveyed(Map))
                {
                    --surveys;
                    p.Survey(Map,RunAt(p.Position));
                }
                if (p.TrenchRun<0)
                {
                    p.SetVigil(Vigil.Resting,Ticks);
                    continue;
                }
                p.WatchSection=Run(p.TrenchRun)*4+(MatchRules.IndexOf(team.Side)^1);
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
            Person source=null;
            int until=Ticks;
            for (int i=from;i<to;i++)
            {
                var p=watchRoll[i];
                p.Watched=false;
                int roused=p.RousedUntil(Ticks);
                if (roused<=until) continue;
                until=roused;
                source=p;
            }
            int uncovered=to-from;
            for (int i=from;i<to;i++)
            {
                var p=watchRoll[i];
                if (p.Heed(source,until,Ticks)) p.SetVigil(Vigil.Alert,Ticks);
                else if (p.Vigil!=Vigil.Watching || !p.CanWatch(Ticks)) p.SetVigil(Vigil.Resting,Ticks);
                // Anyone roused or still on their shift looks after those nearby.
                if (uncovered>0 && (p.Vigil==Vigil.Alert || p.Vigil==Vigil.Watching && !p.ShiftOver(Ticks)))
                    uncovered-=Cover(from,to,p);
            }
            // Open ground needs more eyes. Enclosed stretches share one. A
            // finished shift carries on only when nobody else can take it.
            while (uncovered>0)
            {
                Person next=null;
                float best=float.NegativeInfinity;
                for (int i=from;i<to;i++)
                {
                    var p=watchRoll[i];
                    if (p.Watched || p.Vigil==Vigil.Alert || !p.CanWatch(Ticks)) continue;
                    float score=p.WatchScore(Ticks);
                    if (score<=best) continue;
                    best=score;
                    next=p;
                }
                if (next==null) break;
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

        bool NearestPost(Vector2 at,out Vector2Int start,List<Group> selection=null,Vector2Int rejected=default)
        {
            var center=Vector2Int.RoundToInt(at*SamplesPerMetre);
            start=center;
            int run=selection==null ? -1 : Run(lineRun[rejected]);
            const int reach=2, radius=reach*SamplesPerMetre;
            float best=float.PositiveInfinity;
            for (int y=-radius;y<=radius;y++)
            for (int x=-radius;x<=radius;x++)
            {
                var key=center+new Vector2Int(x,y);
                if (!trenchLine.TryGetValue(key,out var p)) continue;
                float d=(p-at).sqrMagnitude;
                if (d>=reach*reach || d>=best ||
                    run>=0 && (key==rejected || Run(lineRun[key])!=run || !Map.Routes.Free(p,Travel.Foot) ||
                    !CanReachPosts(selection,p))) continue;
                start=key;
                best=d;
            }
            return best<float.PositiveInfinity;
        }

        const float CloseGapSquared=1.15f*1.15f;

        // Only reports and the company's own pending orders are known here.
        // Reuse this preview for the order so each ring means one real place.
        internal int PlanOccupation(List<Group> selection,Vector2 at,List<Vector2> places)
        {
            places.Clear();
            if (Map.CutWeight(at)<=.13f) return 0;
            int needed=InfantryCount(selection);
            if (needed==0) return 0;

            IndexCuts(int.MaxValue);
            if (!NearestPost(at,out var start)) return 0;
            // A footprint can cover the nearest sample. Stay on the clicked
            // line when looking for a usable place beside it.
            if (!Map.Routes.Free(trenchLine[start],Travel.Foot) || !CanReachPosts(selection,trenchLine[start]))
            {
                var rejected=start;
                if (!NearestPost(at,out start,selection,rejected)) return needed;
            }
            ReservePosts(selection);

            int occupied=reservedLine.Count;
            // Keep only the terrain walk. Reservations can change even within one tick.
            var survey=(start,Map.RefugeTerrain);
            if (!postOptionsAt.Equals(survey))
            {
                postOptionsAt=survey;
                postOptions.Clear();
                postWalk.Begin(trenchLine[start]);
            }
            int next=0;
            while (places.Count<needed)
            {
                if (next==postOptions.Count)
                {
                    if (!postWalk.Next(Map,out var key,out var floor)) break;
                    if (!trenchLine.TryGetValue(key,out var point) || !TrenchWalk.Open(Map,floor,point)) continue;
                    postOptions.Add(point);
                }
                var candidate=postOptions[next++];
                if (ClaimPost(candidate,Battlefield.SlotGapSquared)) places.Add(candidate);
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

        bool CanTakePosts(Group g) => Orderable(g) && g.Stats.Human;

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

        int InfantryCount(List<Group> selection)
        {
            int total=0;
            foreach (var g in selection)
                if (CanTakePosts(g)) total+=g.Present;
            return total;
        }

        // On a short run, keep the closest post under each occupant before admitting newcomers.
        static int KeepPost(IReadOnlyList<Vector2> places,System.Span<int> keep,Vector2 at,int owner)
        {
            int best=-1;
            float distance=CloseGapSquared;
            for (int i=0;i<places.Count;i++)
            {
                if (keep[i]!=0) continue;
                float gap=(places[i]-at).sqrMagnitude;
                if (gap>=distance) continue;
                best=i;
                distance=gap;
            }
            if (best>=0) keep[best]=owner;
            return best;
        }

        internal bool OccupyTrench(List<Group> selection,List<Vector2> places,bool run,Vector2 arrival=default)
        {
            int needed=InfantryCount(selection);
            if (places.Count==0 || places.Count>needed || !CanReachPosts(selection,places[0])) return false;
            // Another order or new construction can invalidate a preview
            // before it arrives. Reject the whole selection before sending.
            ReservePosts(selection);
            foreach (var post in places)
                if (!ClaimPost(post,CloseGapSquared) || !trenchPaths.Plan(Map,post,places[0],null,posts:postSearch)) return false;
            int free=places.Count;
            int[] keep=null;
            if (free<needed && selection.Count>1)
            {
                keep=new int[places.Count];
                for (int i=0;i<selection.Count;i++)
                {
                    var g=selection[i];
                    if (!CanTakePosts(g)) continue;
                    foreach (ref readonly var p in g.Reports)
                        if (p.CanReport && p.InTrench && KeepPost(places,keep,p.Position,i+1)>=0) --free;
                }
            }
            int index=0;
            for (int i=0;i<selection.Count;i++)
            {
                var g=selection[i];
                if (!CanTakePosts(g)) continue;
                int held=0;
                if (keep!=null)
                    foreach (int owner in keep) if (owner==i+1) ++held;
                int count=Mathf.Min(g.Present,held+free);
                var posts=count>0 ? new Vector2[count] : System.Array.Empty<Vector2>();
                int next=0;
                if (held>0)
                    for (int j=0;j<keep.Length;j++) if (keep[j]==i+1) posts[next++]=places[j];
                while (next<count)
                {
                    while (keep!=null && keep[index]!=0) ++index;
                    posts[next++]=places[index++];
                    --free;
                }
                Transmit(Team(g),Intent.Move,count>0 ? posts[0] : places[0],"Occupy trench",
                    run:run,arrival:arrival.normalized,posts:posts);
            }
            Debug.Assert(free==0);
            return true;
        }

        // Choose at local delivery so earlier walkers already claim their destinations.
        // Keep the current position if the only alternatives are open ground or another cut.
        Vector2 TrenchCover(Person member,Vector2 post)
        {
            if (!member.Mobile) return member.Position;
            var best=member.Position;
            // Match the local refuge search, excluding occupied floors and the steep banks.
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

        internal bool PortOpen(Vector2 q) => Map.Size.Inside(q,1) && Map.Routes.Buildable(q) && !DeliveryLane(q,0);

        bool ApproachOpen(Vector2 port,Vector2 sill) =>
            TrenchHub.ClearApproach(Map,port,sill) &&
            !DeliveryLane((port+sill)*.5f,0);

        internal bool PortOpen(TrenchHub hub,int face)
        {
            if ((uint)face>=hub.Faces) return false;
            return PortOpen(hub,face,hub.Port(face));
        }

        bool PortOpen(TrenchHub hub,int face,Vector2 port) =>
            PortOpen(port) && (!hub.Plan.Garrison || ApproachOpen(port,hub.Approach(face)));

        // A cardinal outpost socket and the gun's rear socket share a single landing.
        void PairGun(TrenchHub gun,TrenchHub post)
        {
            if (!gun.Gun || !gun.Active || gun.Entrance is not { LinkedEntrance:false } ||
                post.Plan.Type is not (Works.Outpost or Works.ForwardBase) || post.Side!=gun.Side || !post.Active) return;
            var rear=gun.Port(0);
            for (int i=0;i<post.Faces;i++)
            {
                var port=post.Port(i);
                if ((port-rear).sqrMagnitude>.01f || !PortOpen(post,i,port) || !PortOpen(gun,0,rear)) continue;
                // The FOB already has a surface yard. Keep its foundation and delivery lane intact.
                if (post.Plan.Type==Works.Outpost) post.JoinPost(Map,port,port);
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
            bool Distant(Blueprint plan,Vector2 center)
            {
                float reach=plan.Radius+6;
                return (center-p).sqrMagnitude>reach*reach;
            }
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
            out TrenchEnd from,out TrenchEnd to) =>
            PreviewAccess(Own,type,at,yaw,route,out from,out to);

        int PreviewAccess(Force owner,Works type,Vector2 at,float yaw,List<Vector2> route,
            out TrenchEnd from,out TrenchEnd to)
        {
            from=to=default;
            route.Clear();
            var plan=Blueprint.Of(type);
            if (type is not (Works.Outpost or Works.ForwardBase) ||
                owner.Supplies<plan.Cost) return 0;
            var draft=new TrenchHub(plan,at,yaw,owner.Side);
            float reach=AccessLimit+plan.Radius+TrenchHub.Apron;
            var cut=NearestTrench(owner,at,reach,out _);
            Vector2? site=null;
            float best=reach+8;
            void Consider(Works kind,Vector2 point,float radius)
            {
                if (kind is not (Works.ForwardBase or Works.Outpost)) return;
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
            int length=PreviewAccess(owner,type,at,yaw,staffAccess,out _,out _);
            var result=Commission(owner,type,at,null,yaw);
            if (result.Success && length>0) AddAccess(owner,staffAccess);
            return result;
        }

        internal string PlaceConnected(Works type,Vector2 at,float yaw,IList<Group> builders,bool queue,
            List<Vector2> preview,out bool linked,int side=1)
        {
            string error=Commission(type,at,null,yaw,builders,queue,side);
            linked=error==null && preview.Count>=2 && type is (Works.Outpost or Works.ForwardBase) &&
                AddAccess(Of(side),preview);
            return error;
        }

        // Recheck the previewed spur against the new foundation.
        bool AddAccess(Force owner,List<Vector2> preview)
        {
            var site=owner.Works[owner.Works.Count-1];
            var at=site.Start;
            var yaw=site.Yaw;
            // Reuse the previewed landing, not the roof centre. Turning a
            // diagonal centre-to-centre line into a centre-to-port line can
            // otherwise select the adjacent face on release.
            var hub=new TrenchHub(site.Plan,at,yaw,owner.Side);
            bool matches=false;
            for (int face=0;face<4;face++) matches|=hub.Port(face)==preview[0];
            if (!matches) return false;
            var ends=Endpoints(preview[0],preview[preview.Count-1]);
            var job=new Assignment { Type=Works.Trench, Side=owner.Side };
            if (PlanLine(owner,Works.Trench,ends,out _,out var from,out var to,job.Path,shape:TrenchShape.Zigzag)!=null ||
                !from.Planned || !to.Attached || job.Path.Count!=preview.Count) return false;
            for (int i=0;i<preview.Count;i++) if (job.Path[i]!=preview[i]) return false;
            job.Measure();
            if (job.Length>AccessLimit) return false;
            site.Access=job;
            job.AccessFor=site;
            Book(owner,job);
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
            foreach (var post in owner.Sites)
            {
                if (post.Type!=Works.Outpost || post.Lost || post.Host==null || post.Host.Collapsed) continue;
                var hub=new TrenchHub(post.Plan,post.Position,post.Yaw,owner.Side,post,post.Host);
                for (int face=0;face<4;face++)
                    if (sill==hub.Sill(face) && port==hub.Port(face) && PortOpen(hub,face)) return post;
            }
            return null;
        }

        // Resolve geometry before pricing: having fewer supplies must never
        // change the physical path between preview and commission.
        internal string PlanLine(Force owner,Works type,List<Vector2> raw,out List<Vector2> route,
            out TrenchEnd from,out TrenchEnd to,List<Vector2> buffer=null,TrenchHub? draft=null,
            TrenchShape shape=TrenchShape.Drawn,Group sappers=null) =>
            CheckLine(owner,type,raw,out route,out from,out to,buffer,draft,shape,sappers).Error;

        OrderCheck CheckLine(Force owner,Works type,List<Vector2> raw,out List<Vector2> route,
            out TrenchEnd from,out TrenchEnd to,List<Vector2> buffer=null,TrenchHub? draft=null,
            TrenchShape shape=TrenchShape.Drawn,Group sappers=null)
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
                to=Join(owner,raw,true);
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
                bool adjustable=shape==TrenchShape.Zigzag && (from.Attached || to.Attached) && route.Count>2;
                if (error!=null && adjustable)
                {
                    // Snapping shifts the bends. Try their mirror before flattening the branch.
                    Zigzag(centerline,route,mirror:true);
                    error=PathError(owner,type,route,link,draft);
                }
                if (error!=null && adjustable)
                {
                    if (PathError(owner,type,centerline,link,draft)==null)
                    {
                        route.Clear();
                        route.AddRange(centerline);
                        error=null;
                    }
                    else if (link && raw.Count==2 && Bypass(owner,centerline[0],centerline[1],route,draft)) error=null;
                }
                if (reverse) route.Reverse();
                if (error!=null && reverse)
                    error=PathError(owner,type,route,link,draft);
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
            if (sappers!=null)
            {
                if (sappers.Side!=owner.Side || !CanSap(sappers) || !from.Attached || from.Planned)
                    return new OrderCheck("Start on your occupied trench or outpost ring");
                // A bare ring has no cut to its outer port. Pay for that approach and dig it first.
                if (Map.CutWeight(from.Point)<Battlefield.TrenchFloor && RingSpur(owner,from.Sill,from.Point)!=null)
                {
                    error=SegmentError(owner,type,from.Sill,from.Point,Vector2.Distance(from.Sill,from.Point),draft,out _);
                    if (error!=null) return new OrderCheck(error);
                    route.Insert(0,from.Sill);
                    from=new TrenchEnd(from.Sill,from.Name);
                    if (Assignment.PathLength(route)>LineLimit) return new OrderCheck(LineTooLong);
                }
                if (!SapHand(Team(sappers),route[0],out _,out _))
                    return new OrderCheck("No covered route to the start");
            }
            int price=plan.Cost==0 ? 0 : Price(type,type==Works.Trench ? Assignment.PathLength(route) : rawLength);
            return OrderCheck.Cost(owner,price);
        }
    }
}
