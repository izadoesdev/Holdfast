using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Some of the pieces of floor in a house, one bit each.
    internal readonly struct FloorSet
    {
        internal const int Most=128;
        readonly ulong low, high;

        FloorSet(ulong low,ulong high) => (this.low,this.high)=(low,high);
        internal static FloorSet All => new(ulong.MaxValue,ulong.MaxValue);
        internal static FloorSet One(int at) => at<64 ? new(1ul<<at,0) : new(0,1ul<<at-64);
        // The pieces before this one.
        internal static FloorSet Under(int end) => end>=Most ? All : end>=64 ? new(ulong.MaxValue,(1ul<<end-64)-1) : new((1ul<<end)-1,0);

        internal bool this[int at] => ((at<64 ? low>>at : high>>at-64)&1)!=0;
        internal bool Any => (low|high)!=0;
        internal int Count => Structure.Count(low)+Structure.Count(high);
        internal int First => low!=0 ? Structure.First(low) : 64+Structure.First(high);
        FloorSet Rest => low!=0 ? new(low&low-1,high) : new(0,high&high-1);

        public static FloorSet operator &(FloorSet a,FloorSet b) => new(a.low&b.low,a.high&b.high);
        public static FloorSet operator |(FloorSet a,FloorSet b) => new(a.low|b.low,a.high|b.high);
        public static FloorSet operator ~(FloorSet a) => new(~a.low,~a.high);

        internal void Hash(ref Skirmish.LanHash h)
        {
            h.Add((int)low); h.Add((int)(low>>32)); h.Add((int)high); h.Add((int)(high>>32));
        }

        // From the lowest up.
        public Walk GetEnumerator() => new(this);
        internal struct Walk
        {
            FloorSet left;
            internal Walk(FloorSet all) => (left,Current)=(all,-1);
            public int Current { get; private set; }
            public bool MoveNext()
            {
                if (!left.Any) return false;
                Current=left.First;
                left=left.Rest;
                return true;
            }
        }
    }

    // The fight for the stairs down from a roof, as one side sees it.
    internal enum RoofState : byte { None, Underway, Won, Lost }

    // Walking inside a house. Everybody takes the shortest way through one net of halls and stairs, so two people share
    // at most one stretch of it. Whoever gets there first goes first. The other keeps clear of him and of where he steps
    // next.
    public sealed partial class Structure
    {
        // Two stops that are on no floor, below the doorway at 0: the step outside the door, and the open ground at the
        // rear wall of a bunker that has no passage dug to it.
        internal const int Street=-1, Brink=-2;
        // And from here down the foot of each way up into the rubble of a fallen house.
        const int Foot=-3;
        internal int StepOutside(int post) => entrances!=null && post>=0 ? Foot-post : Street;

        // Every stop once, as x, height of the floor and world y. Then the way to each post as the numbers of its stops.
        Vector3[] stops { get { Connect(); return stopped; } set => stopped=value; }
        Vector3[] stopped;
        int[][] marks { get { Connect(); return marked; } set => marked=value; }
        int[][] marked;
        // The stops next to each one and how far it is from there.
        List<(int to,float far)>[] links;
        // For each stop somebody has asked for: the next stop on the way to it from every other, and how far it still is.
        (int[] next,float[] far)[] courses { get { Connect(); return coursed; } set => coursed=value; }
        (int[] next,float[] far)[] coursed;

        // The floors in pieces a stride apart, each with the stop where somebody would stand in it. Behind cover comes
        // first, then the corners beside the door, then whatever else is out of the way of the others. Then the pieces next
        // to each one, those in plain view from it, and which of them are on which storey.
        int[] piece { get { Connect(); return pieces; } set => pieces=value; }
        int[] spots { get { Connect(); return middles; } set => middles=value; }
        int[] pieces, middles;
        int sheltered { get { Connect(); return covered; } set => covered=value; }
        int covered, corners, aside;
        FloorSet[] beside, overlooked, searched;
        FloorSet[] storeys { get { Connect(); return floored??=new FloorSet[Levels+1]; } set => floored=value; }
        FloorSet[] floored;

        // Halls that no post needs are a way round. Nobody goes through one to save a few steps.
        const float Detour=2;
        // A stop this close to a way or to another stop is on it.
        const float Joint=.05f;

        internal int Stops => stops.Length;
        // Room for the longest walk there can be in here: past every stop once, and the two outside.
        internal int LongestCourse => Stops+3;

        // A helicopter puts people down on a flat roof with two ropes, one on either side of the hatch. Each ends where the
        // way from the hatch turns off to the parapet. The beams hang above the middle, the nose points to the back wall
        // or away from it.
        internal const float RopeSpan=1.77f, RopeLine=-.8f; // Stops on the roof walkways, independent of the carrier.
        internal (Vector2 middle,Vector2 nose) RopeDrop =>
            (ToWorld(City?.Drop ?? new Vector2(0,RopeLine)),(ToWorld(Vector2.up)-Center).normalized);

        // Everybody comes down on the side his place is on, so that no two files meet at the hatch. Whoever goes on down the
        // stairs takes either rope.
        internal bool RopeSuits(int post,Vector2 foot) => !IsRoof(post) || (ToLocal(Cover(post)).x>ToLocal(RopeDrop.middle).x)==(ToLocal(foot).x>ToLocal(RopeDrop.middle).x);

        // Nobody stands where the rope ends.
        internal bool DeckClear(Vector2 foot)
        {
            for (int i=0;i<Places;i++)
                if (Occupant(i) is { OnDeck:true, Mobile:true } p && (p.Position-foot).sqrMagnitude<Person.Gap*Person.Gap) return false;
            return true;
        }

        // The pieces of the deck where the two ropes end.
        FloorSet Landing
        {
            get
            {
                var (middle,nose)=RopeDrop;
                var across=Vector2.Perpendicular(nose)*RopeSpan;
                return FloorSet.One(piece[DeckStop(middle-across)])|FloorSet.One(piece[DeckStop(middle+across)]);
            }
        }

        // How many more of them have room up there now. None while somebody else can still fight on it.
        internal int DeckRoom(int side)
        {
            if (!RoofOpen(side)) return 0;
            int room=storeys[Levels].Count;
            for (int i=0;i<Places;i++)
                if (Occupant(i) is { Mobile:true, OnDeck:true } p)
                    if (!p.Team.Hostile(side)) --room;
                    else return 0;
            return Mathf.Max(0,room);
        }

        // How it stands with those who came in over the roof. The end of it is known as long as the fight stays in view.
        internal RoofState RoofFight(int side) => Raid is not { Above:true } raid || raid.Alliance!=Alliance(side) ? RoofState.None :
            raid.Broken || raid.Decided>0 && raid.Inside==0 ? RoofState.Lost : raid.Decided>0 ? RoofState.Won : RoofState.Underway;

        // Where the stairs come out on the deck. Below zero there are none.
        internal int WayUp => flights[Levels-1].head!=flights[Levels-1].foot ? flights[Levels-1].head : -1;

        internal bool LeavesByRoof(Person p) => Contested && Raid.Above && RoofAccess && p.At>=0 && Raid.Men.Contains(p) &&
            Far(WayUp,p.At)<Far(0,p.At);

        // The place at the parapet for a rope: with open ground below it, on the side with the fewest windows.
        internal int RopePost(Person p)
        {
            for (ulong tried=0;;)
            {
                int best=-1;
                float lowest=float.MaxValue;
                for (int i=0;i<posts.Length;i++)
                {
                    if (!IsRoof(i) || (tried>>i&1)!=0) continue;
                    int windows=0;
                    for (int k=0;k<posts.Length;k++) if (!IsRoof(k) && HasPort(k) && Vector2.Dot(Facing(k),Facing(i))>.7f) ++windows;
                    float cost=2*windows+Far(Mark(i),Mathf.Max(0,p.At));
                    if (cost>=lowest) continue;
                    lowest=cost;
                    best=i;
                }
                if (best<0 || Rope(best)!=null) return best;
                tried|=1ul<<best;
            }
        }

        internal (Vector2 foot,Vector2 goal)? RopeAt(int stop)
        {
            for (int i=0;i<posts.Length;i++) if (IsRoof(i) && Mark(i)==stop) return Rope(i);
            return null;
        }

        // The door is fought for: those of that side inside cannot walk out of it.
        internal bool Besieged(int side) => Contested && Raid.Alliance!=Alliance(side);
        // Out in the street the door opens on, where going round from the back would lead them into the storm.
        internal bool OutFront(Vector2 at) => ToLocal(at).y<Entry.y;
        // Until one of the attackers is in, they can still get out at the back. Where Leave then takes them: well clear of
        // the house, so that whoever comes round it does not find them against its wall.
        internal Vector2? BackWay(int side)
        {
            const float clear=20;
            if (!Besieged(side) || Raid.Inside>0 || BackWindow(0,out var way)<0) return null;
            var beyond=way.goal+(ToWorld(Vector2.up)-Center)*clear;
            return SightMap.Routes.NearestReachable(way.foot,beyond,Travel.Foot,out var far,8) ? far : way.goal;
        }

        // A window of the ground floor in the back wall that a man can get over: the nearest on foot from that stop. Below
        // zero there is none.
        internal int BackWindow(int stop,out (Vector2 foot,Vector2 goal) way)
        {
            var back=ToWorld(Vector2.up)-Center;
            int best=-1;
            float least=float.MaxValue;
            way=default;
            for (int i=0;i<posts.Length;i++)
            {
                if (Bunker || Storey(i)!=0 || !HasSill(i) || Fortification>=Fortified || !Available(i) || Vector2.Dot(Facing(i),back)<.5f) continue;
                float far=Far(Mark(i),stop);
                if (far>=least || Rope(i) is not { } over || !SightMap.Routes.Reachable(over.foot,Door,Travel.Foot)) continue;
                least=far;
                best=i;
                way=over;
            }
            return best;
        }

        // The sill, as a wall to vault. Its number is that of no wall on the map.
        internal int SillId(int post) => -2-Id*64-post;
        internal Routes.WallSpan SillWall(int post)
        {
            const float depth=.3f;
            var along=Vector2.Perpendicular(Facing(post))*PortHalfWidth(post);
            return new(SillId(post),Port(post)-along,Port(post)+along,Floor+SillHeight(post),depth,CoverMaterial.Stone,false);
        }

        // Where it reaches the ground, and where he goes from there. The same for whoever climbs out of a window.
        (Vector2 foot,Vector2 goal)? Rope(int post)
        {
            const float clear=.6f, verge=2, away=6, knee=.5f;
            var side=Facing(post);
            var wall=Post(post);
            while (Contains(wall,clear)) wall+=side*.1f;
            // Nobody walks close along a wall. On the way down he pushes himself off it, to where he can go on from.
            var foot=wall;
            while (!SightMap.Routes.Free(foot,Travel.Foot)) if (((foot+=side*.1f)-wall).sqrMagnitude>verge*verge) return null;
            return SightMap.ClearWalls(wall.World(SightMap.CollisionFloor(wall)+knee),foot.World(SightMap.CollisionFloor(foot)+knee)) &&
                SightMap.Routes.NearestReachable(foot,foot+side*away,Travel.Foot,out var goal,4) ? (foot,goal) : null;
        }

        // The stop of the deck next to where he came down.
        internal int DeckStop(Vector2 at)
        {
            int best=-1;
            for (int i=0;i<stops.Length;i++)
                if (stops[i].y==RoofLevel && (best<0 || (stops[i].Ground()-at).sqrMagnitude<(stops[best].Ground()-at).sqrMagnitude)) best=i;
            return best;
        }

        // Where a way runs on past a stop of another it gets that stop too. Two people can then tell from their stops
        // alone where their ways meet and part.
        internal void JoinWays()
        {
            var halls=new List<Vector3[]>(this.halls);
            bool rooms=CanAdapt;
            var nooks=rooms ? Nooks(halls) : null;
            var files=rooms ? Files() : null;
            if (rooms) foreach (var stop in files) halls.Add(new[]{ stop });
            var all=new List<Vector3>(64);
            var index=new Dictionary<Vector3,int>(64);
            var legs=new Dictionary<(int,int),int[]>(64);
            foreach (var way in ways) Collect(way);
            foreach (var hall in halls) Collect(hall);
            stops=all.ToArray();
            courses=new (int[],float[])[stops.Length];
            links=new List<(int,float)>[stops.Length];
            for (int i=0;i<links.Length;i++) links[i]=new(4);
            var between=new List<(float at,int mark)>(8);
            marks=Array.ConvertAll(ways,way=>Join(way,1));
            foreach (var hall in halls) Join(hall,Detour);
            if (rooms) Divide(nooks,files);
            SightChanged();

            void Collect(Vector3[] way)
            {
                foreach (var stop in way) if (index.TryAdd(stop+Vector3.zero,all.Count)) all.Add(stop); // The sum turns -0 into 0.
            }
            int Index(Vector3 stop) => index[stop+Vector3.zero];

            int[] Join(Vector3[] way,float weight)
            {
                var path=new List<int>(24) { Index(way[0]) };
                for (int k=1;k<way.Length;k++)
                {
                    var leg=way[k]-way[k-1];
                    float length=leg.magnitude;
                    if (length<.01f) continue;
                    // Most ways begin alike.
                    var ends=(Index(way[k-1]),Index(way[k]));
                    if (legs.TryGetValue(ends,out var known))
                    {
                        path.AddRange(known);
                        continue;
                    }
                    int first=path.Count;
                    leg/=length;
                    between.Clear();
                    for (int i=0;i<stops.Length;i++)
                    {
                        float at=Vector3.Dot(stops[i]-way[k-1],leg);
                        if (at>Joint && at<length-Joint && (way[k-1]+leg*at-stops[i]).sqrMagnitude<Joint*Joint) between.Add((at,i));
                    }
                    between.Sort((a,b)=>a.at!=b.at ? a.at.CompareTo(b.at) : a.mark.CompareTo(b.mark));
                    foreach (var stop in between) path.Add(stop.mark);
                    path.Add(ends.Item2);
                    legs[ends]=path.GetRange(first,path.Count-first).ToArray();
                }
                for (int k=1;k<path.Count;k++)
                {
                    int a=path[k-1], b=path[k];
                    if (links[a].Exists(l=>l.to==b)) continue;
                    links[a].Add((b,Between(stops[b],stops[a])*weight));
                    links[b].Add((a,Between(stops[a],stops[b])*weight));
                }
                return path.ToArray();
            }
        }

        // Where to fight from besides the windows: on both sides of the door, upstairs in the same two places by the front
        // wall, and behind whatever stops a bullet, facing the way in. Each gets a way of its own off the nearest hall.
        List<(Vector3 at,bool covered)> Nooks(List<Vector3[]> halls)
        {
            const float wall=.55f, jamb=.45f, behind=.31f, kneeling=.7f;
            var found=new List<(Vector3,bool)>(8);
            var boxes=Furniture;
            var tried=new HashSet<(Vector3,Vector3,float)>();
            for (int i=0;i<boxes.Length;i+=6)
            {
                if (boxes[i+4]-boxes[i+1]<kneeling) continue;
                float lift=Pitch*Mathf.Clamp(Mathf.FloorToInt((boxes[i+1]-Floor+.1f)/Pitch),0,Levels-1);
                var half=new Vector2(boxes[i+3]-boxes[i],boxes[i+5]-boxes[i+2])*.5f;
                var middle=new Vector2(boxes[i],boxes[i+2])+half;
                var line=middle-(lift==0 ? ToLocal(Doorway) : City?.Head ?? StairHead);
                Add(middle+(half.x*Mathf.Abs(line.y)<half.y*Mathf.Abs(line.x) ?
                    new Vector2(Mathf.Sign(line.x)*(half.x+behind),0) : new Vector2(0,Mathf.Sign(line.y)*(half.y+behind))),lift,true);
            }
            for (int level=0;level<Levels;level++)
                for (int side=-1;side<=1;side+=2) Add(Entry+new Vector2(side*(DoorHalfWidth+jamb),wall),level*Pitch,false);
            return found;

            void Add(Vector2 local,float lift,bool covered)
            {
                var at=ToWorld(local);
                if (!Roomy(at,lift)) return;
                tried.Clear();
                float nearest=float.MaxValue;
                Vector2 off=default;
                foreach (var way in ways)
                {
                    float walked=0;
                    for (int k=1;k<way.Length;k++)
                    {
                        Vector2 a=way[k-1].Ground(), leg=way[k].Ground()-a;
                        float length=Vector3.Distance(way[k-1],way[k]);
                        if (length>.01f && way[k-1].y==lift && way[k].y==lift && tried.Add((way[k-1],way[k],walked)))
                        {
                            float t=Mathf.Clamp01(Vector2.Dot(at-a,leg)/leg.sqrMagnitude);
                            t=t*length<Joint ? 0 : (1-t)*length<Joint ? 1 : t;
                            var foot=a+leg*t;
                            float far=walked+length*t+(at-foot).magnitude;
                            if (far<nearest && Free(foot,at,lift)) { nearest=far; off=foot; }
                        }
                        walked+=length;
                    }
                }
                if (nearest==float.MaxValue) return;
                halls.Add(new[]{ Corner(off.World(lift)),at.World(lift) });
                found.Add((at.World(lift),covered));
            }

            bool Free(Vector2 from,Vector2 to,float lift)
            {
                int steps=Mathf.CeilToInt((to-from).magnitude/.2f);
                for (int i=1;i<steps;i++) if (!Roomy(Vector2.Lerp(from,to,(float)i/steps),lift)) return false;
                return true;
            }
        }
        static readonly Vector2 StairHead=new(-.26f,-.8f);

        // One behind the other on the way to the foot of each flight. From above nobody can look down on them there, and
        // the first of them can still throw something up past the edge of the floor.
        List<Vector3> Files()
        {
            const float hidden=2.5f, stride=.8f, length=5;
            var files=new List<Vector3>(8);
            var corners=new Dictionary<Vector3,Vector3>();
            foreach (var way in ways)
                for (int k=1;k<way.Length;k++)
                {
                    if (way[k].y<way[k-1].y+1) continue;
                    float next=hidden, walked=0;
                    for (int i=k-1;i>0 && way[i-1].y==way[i].y && next<length;i--)
                    {
                        float leg=Vector3.Distance(way[i],way[i-1]);
                        for (;next<walked+leg && next<length;next+=stride)
                        {
                            var on=Vector3.Lerp(way[i],way[i-1],(next-walked)/leg);
                            if (!corners.TryGetValue(on,out var at)) corners[on]=at=Corner(on);
                            if (!files.Exists(f=>(f-at).sqrMagnitude<Joint*Joint)) files.Add(at);
                        }
                        walked+=leg;
                    }
                }
            return files;
        }

        // Where a way already turns there is a stop. A second one right beside it would part ways that run together.
        Vector3 Corner(Vector3 at)
        {
            foreach (var way in ways)
                foreach (var stop in way) if ((stop-at).sqrMagnitude<Joint*Joint) return stop;
            return at;
        }

        void Divide(List<(Vector3 at,bool covered)> nooks,List<Vector3> files)
        {
            var order=new List<int>(stops.Length) { 0 };
            foreach (var nook in nooks) if (nook.covered) order.Add(Array.IndexOf(stops,nook.at));
            int covers=order.Count;
            foreach (var nook in nooks) if (!nook.covered && nook.at.y==0) order.Add(Array.IndexOf(stops,nook.at));
            int beside=order.Count;
            foreach (var nook in nooks) if (!nook.covered && nook.at.y>0) order.Add(Array.IndexOf(stops,nook.at));
            for (int post=0;post<posts.Length;post++) if (!geometry[post].Door) order.Add(Mark(post));
            int free=order.Count;
            flights=new (int,int)[Levels];
            for (int i=0;i<stops.Length && City==null;i++)
                foreach (var (to,_) in links[i])
                    if (stops[to].y>stops[i].y+Pitch*.5f) flights[LevelAt(stops[i].y)]=(i,to);
            // With a landing in between a flight takes several stops.
            if (City!=null)
                foreach (var way in marks)
                    for (int k=1,foot=0;k<way.Length;k++)
                    {
                        if (stops[way[k]].y>stops[way[k-1]].y && OnFloor(way[k-1])) foot=way[k-1];
                        if (stops[way[k]].y>stops[way[k-1]].y && OnFloor(way[k])) flights[LevelAt(stops[foot].y)]=(foot,way[k]);
                    }
            foreach (var (foot,head) in flights) if (foot!=head) { order.Add(foot); order.Add(head); }
            foreach (var stop in files) order.Add(Array.IndexOf(stops,stop));
            for (int i=0;i<stops.Length;i++) order.Add(i);
            var middles=new List<int>(FloorSet.Most);
            piece=new int[stops.Length];
            for (float stride=.75f;;stride*=1.2f)
            {
                middles.Clear();
                for (int k=0;k<order.Count;k++)
                {
                    var stop=stops[order[k]];
                    int at=middles.FindIndex(m=>(stops[m]-stop).sqrMagnitude<stride*stride && (stride>2*Radius || SameRoom(stops[m],stop)));
                    if (at<0)
                    {
                        at=middles.Count;
                        middles.Add(order[k]);
                        if (k<covers) sheltered=at+1;
                        if (k<beside) corners=at+1;
                        if (k<free) aside=at+1;
                    }
                    piece[order[k]]=at;
                    if (middles.Count>FloorSet.Most) break;
                }
                // Sight and danger are worked out between any two of them, so a big house has to do with wider ones. That
                // way the longest look at one costs no more than a frame can spare.
                if (middles.Count<=FloorSet.Most) break;
            }
            spots=middles.ToArray();
            this.beside=new FloorSet[spots.Length];
            overlooked=new FloorSet[spots.Length];
            searched=new FloorSet[spots.Length];
            storeys=new FloorSet[Levels+1];
            for (int i=0;i<spots.Length;i++) storeys[Mathf.Clamp(LevelAt(stops[spots[i]].y),0,Levels)]|=FloorSet.One(i);
            for (int i=0;i<stops.Length;i++)
                foreach (var (to,_) in links[i])
                    if (piece[to]!=piece[i]) this.beside[piece[i]]|=FloorSet.One(piece[to]);
        }
        // What somebody sees or takes in one room says nothing about the next one, nor about the other end of the stairs.
        bool SameRoom(Vector3 from,Vector3 to)
        {
            if (LevelAt(from.y)!=LevelAt(to.y)) return false;
            float waist=Floor+from.y+1;
            Vector2 start=ToLocal(from.Ground()), end=ToLocal(to.Ground());
            int steps=Mathf.CeilToInt((end-start).magnitude/.2f);
            for (int i=1;i<steps;i++)
            {
                var p=Vector2.Lerp(start,end,(float)i/steps);
                if (!Masonry.Clear(WallBlocks,p,waist,waist,.05f) || !Masonry.Clear(Shell.rooms,p,waist,waist,.05f)) return false;
            }
            return true;
        }
        bool OnFloor(int stop) => stops[stop].y==LevelAt(stops[stop].y)*Pitch;
        // The foot and the head of the stairs up from each floor.
        (int foot,int head)[] flights { get { Connect(); return climbs??=new (int,int)[Levels]; } set => climbs=value; }
        (int foot,int head)[] climbs;

        // How high above the boards the eyes of somebody kneeling are, and of somebody who has gone down.
        internal const float Kneeling=1.32f, Cowering=.82f;

        // The door, bags and boards, a hole in a wall, damage, furniture: whatever changes who can see whom in here or through
        // these walls says so here. What anybody remembers about it is looked at again.
        void SightChanged()
        {
            if (overlooked!=null)
            {
                Array.Clear(overlooked,0,overlooked.Length);
                Array.Clear(searched,0,searched.Length);
            }
            SightMap?.ShellChanged();
        }

        // The pieces of floor in plain view from one of them.
        FloorSet Overlooks(int at)
        {
            ref var seen=ref overlooked[at];
            if (seen.Any) return seen;
            seen=FloorSet.One(at);
            for (int i=0;i<spots.Length;i++)
                if (i!=at && (overlooked[i][at] || !overlooked[i].Any && !Hidden(at,i,Kneeling))) seen|=FloorSet.One(i);
            return seen;
        }

        // The same for somebody who is looking for them: behind a piece of cover a man can lie on the floor.
        FloorSet Searched(int at)
        {
            ref var seen=ref searched[at];
            if (seen.Any) return seen;
            seen=Overlooks(at);
            for (int i=1;i<sheltered;i++) if (i!=at && seen[i] && Hidden(at,i,Cowering)) seen&=~FloorSet.One(i);
            return seen;
        }

        bool Hidden(int from,int at,float height)
        {
            var floor=Vector3.up*(SightMap.SightBase(Center,this)+Floor);
            return ShotPath.Hides(SightMap,this,stops[spots[from]]+floor+Vector3.up*Kneeling,stops[spots[at]]+floor+Vector3.up*height);
        }

        internal bool Overlooks(int from,int to) => Overlooks(piece[from])[piece[to]];

        // A person still outside the door has not taken the indoor posture yet.
        internal bool InSight(Battlefield map,Person a,Person b)
        {
            var from=Eyes(a,false);
            var to=Eyes(b,true);
            return (map.Smoke.Count==0 || map.ClearSmoke(from,to)) && !ShotPath.Hides(map,this,from,to);

            Vector3 Eyes(Person p,bool target) => p.Position.World((p.Inside ? map.SightBase(p.Position,this)+p.FloorHeight :
                p.SightGround(map,p.Position))+p.EyeHeight(map,target:target));
        }

        // From how much of the ground floor somebody standing out there can be seen.
        int InView(Battlefield map,Vector2 at)
        {
            var body=at.World(map.SightBase(at,null)+Kneeling);
            int count=0;
            foreach (int i in storeys[0])
            {
                var spot=stops[spots[i]].Ground();
                if (!ShotPath.Hides(map,this,spot.World(map.SightBase(spot,this)+Floor+Kneeling),body)) ++count;
            }
            return count;
        }

        // Not worth a closer look: nothing next to the one overlooks anything next to the other.
        internal bool Secluded(Person a,Person b)
        {
            int from=piece[Mathf.Max(0,a.At)], to=piece[Mathf.Max(0,b.At)];
            return !(Overlooks(from)&(FloorSet.One(to)|beside[to])).Any && !(Overlooks(to)&(FloorSet.One(from)|beside[from])).Any;
        }

        // Everybody who has a place in here, then whoever is fighting for one.
        internal int Places => Holders.Length+(Raid?.Men.Count ?? 0);
        internal Person Occupant(int i) => i<Holders.Length ? Holders[i] :
            Raid.Men[i-Holders.Length] is var man && man.Building==this ? man : null;

        // Is anybody on their side on his way out?
        internal bool ComingOut(Section team)
        {
            for (int i=0;i<Places;i++) if (Occupant(i) is { Inside:true, Mobile:true, WantsOut:true } p && !p.Team.Hostile(team)) return true;
            return false;
        }

        // In metres on the flat, up or down the stairs.
        internal static float Between(Vector3 from,Vector3 to) => Laws.Stairs(to.y-from.y,(to-from).Ground().magnitude);

        // The shortest ways to a stop from all the others. Parts of a ruin can be cut off from each other.
        (int[] next,float[] far) Courses(int goal)
        {
            ref var found=ref courses[goal];
            if (found.next!=null) return found;
            var next=new int[stops.Length];
            var far=new float[stops.Length];
            var open=new List<int>(stops.Length);
            for (int i=0;i<stops.Length;i++) { far[i]=i==goal ? 0 : float.PositiveInfinity; open.Add(i); }
            while (open.Count>0)
            {
                int at=open[0];
                foreach (int i in open) if (far[i]<far[at]) at=i;
                open.Remove(at);
                foreach (var link in links[at])
                {
                    float way=far[at]+link.far;
                    if (way>=far[link.to]) continue;
                    far[link.to]=way;
                    next[link.to]=at;
                }
            }
            return found=(next,far);
        }

        internal int Next(int from,int goal) => Courses(goal).next[from];
        internal float Far(int from,int goal) => Courses(goal).far[from];

        internal int Mark(int post,int step) => marks[post][step];
        internal int Mark(int post) => marks[post][^1];
        internal int IndexOn(int post,int mark) => Array.IndexOf(marks[post],mark);
        internal Vector3 StopAt(int mark) => mark switch
        {
            Street=>Door.World(Sunk ? Surface(Door) : DoorLift),
            Brink=>Rear.World(Surface(Rear)),
            <=Foot=>entrances[Foot-mark].World(0),
            _=>stops[mark]
        };

        // A bunker's floor lies a metre down. Without a passage its crew keeps to the ground as far as the rear wall
        // and takes the whole step down under the lintel.
        internal bool Sunk => Floor<0 && !LinkedEntrance && SightMap!=null;
        internal float Surface(Vector2 at) => SightMap.Elevation(at)-Foundation-Floor;
        Vector2 Rear => ToWorld(new Vector2(0,-half.y));

        // A place on either side of the step, out of the way of those who are coming out.
        internal Vector2? Beside(Person p,Battlefield map)
        {
            Vector2? best=null;
            float nearest=float.MaxValue, depth=ToLocal(Door).y;
            for (int side=-1;side<=1;side+=2)
                for (int row=-1;row<=1;row++)
                {
                    var at=ToWorld(new Vector2(Entry.x+side*(DoorHalfWidth+.35f),depth+row*.6f));
                    float distance=(at-p.Position).sqrMagnitude;
                    if (distance>=nearest || !Person.OnStep((at-Door).sqrMagnitude) || !map.Size.Inside(at,1) || Contains(at,.3f) ||
                        !map.Routes.Free(at,Travel.Foot) || !map.Routes.OpenSegment(at,Door,Travel.Foot) || !map.RoomFor(p,at,reserved:true)) continue;
                    nearest=distance;
                    best=at;
                }
            return best;
        }

        // The fight for the door is between those who are at it. Comrades on their way in stay clear until it is decided.
        internal void KeepClear(Battlefield map,int tick)
        {
            if (!Contested) return;
            foreach (var p in Holders)
                if (p is { Inside:false, Mobile:true, Walking:true } && p.Goal==Door &&
                    (p.Position-Door).sqrMagnitude<FormUpReach*FormUpReach) p.KeepOff(map,tick);
        }

        // Whoever has no part in it doesn't walk through it on his way to somewhere else either.
        internal bool ThroughFight(Vector2 from,Vector2 to) => Contested &&
            (BesideDoor(to) || !BesideDoor(from) && Battlefield.DistanceToLine(Door,from,to)<=StackReach);

        // Space to put a foot down beside the way: not in a wall, a partition or the well of the stairs.
        internal bool Roomy(Vector2 at,float lift)
        {
            if (!Walled) return true;
            const float body=.2f;
            var p=ToLocal(at);
            var well=City?.Well ?? Architecture.Stairwell;
            if ((lift>Pitch-.1f || City!=null) && p.x>well.xMin-body && p.x<well.xMax+body && p.y>well.yMin-body && p.y<well.yMax+body) return false;
            float knee=Floor+lift+.5f, waist=Floor+lift+1;
            return Masonry.Clear(WallBlocks,p,waist,waist,body) && Masonry.Clear(Shell.rooms,p,waist,waist,body) &&
                Masonry.Clear(Furniture,p,knee,knee,body);
        }
    }

    internal sealed partial class Person
    {
        // Between the middles of two people.
        internal const float Gap=.55f;
        // As long as this he waits behind somebody who isn't moving. A man whose room is lost waits less.
        const int Patience=5*Production.TicksPerSecond, Urgency=3*Production.TicksPerSecond, Squeeze=Production.TicksPerSecond/2;

        // On a flat roof, under the open sky.
        internal bool OnDeck => Inside && Lift==Building.RoofLevel;

        // The stop he is on or, of the two he is between, the nearer one. None until he is through the door.
        internal int At => behind<0 ? -1 : OnStop || course[step]<0 ||
            (Tread-Building.StopAt(behind)).sqrMagnitude<=(Tread-Building.StopAt(course[step])).sqrMagnitude ? behind : course[step];

        // The stops still ahead of him in the house, and the one last passed or turned away from.
        int[] course=Array.Empty<int>();
        int step, end;
        int behind=Structure.Street;
        // Where the way to the post he is changing to parts from his own.
        int fork;
        // How far he has stepped out of the line of his way to get round somebody. The way runs on beside him.
        Vector2 aside;
        // How fast he walks, in metres a second along the way.
        float gait;
        int held;
        // Told to go while the way out is taken. He stays where he is of use until it clears.
        bool leaving;
        // On his way out, or waiting until the way is free.
        internal bool WantsOut => leaving || exiting;

        // Whatever decides his next steps in the house.
        void HashCourse(ref Skirmish.LanHash h)
        {
            h.Add(Lift); h.Add(behind); h.Add(fork); h.Add(end-step);
            foreach (int mark in Course) h.Add(mark);
            h.Add(aside); h.Add(gait); h.Add(held);
            h.Add(exiting); h.Add(leaving); h.Add(displaced); h.Add(drawn); h.Add(stand); h.Add(watched); h.Add(after?.Id ?? -1);
        }

        bool Underway => end>step;
        // On his way to a back window, or waiting at it: his way out ends inside, on the ground floor.
        bool BySill => exiting && (end>step ? course[end-1] : behind) is >=0 and var last && Building.StopAt(last).y==0;
        // Hit, a man lies where he fell, on his way or not. Only whoever takes over his gun draws him aside.
        bool drawn;
        bool DrawnAside => drawn && Underway && !Mobile;
        // On his way through the house, or waiting for his turn to get out.
        internal bool OnTheMove => Underway || leaving;
        ReadOnlySpan<int> Course => new(course,step,end-step);
        Vector3 Tread => (Position-aside).World(Lift);

        // On a stop, not between two of them.
        bool OnStop => !Underway || Tread==Building.StopAt(behind);

        // In the house for good: past the doorstep, and not told to go.
        bool Staying => Inside && behind>=0 && !exiting && !leaving;

        // On the floor with a comrade, as the one who treats or the one who is treated. Neither moves before it is done,
        // so others step round the two at once.
        bool AtCare => tending || Helper!=null;

        float IndoorPace => Team.Stats.Speed*.62f;

        // The first stop inside: the doorway, or the foot of his own way up into the rubble.
        int Threshold => Post<0 ? 0 : Building.Mark(Post,0);

        // Where he goes on from: the stop he stands on, or of the two on either side of him the one that is nearer to
        // where he is going. Then how far that is in all.
        (int stop,float far) From(int goal)
        {
            int start=behind<0 ? Threshold : behind;
            float back=Via(start);
            if (behind<0 || OnStop || course[step]<0) return (start,back);
            float on=Via(course[step]);
            return on<back ? (course[step],on) : (start,back);

            float Via(int stop) => Structure.Between(Tread,Building.StopAt(stop))+Building.Far(stop,goal);
        }

        // From where he is now to that window, in metres on the flat.
        internal float WayTo(int post) => From(Building.Mark(post)).far;

        // From where he is to a stop of the house.
        int Toward(Span<int> route,int goal)
        {
            int n=0, at=From(goal).stop;
            if (behind<0 && Building.Sunk && Building.ToLocal(Position).y<-Building.Half.y) route[n++]=Structure.Brink;
            if (at!=behind || !OnStop) route[n++]=at;
            while (at!=goal) route[n++]=at=Building.Next(at,goal);
            return n;
        }

        // Where somebody lies in the house: the stop on this side of him, the one beyond him if he is between two, and
        // how far it is to him.
        (int near,int past,float far) Along(Person other)
        {
            int near=other.behind, past=other.OnStop ? near : other.course[other.step];
            var there=other.Tread;
            if (!OnStop && near!=past && (behind==near && course[step]==past || behind==past && course[step]==near))
            {
                // On the same stretch as he is. Straight on.
                if ((Tread-Building.StopAt(near)).sqrMagnitude<(there-Building.StopAt(near)).sqrMagnitude) near=past;
                return (near,near,Structure.Between(Tread,there));
            }
            float ahead=From(past).far, back=near==past ? ahead : From(near).far;
            if (ahead<back) (near,past,back)=(past,near,ahead);
            return (near,past,back+Structure.Between(Building.StopAt(near),there));
        }

        // To a comrade in the same house or in front of it. His own window stays booked while he is inside. If somebody
        // is coming the other way he is asked again.
        void AssistInside(Person other,int tick)
        {
            if (other.Inside)
            {
                if (other.DrawnAside) return;
                var (near,past,_)=Along(other);
                Span<int> route=stackalloc int[Building.LongestCourse];
                int n=Toward(route,near);
                if (past!=near) route[n++]=past;
                if (!WayClear(route[..n])) return;
                relief=-1;
                SetOut(route[..n]);
            }
            else
            {
                Exit();
                leaving=false;
                if (!exiting) return;
            }
            Duty=Duty.Assisting;
            aidProgressAt=tick;
            patient=other;
            other.Helper=this;
        }

        // Through the house until he has him within arm's length, then hands on. True as long as he is at it. To a man
        // who lies outside he goes like anybody who leaves.
        bool AidInside(int tick)
        {
            aidProgressAt=tick;
            if (Team.Work!=null && !SentTo(patient) || Building.Contested || (exiting ? patient.Inside : patient.Building!=Building || !patient.Inside) ||
                patient.Health is not (Condition.Unable or Condition.Injured)) Release();
            else if (exiting) return false;
            else if (Rest>.01f) Walk(tick,out _);
            else if (Building.TakesOver(this,patient)) ChangePost(patient.Post);
            else
            {
                gait=0;
                Velocity=Vector2.zero;
                Tend(tick);
            }
            return patient!=null;
        }

        // In from the street, round the door frame if he has waited far to one side of it.
        int In(Span<int> route,int goal)
        {
            if (!Building.Collapsed && Building.StraightIn(Position)) return Toward(route,goal);
            route[0]=Building.StepOutside(Post);
            return 1+Toward(route[1..],goal);
        }

        int Out(Span<int> route)
        {
            int n=behind<0 ? 0 : Toward(route,Threshold);
            if (Building.Sunk && Building.ToLocal(Position).y>=-Building.Half.y) route[n++]=Structure.Brink;
            route[n++]=Building.StepOutside(Post);
            return n;
        }

        // If the new way leads back, the stop he was walking to is now the one behind him.
        int Leaving(ReadOnlySpan<int> route) => OnStop || route.Length>0 && route[0]==course[step] ? behind : course[step];

        void SetOut(ReadOnlySpan<int> route)
        {
            face=Vector2.zero;
            // Whoever has to go somewhere else lets go of the man he was with.
            Release();
            resumeAfterAid=drawn=false;
            behind=Leaving(route);
            step=0;
            end=route.Length;
            if (course.Length<end) course=new int[Building.LongestCourse];
            route.CopyTo(course);
            // The door guard can leave after this tick's combat pass.
            Acquire(null,0);
            Ducked=GrenadeCoverUntil!=0;
            Exposed=false;
        }

        // The stops of a way with the distance to each, beginning with the one behind him at a negative one. Somebody
        // who has waited beside the door still has the step in front of it ahead of him.
        ReadOnlySpan<(int mark,float at)> Trail(Span<(int mark,float at)> trail,int last,ReadOnlySpan<int> route)
        {
            var from=Tread;
            float at=Vector3.Distance(from,Building.StopAt(last));
            trail[0]=(last,route.Length>0 && route[0]==last ? at : -at);
            at=0;
            int n=1;
            foreach (int mark in route)
            {
                var stop=Building.StopAt(mark);
                trail[n++]=(mark,at+=Vector3.Distance(from,stop));
                from=stop;
            }
            return trail[..n];
        }

        // How two trails meet: how far it is for me and for him to the stretch they share, whether they take it in
        // opposite directions and, if so, how far each has to go until he is out of it.
        static (bool share,bool head,float mine,float his,float through,float until) Meet(
            ReadOnlySpan<(int mark,float at)> a,ReadOnlySpan<(int mark,float at)> b)
        {
            for (int i=0;i<a.Length;i++)
            {
                int first=Find(b,a[i].mark);
                if (first<0) continue;
                int last=first, end=i;
                for (;end+1<a.Length;end++)
                {
                    int next=Find(b,a[end+1].mark);
                    if (next<0) break;
                    last=next;
                }
                return (true,last<first,a[i].at,b[Mathf.Min(first,last)].at,a[end].at,b[first].at);
            }
            return default;

            static int Find(ReadOnlySpan<(int mark,float at)> trail,int mark)
            {
                for (int i=0;i<trail.Length;i++) if (trail[i].mark==mark) return i;
                return -1;
            }
        }

        // Nobody sets out on a stair or down a hall while somebody else is coming the other way on it. One of them
        // has to be through before the other gets there.
        bool WayClear(ReadOnlySpan<int> route)
        {
            Span<(int mark,float at)> scratch=stackalloc (int,float)[Building.LongestCourse+1];
            var mine=Trail(stackalloc (int,float)[scratch.Length],Leaving(route),route);
            for (int i=0;i<Building.Places;i++)
            {
                // Nobody waits for an enemy to come past, nor for a man who only waits for his own way to clear.
                var other=Building.Occupant(i);
                if (other==this || other is not { Inside:true, Mobile:true, Underway:true, AtCare:false, resumeAfterAid:false } || other.Team.Hostile(Team)) continue;
                var his=other.Trail(scratch,other.behind,other.Course);
                var (_,head,enter,his0,through,until)=Meet(mine,his);
                if (head && enter<until*1.35f+2 && his0<through*1.35f+2) return false;
            }
            return true;
        }

        // With a window waiting for him nobody stops on the doorstep first. If something lies across it, he goes in from
        // the first place beside it that is close enough.
        bool ComingIn(Battlefield map) => Post>=0 && Goal==Entrance &&
            (destination!=Goal || (Position-Goal).sqrMagnitude<.36f) && AtDoor(map);

        // The closest able walker has the doorway. An injured man being tended,
        // a man diving for cover or a man already through cannot hold up the file.
        internal bool NextAtDoor(Vector2 door,float nearest,int tick)
        {
            if (!Mobile || Inside || PassageStart!=0 || patient!=null || tick<DiveUntil) return false;
            float gap=(Position-door).magnitude;
            return gap<nearest-.1f && (AtRamp ||
                !Pinned && Duty is not (Duty.Resting or Duty.SeekingShelter));
        }

        // Whoever wants out goes first, then whoever stands nearest. They go in behind one another, and not while
        // somebody is in the way.
        bool MayEnter(Battlefield map,int tick,int goal)
        {
            if (tick<Building.DoorFreeAt) return false;
            var door=Entrance;
            var threshold=Building.StopAt(Threshold).Ground();
            float distance=(Position-door).magnitude;
            for (int i=0;i<Building.Places;i++)
            {
                var other=Building.Occupant(i);
                if (other==null || other==this || !other.Mobile || other.Team.Hostile(Team)) continue;
                if (!other.Inside)
                {
                    if (Post>=0 && other.NextAtDoor(door,distance,tick) && other.AtDoor(map)) return false;
                    continue;
                }
                if (other.AtPost || other.AtCare || other.Lift>1) continue;
                float gap=other.gait>0 ? (other.Position-Position).magnitude :
                    Battlefield.DistanceToLine(other.Position,Position,threshold);
                if (other.leaving || gap<Gap+.2f) return false;
            }
            Span<int> route=stackalloc int[Building.LongestCourse];
            return WayClear(route[..In(route,goal)]);
        }

        // Out of the way of those who are coming out. For anybody else he just waits his turn.
        void StepBeside(Battlefield map)
        {
            if (Building.Collapsed || !Building.InLine(Position) || !Building.ComingOut(Team) || Building.Beside(this,map) is not Vector2 place) return;
            Goal=place;
            Route(map,place,Duty.Moving);
        }

        internal void KeepOff(Battlefield map,int tick)
        {
            bool beside=Building.BesideDoor(Position);
            if (!beside && !Walking) return;
            // Next to the door he gets away from it. Further off the nearest cover will do.
            Goal=beside ? Outside(map,tick) :
                map.Shelter(Position,0,at=>!Building.ThroughFight(Position,at) && map.RoomFor(this,at,reserved:true));
            Route(map,Goal,Duty.Moving);
        }

        // He starts and stops in a house as he does outside.
        static float Gait(float from,float to,float peak,float room) =>
            Laws.FootVelocity(Vector2.right*from,Vector2.right*to,peak,room).x;

        // How far he still has to go from where he stands: to the end of his way, or to arm's length from the man he is
        // going to.
        float Rest
        {
            get
            {
                var from=Position.World(Lift);
                float rest=0;
                foreach (int mark in Course)
                {
                    var stop=Building.StopAt(mark);
                    rest+=Vector3.Distance(from,stop);
                    from=stop;
                }
                return patient==null ? rest : Mathf.Max(0,rest-Vector3.Distance(from,patient.Tread)-CarryReach);
            }
        }

        // His next stride, as long as he has room for behind those who have the way first.
        float GiveWay(float top,float steep,out bool pass)
        {
            pass=false;
            Span<(int mark,float at)> scratch=stackalloc (int,float)[Building.LongestCourse+1];
            var mine=Trail(stackalloc (int,float)[scratch.Length],behind,Course);
            // He comes to rest at his own place. Out in the street he walks on. The last stride is the shortest he can stop
            // from. Cut to the millimetre that is left it would never quite get him there.
            float stride=Gait(gait,top,Pace(1),exiting ? float.PositiveInfinity : Mathf.Max(Rest,Laws.BrakeStep*Skirmish.Step))*Skirmish.Step;
            Vector3 here=Tread, there=Along(stride);
            float room=stride;
            bool still=false;
            for (int i=0;i<Building.Places;i++)
            {
                // A casualty on the stairs is stepped over, and whoever has got to his window is out of the way.
                var other=Building.Occupant(i);
                if (other==this || other is not { Inside:true, Mobile:true, Planted:false }) continue;
                var his=other.Trail(scratch,other.behind,other.Course);
                var (share,head,enter,his0,_,until)=Meet(mine,his);
                if (!share)
                {
                    // Their ways only cross. The one who is nearer to the way of the other is in it and clears it first.
                    if ((other.Tread-here).sqrMagnitude>2*2) continue;
                    enter=Clearance(here,other.Tread,his,1.2f);
                    his0=Clearance(other.Tread,here,mine,1.2f);
                }
                bool within=enter<0, inside=his0<0;
                if (head && within && inside)
                {
                    pass|=(other.Tread-here).sqrMagnitude<2*2;
                    continue;
                }
                if (head && within!=inside ? within : enter<his0 || enter==his0 && Skirmish.Precedes(this,other)) continue;
                if (other.AtCare) { pass=true; continue; }
                float ahead=head ? until+1 : 1.2f;
                float now=Clearance(here,other.Tread,his,ahead), then=Clearance(there,other.Tread,his,ahead);
                // No faster towards him than he can still stop short of him.
                float closing=now-then, pace=stride/Skirmish.Step, free=Gait(pace,pace,pace,Mathf.Max(0,now-Gap*steep))*Skirmish.Step;
                if (closing<=0 ? now>=Gap*steep || closing<-.3f*stride : closing<=free) continue;
                float allowed=closing>0 ? stride*free/closing : 0;
                if (allowed>=room) continue;
                room=allowed;
                still=other.gait==0;
            }
            if (room>=stride) { held=0; return stride; }
            if (still && room<stride*.1f) ++held;
            if (held>(Fighting && steep==1 ? Squeeze : Patience)) { pass=true; return stride; }
            return room<stride*.1f ? 0 : room;
        }

        // From a point to a man and to where his next steps take him.
        float Clearance(Vector3 at,Vector3 from,ReadOnlySpan<(int mark,float at)> trail,float ahead)
        {
            float best=(at-from).sqrMagnitude, walked=0;
            for (int i=1;i<trail.Length && walked<ahead;i++)
            {
                var stop=Building.StopAt(trail[i].mark);
                var leg=stop-from;
                float length=trail[i].at-walked;
                if (length>0)
                {
                    float t=Mathf.Clamp(Vector3.Dot(at-from,leg)/(length*length),0,Mathf.Min(1,(ahead-walked)/length));
                    best=Mathf.Min(best,(from+leg*t-at).sqrMagnitude);
                }
                from=stop;
                walked=trail[i].at;
            }
            return Mathf.Sqrt(best);
        }

        Vector3 Along(float distance,bool level=false)
        {
            var from=Tread;
            foreach (int mark in Course)
            {
                var stop=Building.StopAt(mark);
                if (level && stop.y!=from.y) break;
                float leg=Vector3.Distance(from,stop);
                if (leg>distance) return Vector3.MoveTowards(from,stop,distance);
                distance-=leg;
                from=stop;
            }
            return from;
        }

        // Round whoever stands beside the way: the nearest place abreast of it that is clear of everybody and has floor,
        // or the one with the most room when none is clear. Two people who meet pass on the right. For somebody who walks he
        // doesn't leave his way, but he doesn't step into him either.
        Vector2 Sidestep(Vector2 heading,bool pass,bool flight)
        {
            // The last leg ends exactly at his own place.
            if (end-step<2) return default;
            var at=Position-aside;
            var right=new Vector2(heading.y,-heading.x);
            if (flight) return pass ? right*.18f : default;
            float straight=pass ? .27f : 0, best=straight, room=Room(straight,walking:false);
            if (room<0)
            {
                room=Room(straight,walking:true);
                for (int i=0;i<Building.Places;i++)
                {
                    if (!Beside(i,false,out float across,out float need)) continue;
                    Try(across-need);
                    Try(across+need);
                }
            }
            return best==0 || !Building.Roomy(at+right*best,Lift) ? default : right*best;

            // What a man standing there needs of the width, less the farther ahead or behind he is.
            bool Beside(int place,bool walking,out float across,out float need)
            {
                across=need=0;
                var other=Building.Occupant(place);
                if (other==this || other is not { Inside:true, Mobile:true } || !walking && other.gait>0 || Mathf.Abs(other.Lift-Lift)>.9f) return false;
                var beside=(other.AtPost && other.Ducked ? Building.Cover(other.Post) : other.Position)-at;
                float along=Vector2.Dot(beside,heading);
                across=Vector2.Dot(beside,right);
                need=Gap*(1-along*along/1.44f);
                return need>0;
            }

            float Room(float x,bool walking)
            {
                float least=0;
                for (int i=0;i<Building.Places;i++)
                    if (Beside(i,walking,out float across,out float need)) least=Mathf.Min(least,Mathf.Abs(x-across)-need);
                return least>-.001f ? 0 : least;
            }

            void Try(float x)
            {
                if (Mathf.Abs(x)>Gap || !Building.Roomy(at+right*x,Lift)) return;
                float clear=Room(x,walking:true);
                if (clear<room || clear==room && Mathf.Abs(x-straight)>=Mathf.Abs(best-straight)) return;
                (best,room)=(x,clear);
            }
        }

        // Nobody hurries on his round through a quiet house.
        internal const float Stroll=.75f;
        float Haste(int tick) => relief>=0 && reliefOrder>=0 && !UnderFire(tick) && !HasNews(tick) && !Building.Struck(Post,tick) ? Stroll : 1;

        static bool Bends(Vector3 from,Vector3 at,Vector3 to) => (from.y!=at.y || at.y!=to.y) &&
            Vector3.Dot((at-from).normalized,(to-at).normalized)<.9995f;

        // Keep the barrel out of the jamb and the people passing on the inside of the bend.
        bool CanLeadTurn(Vector2 way)
        {
            var tip=Position+way*Skirmish.RifleBarrel;
            for (int i=0;i<Building.Places;i++)
            {
                var other=Building.Occupant(i);
                if (other==this || other is not { Inside:true } || Mathf.Abs(other.Lift-Lift)>Skirmish.ClearTorso) continue;
                if (Battlefield.DistanceToLine(other.Position,Position,tip)<Skirmish.ClearTorso) return false;
            }
            var map=Team.Field;
            float height=map.SightBase(Position,Building)+FloorHeight+EyeHeight(map);
            return !ShotPath.Hides(map,Building,Position.World(height),tip.World(height));
        }

        // One stride through the house, round the corners of a hall without a break. True when it ends at the foot or
        // the head of a flight, in the doorway, at a fork or at his own place.
        bool Walk(int tick,out bool climbed)
        {
            var house=Building;
            var start=Position;
            Vector3 tread=Tread, from=tread;
            var next=house.StopAt(course[step]);
            var way=(next-tread).normalized;
            var stair=next-house.StopAt(behind);
            bool flight=stair.y!=0, stop=climbed=false;
            // Nobody takes his time while they fight for the house or fire at it on his way in, least of all in the doorway and past
            // the stairs. On the stairs themselves everybody is in a hurry.
            float top=!Fighting && !(Duty==Duty.Moving && (UnderFire(tick) || Team.Answer.Active(tick))) || flight ? IndoorPace : behind<0 || house.Dash(this,tick) ?
                .9f*(Team.Stats.Speed+RunBonus) : .9f*Team.Stats.Speed;
            if (flight) top*=stair.magnitude/Laws.Stairs(stair.y,stair.Ground().magnitude);
            bool pass=false;
            float stride=Mobile ? GiveWay(top*Haste(tick),flight ? stair.magnitude/stair.Ground().magnitude : 1,out pass) :
                Mathf.Min(CasualtyPace(top)*Skirmish.Step,Rest);
            if (pass) stride=Mathf.Min(stride,top*.6f*Skirmish.Step);
            gait=stride/Skirmish.Step;
            if (stride==0) { Velocity=Vector2.zero; return false; }
            var heading=way.Ground().normalized;
            var shift=Vector2.MoveTowards(aside,Sidestep(heading,pass,flight),stride*.7f)-aside;
            // What is left of the stride along the way, so that both together are no longer than a step.
            float back=Vector2.Dot(way.Ground(),shift), go=Mathf.Min(stride,Mathf.Sqrt(back*back+stride*stride-shift.sqrMagnitude)-back);
            while (true)
            {
                next=house.StopAt(course[step]);
                float leg=Vector3.Distance(tread,next);
                // Never a hair short of a stop, or the next stride would run past it.
                if (leg>go) { tread=Vector3.MoveTowards(tread,next,Mathf.Clamp(leg-.001f,0,go)); break; }
                tread=next;
                if (end-step==1 && aside!=Vector2.zero) break;
                go-=leg;
                var last=house.StopAt(behind);
                behind=course[step++];
                climbed=last.y!=next.y;
                stop=!Underway || relief>=0 && behind==fork || leg>.0001f && (behind==Threshold || Bends(last,next,house.StopAt(course[step])));
                if (stop) break;
            }
            // Outside the rear wall of a bunker without a passage his feet stay on the ground.
            if (behind<0 && (!Underway || course[step]<0) && house.Sunk) tread.y=house.Surface(tread.Ground());
            // Round a corner both together can come to more than a step. Then he steps aside a moment later.
            if ((tread-from+shift.World(0)).sqrMagnitude<=stride*stride+.00001f) aside+=shift;
            Position=tread.Ground()+aside;
            Lift=tread.y;
            Velocity=(Position-start)/Skirmish.Step;
            if (!Underway) gait=0;
            if (!stop && Mobile && heading!=Vector2.zero)
            {
                // Face through the bend he can walk in one quarter-turn, not the short leg he just left.
                if (house.Walled && !flight && !Fighting)
                {
                    var ahead=Along(IndoorPace*Skirmish.Step*Posture.TurnTicks(Stance,90),level:true)-tread;
                    var wayOn=ahead.Ground().normalized;
                    if (wayOn!=default && wayOn!=heading && CanLeadTurn(wayOn)) heading=wayOn;
                }
                TurnOnFoot(Danger(heading));
            }
            return stop;
        }
    }
}
