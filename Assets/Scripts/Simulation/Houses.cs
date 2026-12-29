using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One house as a city survey gives it. Its place in the list is its address and seeds everything the survey doesn't know,
    // so a survey appends houses and never reorders them.
    [Serializable]
    public sealed class HouseSurvey
    {
        public float[] ring; // x0,y0,x1,y1,... the true outline in metres, counterclockwise, the first corner not repeated
        public int floors;
        public int door;     // The wall from corner door to the next one faces the street.
        public string kind;  // home, shop, hall or mosque
    }

    public sealed partial class Vale
    {
        [LanLocal("Static geometry from the selected district survey")] public HouseSurvey[] houses;
        [LanLocal("Static geometry from the selected district survey")] public YardSurvey[] yards;

        [LanLocal("Immutable house geometry in the district survey")] public string facades;
        const int Lot=16;
        [LanLocal("Points of the fixed house rings")] Vector2[][] outlines;
        [LanLocal("Spatial index of the fixed house rings")] Dictionary<(int,int),List<int>> lots;

        // Whether no other house of the survey stands there. A house asks before it puts a window in a wall.
        internal bool Vacant(Vector2 at,int but)
        {
            if (lots.TryGetValue((Mathf.FloorToInt(at.x/Lot),Mathf.FloorToInt(at.y/Lot)),out var near))
                foreach (int i in near) if (i!=but && HousePlan.Within(outlines[i],at)) return false;
            return true;
        }

        [LanLocal("Plans rebuilt from survey addresses, damage belongs to Structure")] CityHouse[] city;
        // Every match on this survey shares them. The plans don't depend on each other.
        internal CityHouse[] City()
        {
            if (city!=null) return city;
            PlotHouses();
            var plans=new CityHouse[houses.Length];
            if (!string.IsNullOrEmpty(facades))
            {
                var survey=new Wire().Read(Convert.FromBase64String(facades));
                for (int i=0;i<plans.Length;i++) plans[i]=new CityHouse(this,i,survey);
                survey.End();
                return city=plans;
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            // A browser gives the game one thread.
            for (int i=0;i<plans.Length;i++) plans[i]=new CityHouse(this,i);
#else
            System.Threading.Tasks.Parallel.For(0,plans.Length,i=>plans[i]=new CityHouse(this,i));
#endif
            return city=plans;
        }

#if UNITY_EDITOR
        internal string BakeFacades()
        {
            PlotHouses();
            var buildings=new byte[houses.Length][];
            System.Threading.Tasks.Parallel.For(0,houses.Length,i=>
            {
                var survey=new Wire();
                _=new CityHouse(this,i,survey);
                buildings[i]=survey.Bytes.ToArray();
            });
            using var bytes=new System.IO.MemoryStream();
            foreach (var row in buildings) bytes.Write(row,0,row.Length);
            return Convert.ToBase64String(bytes.GetBuffer(),0,(int)bytes.Length);
        }
#endif

        internal void PlotHouses()
        {
            lots=new();
            outlines=Array.ConvertAll(houses,h=>HousePlan.Ring(h));
            for (int i=0;i<outlines.Length;i++)
            {
                var (low,high)=HousePlan.Around(outlines[i]);
                for (int x=Mathf.FloorToInt(low.x/Lot);x<=Mathf.FloorToInt(high.x/Lot);x++)
                for (int y=Mathf.FloorToInt(low.y/Lot);y<=Mathf.FloorToInt(high.y/Lot);y++)
                {
                    if (!lots.TryGetValue((x,y),out var near)) lots.Add((x,y),near=new());
                    near.Add(i);
                }
            }
        }
    }

    // A whole house worked out from its outline: walls, rooms, doors, windows, stairs and roof. The survey knows the outline,
    // the storeys and the street. Everything else is typical for the city and drawn from the address, so it is the same for all.
    // The frame is that of Masonry: metres from the middle, z into the house from the street, x to the left of someone entering.
    internal sealed partial class HousePlan
    {
        internal const float Pitch=3.2f, Plinth=.3f, Slab=.2f, Outer=.24f, Inner=.15f, Parapet=1.05f, HeadRoom=2.45f;
        internal const int Risers=16;
        const float Going=.28f, Flight=1.02f, Landing=.95f, HeadLanding=1.05f;
        internal const float WellDeep=(Risers/2-1)*Going+Landing, WellWide=2*Flight+.06f;

        internal enum Gap : byte { Window, Vent, Door, Shutter, Porch, Arch }
        internal struct Opening { internal float From,To,Sill,Head; internal Gap Kind; }

        internal enum Part : byte { Outside, Partition, Parapet, StairHead }
        // A straight run of masonry. Its line is the outer face of an outside wall and the middle of a partition.
        internal sealed class Wall
        {
            internal Part Part;
            internal bool AlongX;
            internal float Line,From,To,Bottom,Top;
            internal int Into; // Which way the house lies from an outside wall, -1 or 1 along the other axis. 0 for a partition.
            internal int Storey,Room,Beyond; // Beyond is the room on the other side, -1 outdoors.
            internal bool Street; // On the side of the front door.
            internal readonly List<Opening> Openings=new();
            internal float Low => Into==0 ? Line-Inner/2 : Into>0 ? Line : Line-Thick;
            internal float High => Into==0 ? Line+Inner/2 : Into>0 ? Line+Thick : Line;
            float Thick => Part==Part.Outside ? Outer : Inner;
            internal Bounds Box(float from,float to,float bottom,float top)
            {
                var low=AlongX ? new Vector3(from,bottom,Low) : new Vector3(Low,bottom,from);
                var high=AlongX ? new Vector3(to,top,High) : new Vector3(High,top,to);
                return new Bounds((low+high)*.5f,high-low);
            }
            // The masonry that is left round the openings.
            internal Pieces Boxes() => new(this);
            internal struct Pieces
            {
                readonly Wall wall;
                float at;
                int gap,piece;
                internal Pieces(Wall wall)
                {
                    (this.wall,at,gap,piece)=(wall,wall.From,0,0);
                    Current=default;
                }
                public Bounds Current { get; private set; }
                public readonly Pieces GetEnumerator() => this;
                public bool MoveNext()
                {
                    for (;gap<wall.Openings.Count;gap++,piece=0)
                    {
                        var hole=wall.Openings[gap];
                        while (piece<3)
                            switch (piece++)
                            {
                                case 0 when hole.From>at: return Lay(at,hole.From,wall.Bottom,wall.Top);
                                case 1 when hole.Sill>wall.Bottom: return Lay(hole.From,hole.To,wall.Bottom,hole.Sill);
                                case 2 when hole.Head<wall.Top: return Lay(hole.From,hole.To,hole.Head,wall.Top);
                            }
                        at=hole.To;
                    }
                    return piece++==0 && wall.To>at && Lay(at,wall.To,wall.Bottom,wall.Top);
                }
                bool Lay(float from,float to,float bottom,float top)
                {
                    Current=wall.Box(from,to,bottom,top);
                    return true;
                }
            }
        }

        internal enum Use : byte { Room, Entry, Porch, Shop, Stairs }
        internal struct Room
        {
            internal Rect Area;
            internal Use Use;
            internal int Storeys; // How many storeys of it stand.
        }

        internal Vector2 Center,Half;
        internal float Yaw;
        internal int Floors;
        internal bool Shop,Mosque;
        internal uint Seed;
        internal readonly List<Rect> Parts=new(); // The outline as rectangles.
        internal readonly List<Room> Rooms=new();
        internal readonly List<Wall> Walls=new();
        internal readonly List<Bounds> Decks=new(); // Floors and roofs, with the stairwell left open.
        internal readonly List<Bounds> Steps=new();
        internal Rect Well;       // The stairwell seen from above, empty without stairs.
        internal Vector2 WellWay; // From the foot of the stairs to the landing.
        internal float Moved;     // How far the squared walls lie from the surveyed outline at most.
        internal float AreaAfter;
        internal readonly List<Vector2> Outline=new(); // The squared outline in the frame of the house.
        Vector2 into,left;

        internal Vector2 ToWorld(Vector2 p) => Center+left*p.x+into*p.y;
        internal Vector2 ToLocal(Vector2 world) => new(Vector2.Dot(world-Center,left),Vector2.Dot(world-Center,into));
        internal static float Deck(int storey) => Plinth+storey*Pitch;
        internal bool HasWell => Well.width>0;

        uint draw;
        internal float Next() => Dice.Roll(ref draw);

        // Which of the places for the stairs it took. Known beforehand, the others need no trial.
        internal readonly int StairPlace;

        // free says whether nothing stands on that point of the ground, so nobody gets a window onto a neighbour's wall.
        internal HousePlan(HouseSurvey survey,int address,Func<Vector2,bool> free,int stairs=-1)
        {
            Seed=draw=PersonalKit.MixKey((uint)address*2654435761u+17);
            Floors=Mathf.Clamp(survey.floors,1,3);
            Shop=survey.kind=="shop";
            Mosque=survey.kind=="mosque";
            Square(survey);
            uint drawn=draw;
            var places=new List<(float cost,int room,Rect well,Vector2 way)>();
            // Where no room is large enough for stairs the house has fewer and larger ones.
            for (float room=1;room<3 && places.Count==0;room*=1.4f)
            {
                draw=drawn;
                Parts.Clear();
                Rooms.Clear();
                Divide(room);
                if (Mosque || Floors==1 && AreaAfter<34) break;
                places=StairPlaces();
            }
            // The stairs go to the first place from which men get up to the roof. Where none leads there they stand where
            // most places can still be reached.
            var rooms=Rooms.ToArray();
            drawn=draw;
            StairPlace=Mathf.Max(0,stairs);
            int most=-1;
            for (int i=0;i<places.Count && stairs<0;i++)
            {
                // Not in a part of the house that has no way to the front door.
                if (i>0 && places[i].room!=places[i-1].room && Apart(places[i].room)) continue;
                Furnish(i);
                if (Stands.Count>most) (StairPlace,most)=(i,Stands.Count);
                if (!Stands.Exists(s=>s.Storey==Floors)) continue;
                StairPlace=i;
                return;
            }
            Furnish(StairPlace);

            void Furnish(int place)
            {
                Rooms.Clear();
                Rooms.AddRange(rooms);
                Walls.Clear();
                Decks.Clear();
                Steps.Clear();
                Stands.Clear();
                (draw,Front,Drop)=(drawn,null,null);
                if (places.Count>0) TakeStairs(places[place]);
                Raise();
                Build(free);
                Settle();
            }
        }

        // Real walls run along two directions. Turn the outline into them and give each run of corners its mean line.
        void Square(HouseSurvey survey)
        {
            var ring=Ring(survey);
            int n=ring.Length;
            // The angle of the longest sum of edges, a quarter turn being the same direction.
            float c=0,s=0;
            for (int i=0;i<n;i++)
            {
                var e=ring[(i+1)%n]-ring[i];
                float length=e.magnitude;
                if (length<.01f) continue;
                float turn=4*BattleMath.Atan2(e.y,e.x);
                c+=length*BattleMath.Cos(turn);
                s+=length*BattleMath.Sin(turn);
            }
            float angle=BattleMath.Atan2(s,c)/4;
            var axis=new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle));
            var front=ring[(survey.door+1)%n]-ring[survey.door];
            var inward=new Vector2(-front.y,front.x); // Counterclockwise, so the house lies to the left of its edges.
            into=axis;
            for (int i=0;i<3;i++)
            {
                var other=new Vector2(-axis.y,axis.x);
                axis=other;
                if (Vector2.Dot(other,inward)>Vector2.Dot(into,inward)) into=other;
            }
            left=new(-into.y,into.x);
            Yaw=BattleMath.Atan2(into.x,into.y)*Mathf.Rad2Deg;

            var local=new Vector2[n];
            for (int i=0;i<n;i++) local[i]=ToLocal(ring[i]);
            var runs=new List<(bool alongX,float line,float weight)>();
            for (int i=0;i<n;i++)
            {
                var a=local[i];
                var d=local[(i+1)%n]-a;
                float length=d.magnitude;
                if (length<.01f) continue;
                bool x=Mathf.Abs(d.x)>=Mathf.Abs(d.y);
                float along=x ? Mathf.Abs(d.x) : Mathf.Abs(d.y), across=x ? Mathf.Abs(d.y) : Mathf.Abs(d.x);
                // A slanting wall becomes steps no deeper than a metre.
                int parts=Mathf.Clamp(Mathf.CeilToInt(across/1.4f),1,Mathf.Max(1,(int)(along/.8f)));
                for (int k=0;k<parts;k++)
                {
                    var mid=a+d*((k+.5f)/parts);
                    if (k>0) runs.Add((!x,x ? a.x+d.x*k/parts : a.y+d.y*k/parts,.01f));
                    runs.Add((x,x ? mid.y : mid.x,along/parts));
                }
            }
            for (bool changed=true;changed && runs.Count>4;)
            {
                changed=false;
                for (int i=0;i<runs.Count && !changed;i++)
                {
                    int j=(i+1)%runs.Count, h=(i+runs.Count-1)%runs.Count;
                    var (a,b)=(runs[i],runs[j]);
                    if (a.alongX==b.alongX)
                    {
                        runs[i]=(a.alongX,(a.line*a.weight+b.line*b.weight)/(a.weight+b.weight),a.weight+b.weight);
                        runs.RemoveAt(j);
                        changed=true;
                    }
                    // A jog too shallow for a wall of its own.
                    else if (runs[h].alongX==b.alongX && Mathf.Abs(runs[h].line-b.line)<.45f)
                    {
                        runs.RemoveAt(i);
                        changed=true;
                    }
                }
            }
            Align(runs);
            if (runs.Count>=4)
                for (int i=0;i<runs.Count;i++)
                {
                    var (a,b)=(runs[i],runs[(i+1)%runs.Count]);
                    Outline.Add(a.alongX ? new(Millimetres(b.line),Millimetres(a.line)) : new(Millimetres(a.line),Millimetres(b.line)));
                }
            else // Too thin or too slanting to square: its box.
            {
                var (l,h)=Around(local);
                Outline.AddRange(new[]{l,new Vector2(h.x,l.y),h,new Vector2(l.x,h.y)});
            }
            var (low,high)=Around(Outline);
            var middle=(low+high)*.5f;
            Center=ToWorld(middle);
            Half=(high-low)*.5f;
            for (int i=0;i<Outline.Count;i++) Outline[i]-=middle;
            for (int i=0;i<n;i++) Moved=Mathf.Max(Moved,Distance(local[i]-middle,Outline));
            AreaAfter=Mathf.Abs(Area(Outline));
        }

        // Two walls of the house on nearly the same line are one wall: nothing fits between them.
        static void Align(List<(bool alongX,float line,float weight)> runs)
        {
            var order=new List<int>();
            for (int i=0;i<runs.Count;i++) order.Add(i);
            order.Sort((a,b)=>runs[a].alongX!=runs[b].alongX ? runs[a].alongX.CompareTo(runs[b].alongX) :
                runs[a].line!=runs[b].line ? runs[a].line.CompareTo(runs[b].line) : a.CompareTo(b));
            for (int from=0,to;from<order.Count;from=to)
            {
                var first=runs[order[from]];
                float line=0, weight=0;
                for (to=from;to<order.Count && runs[order[to]].alongX==first.alongX && runs[order[to]].line-first.line<Outer+Inner;to++)
                {
                    line+=runs[order[to]].line*runs[order[to]].weight;
                    weight+=runs[order[to]].weight;
                }
                for (int i=from;i<to;i++) runs[order[i]]=(first.alongX,line/weight,runs[order[i]].weight);
            }
        }

        static float Millimetres(float x) => Mathf.Round(x*1000)*.001f;

        internal static Vector2[] Ring(HouseSurvey survey)
        {
            var ring=new Vector2[survey.ring.Length/2];
            for (int i=0;i<ring.Length;i++) ring[i]=new(survey.ring[2*i],survey.ring[2*i+1]);
            return ring;
        }

        internal static (Vector2,Vector2) Around(IReadOnlyList<Vector2> ring)
        {
            var (low,high)=(ring[0],ring[0]);
            foreach (var p in ring) (low,high)=(Vector2.Min(low,p),Vector2.Max(high,p));
            return (low,high);
        }

        static float Area(IReadOnlyList<Vector2> ring)
        {
            float twice=0;
            for (int i=0;i<ring.Count;i++)
            {
                var (a,b)=(ring[i],ring[(i+1)%ring.Count]);
                twice+=a.x*b.y-a.y*b.x;
            }
            return twice*.5f;
        }

        internal static float Distance(Vector2 p,IReadOnlyList<Vector2> ring)
        {
            float best=float.PositiveInfinity;
            for (int i=0;i<ring.Count;i++)
            {
                var a=ring[i];
                var d=ring[(i+1)%ring.Count]-a;
                float t=d.sqrMagnitude<1e-6f ? 0 : Mathf.Clamp01(Vector2.Dot(p-a,d)/d.sqrMagnitude);
                best=Mathf.Min(best,(a+d*t-p).magnitude);
            }
            return best;
        }

        internal static bool Within(IReadOnlyList<Vector2> ring,Vector2 p)
        {
            bool inside=false;
            for (int i=0,j=ring.Count-1;i<ring.Count;j=i++)
            {
                var (a,b)=(ring[i],ring[j]);
                if (a.y>p.y!=b.y>p.y && p.x<(b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x) inside=!inside;
            }
            return inside;
        }

        // Sorted, and only one of those that lie together.
        static List<float> Lines(List<float> lines)
        {
            lines.Sort();
            for (int i=lines.Count-1;i>0;i--) if (lines[i]-lines[i-1]<.002f) lines.RemoveAt(i);
            return lines;
        }

        // The largest rectangles that fit the outline first, each then cut into rooms.
        void Divide(float room)
        {
            var xs=Lines(Outline.ConvertAll(p=>p.x));
            var zs=Lines(Outline.ConvertAll(p=>p.y));
            int w=xs.Count-1, d=zs.Count-1;
            var open=new bool[w,d];
            for (int i=0;i<w;i++) for (int j=0;j<d;j++)
                open[i,j]=Within(Outline,new((xs[i]+xs[i+1])*.5f,(zs[j]+zs[j+1])*.5f));
            while (true)
            {
                float best=0;
                var pick=default((int l,int b,int r,int t));
                for (int l=0;l<w;l++) for (int b=0;b<d;b++)
                {
                    int limit=d;
                    for (int r=l;r<w && open[r,b];r++)
                    {
                        int t=b;
                        while (t<limit && open[r,t]) t++;
                        limit=t;
                        float area=(xs[r+1]-xs[l])*(zs[t]-zs[b]);
                        if (area>best) (best,pick)=(area,(l,b,r+1,t));
                    }
                }
                if (best<=0) break;
                for (int i=pick.l;i<pick.r;i++) for (int j=pick.b;j<pick.t;j++) open[i,j]=false;
                var rect=Rect.MinMaxRect(xs[pick.l],zs[pick.b],xs[pick.r],zs[pick.t]);
                Parts.Add(rect);
                bool front=rect.yMin<-Half.y+1.2f;
                if (Shop && front && rect.height>5.5f && rect.width>3)
                {
                    float deep=rect.height>9 ? 4.2f+1.4f*Next() : rect.height*.55f;
                    int bays=Mathf.Max(1,Mathf.RoundToInt(rect.width/3.6f));
                    for (int k=0;k<bays;k++)
                        Rooms.Add(new Room { Use=Use.Shop,Area=new Rect(rect.xMin+rect.width*k/bays,rect.yMin,rect.width/bays,deep) });
                    rect.yMin+=deep;
                }
                else if (!Shop && !Mosque && front && rect.width*rect.height>80 && rect.width>7 && Next()<.6f)
                {
                    // An open porch beside the guest room, under the storey above.
                    const float deep=1.9f;
                    float wide=Mathf.Clamp(rect.width*(.35f+.2f*Next()),3.2f,6);
                    bool right=Next()<.5f;
                    float cut=right ? rect.xMax-wide : rect.xMin+wide;
                    var porch=right ? Rect.MinMaxRect(cut,rect.yMin,rect.xMax,rect.yMin+deep) : Rect.MinMaxRect(rect.xMin,rect.yMin,cut,rect.yMin+deep);
                    Rooms.Add(new Room { Use=Use.Porch,Area=porch });
                    Split(right ? Rect.MinMaxRect(cut,rect.yMin+deep,rect.xMax,rect.yMax) : Rect.MinMaxRect(rect.xMin,rect.yMin+deep,cut,rect.yMax),room);
                    rect=right ? Rect.MinMaxRect(rect.xMin,rect.yMin,cut,rect.yMax) : Rect.MinMaxRect(cut,rect.yMin,rect.xMax,rect.yMax);
                }
                Split(rect,room);
            }
        }

        void Split(Rect rect,float larger)
        {
            float span=Mathf.Max(rect.width,rect.height), most=(Mosque ? 12 : rect.width*rect.height>300 ? 7.5f : 5.4f)*larger;
            if (span<=most || span<5)
            {
                Rooms.Add(new Room { Area=rect });
                return;
            }
            float share=span>2*most ? Mathf.Round(span/most*.5f)/Mathf.Round(span/most) : .5f+(Next()-.5f)*.2f;
            if (rect.width>=rect.height)
            {
                float cut=Millimetres(rect.xMin+rect.width*share);
                Split(Rect.MinMaxRect(rect.xMin,rect.yMin,cut,rect.yMax),larger);
                Split(Rect.MinMaxRect(cut,rect.yMin,rect.xMax,rect.yMax),larger);
            }
            else
            {
                float cut=Millimetres(rect.yMin+rect.height*share);
                Split(Rect.MinMaxRect(rect.xMin,rect.yMin,rect.xMax,cut),larger);
                Split(Rect.MinMaxRect(rect.xMin,cut,rect.xMax,rect.yMax),larger);
            }
        }

        // Two flights with a landing in the corner of a room that still leaves a way past them. The best place comes first.
        List<(float cost,int room,Rect well,Vector2 way)> StairPlaces()
        {
            var places=new List<(float cost,int room,Rect well,Vector2 way)>();
            for (int i=0;i<Rooms.Count;i++)
            {
                var room=Rooms[i];
                if (room.Use!=Use.Room) continue;
                var size=room.Area.size;
                bool street=room.Area.yMin<-Half.y+1.2f;
                for (int turn=0;turn<2;turn++)
                {
                    var need=turn==0 ? new Vector2(WellWide+Outer,WellDeep+Outer+1.1f) : new Vector2(WellDeep+Outer+1.1f,WellWide+Outer);
                    if (size.x<need.x || size.y<need.y) continue;
                    // Along a shallow room on the street they would shut the front door.
                    if (turn==1 && street && size.y<need.y+1.1f) continue;
                    var well=turn==0 ? new Vector2(WellWide,WellDeep) : new Vector2(WellDeep,WellWide);
                    for (int corner=0;corner<4;corner++)
                    {
                        // Out from the middle of the house first. In a room on the street against the back wall, clear of the front door.
                        bool l=room.Area.center.x<0 ^ corner%2==1, b=(room.Area.center.y<0 && !street) ^ corner>1;
                        if (street && b) continue;
                        // The middle of the house rather than a corner, and no larger a room than it takes.
                        places.Add((size.x*size.y+2*room.Area.center.magnitude+(corner==0 ? 0 : 1000),i,
                            new Rect(l ? room.Area.xMin+Outer : room.Area.xMax-Outer-well.x,
                                b ? room.Area.yMin+Outer : room.Area.yMax-Outer-well.y,well.x,well.y),
                            turn==0 ? new(0,b ? -1 : 1) : new(l ? -1 : 1,0)));
                    }
                }
            }
            for (int i=1;i<places.Count;i++)
            {
                var place=places[i];
                int to=i;
                for (;to>0 && places[to-1].cost>place.cost;to--) places[to]=places[to-1];
                places[to]=place;
            }
            return places;
        }

        void TakeStairs((float cost,int room,Rect well,Vector2 way) place)
        {
            (Well,WellWay)=(place.well,place.way);
            var stairs=Rooms[place.room];
            stairs.Use=Use.Stairs;
            Rooms[place.room]=stairs;
        }

        // Many upper storeys leave part of the house below as a terrace.
        void Raise()
        {
            int top=Floors;
            bool terrace=Floors>1 && !Mosque && Rooms.Count>3 && Next()<.62f;
            float want=terrace ? .2f+.3f*Next() : 0, gone=0;
            var order=new List<int>();
            for (int i=0;i<Rooms.Count;i++) order.Add(i);
            bool back=Next()<.45f, side=Next()<.5f;
            // Whole edges of the house go, not single rooms in the middle of it.
            float Edge(int i) => back ? -Rooms[i].Area.center.y : side ? Rooms[i].Area.center.x : -Rooms[i].Area.center.x;
            order.Sort((a,b)=>Edge(a)!=Edge(b) ? Edge(a).CompareTo(Edge(b)) : a.CompareTo(b));
            var storeys=new int[Rooms.Count];
            Array.Fill(storeys,top);
            foreach (int i in order)
            {
                var area=Rooms[i].Area;
                float share=area.width*area.height/AreaAfter;
                if (Rooms[i].Use is Use.Stairs or Use.Porch || gone+share>want) continue;
                storeys[i]=top-1;
                gone+=share;
            }
            for (int i=0;i<Rooms.Count;i++)
            {
                var room=Rooms[i];
                room.Storeys=storeys[i];
                Rooms[i]=room;
            }
        }

        List<float> xs,zs;
        int[,] room;
        // The room of a cell on a storey, -1 outdoors.
        int At(int i,int j,int storey)
        {
            if (i<0 || j<0 || i>=xs.Count-1 || j>=zs.Count-1) return -1;
            int r=room[i,j];
            return r>=0 && Rooms[r].Storeys>storey ? r : -1;
        }

        void Build(Func<Vector2,bool> free)
        {
            var x=new List<float>();
            var z=new List<float>();
            foreach (var r in Rooms)
            {
                x.Add(r.Area.xMin);
                x.Add(r.Area.xMax);
                z.Add(r.Area.yMin);
                z.Add(r.Area.yMax);
            }
            xs=Lines(x);
            zs=Lines(z);
            room=new int[xs.Count-1,zs.Count-1];
            for (int i=0;i<xs.Count-1;i++) for (int j=0;j<zs.Count-1;j++) room[i,j]=-1;
            // By the middle of each cell. Where two rooms meet within a line's width the first one has it.
            for (int k=Rooms.Count-1;k>=0;k--)
            {
                var area=Rooms[k].Area;
                for (int i=After(xs,area.xMin);i<xs.Count-1 && (xs[i]+xs[i+1])*.5f<area.xMax;i++)
                for (int j=After(zs,area.yMin);j<zs.Count-1 && (zs[j]+zs[j+1])*.5f<area.yMax;j++)
                    room[i,j]=k;
            }
            for (int s=0;s<Floors;s++) Storey(s,free);
            for (int s=1;s<=Floors;s++) Roof(s);
            for (int i=0;i<Rooms.Count;i++)
                for (int s=0;s<=Rooms[i].Storeys;s++) Floor(Rooms[i],s);
            Stairs();
        }

        // The first cell with its middle there or beyond.
        static int After(List<float> lines,float at)
        {
            int k=lines.BinarySearch(at);
            if (k<0) k=Mathf.Max(0,~k-1);
            while (k<lines.Count-1 && (lines[k]+lines[k+1])*.5f<at) k++;
            return k;
        }

        // The room under a point on any storey, -1 outside the walls.
        int RoomAt(Vector2 at)
        {
            if (at.x<xs[0] || at.y<zs[0] || at.x>=xs[^1] || at.y>=zs[^1]) return -1;
            int i=xs.BinarySearch(at.x), j=zs.BinarySearch(at.y);
            return room[i<0 ? ~i-1 : i,j<0 ? ~j-1 : j];
        }

        // Walks every line of the grid and joins neighbouring edges with the same two sides into one run.
        void Runs(Func<int,int,int> side,Action<bool,int,int,int,int,int> run)
        {
            for (int turn=0;turn<2;turn++)
            {
                bool alongX=turn==0;
                int lines=alongX ? zs.Count : xs.Count, cells=(alongX ? xs.Count : zs.Count)-1;
                for (int line=0;line<lines;line++)
                {
                    int start=0;
                    var last=(-1,-1);
                    for (int k=0;k<=cells;k++)
                    {
                        var now=k==cells ? (-1,-1) : alongX ? (side(k,line-1),side(k,line)) : (side(line-1,k),side(line,k));
                        if (now==last) continue;
                        if (last.Item1!=last.Item2) run(alongX,line,start,k,last.Item1,last.Item2);
                        (start,last)=(k,now);
                    }
                }
            }
        }

        void Storey(int storey,Func<Vector2,bool> free)
        {
            var doors=new List<(Wall wall,int a,int b,float length)>();
            int Side(int i,int j) => At(i,j,storey);
            Runs(Side,(alongX,line,from,to,before,after)=>
            {
                var along=alongX ? xs : zs;
                var across=alongX ? zs : xs;
                var wall=new Wall { AlongX=alongX,Line=across[line],From=along[from],To=along[to],Storey=storey,
                    Bottom=storey==0 ? 0 : Deck(storey),Top=Deck(storey+1)-Slab };
                bool outside=before<0 || after<0;
                wall.Part=outside ? Part.Outside : Part.Partition;
                wall.Into=!outside ? 0 : before<0 ? 1 : -1;
                wall.Room=before<0 ? after : before;
                wall.Beyond=outside ? -1 : after;
                Trim(wall,line,from,to,Side,Outer);
                if (wall.To-wall.From<.05f) return;
                wall.Street=outside && alongX && wall.Into>0;
                Walls.Add(wall);
                if (outside) Pierce(wall,free);
                else doors.Add((wall,before,after,wall.To-wall.From));
            });
            Join(doors);
            if (storey==0) Enter();
        }

        // Corners belong to the walls along x. Those across them stop short, and so does a partition that meets an outside wall.
        void Trim(Wall wall,int line,int from,int to,Func<int,int,int> side,float thick)
        {
            bool Solid(int k,int l) => (wall.AlongX ? side(k,l) : side(l,k))>=0;
            for (int end=0;end<2;end++)
            {
                int beyond=end==0 ? from-1 : to;
                float inward=end==0 ? thick : -thick;
                float move=0;
                if (wall.Into==0)
                {
                    if (!Solid(beyond,line-1) && !Solid(beyond,line)) move=inward;
                }
                else
                {
                    bool inner=Solid(beyond,wall.Into>0 ? line : line-1), outer=Solid(beyond,wall.Into>0 ? line-1 : line);
                    if (!inner) move=wall.AlongX ? 0 : inward;
                    else if (outer && wall.AlongX) move=-inward;
                }
                if (end==0) wall.From+=move; else wall.To+=move;
            }
        }

        // The part of a wall that the stairs stand against, with no room for a man between them.
        bool BehindStairs(Wall wall,float from,float to)
        {
            if (!HasWell) return false;
            var (low,high)=wall.AlongX ? (Well.xMin,Well.xMax) : (Well.yMin,Well.yMax);
            var (near,far)=wall.AlongX ? (Well.yMin,Well.yMax) : (Well.xMin,Well.xMax);
            return wall.Line>near-Aside-Body && wall.Line<far+Aside+Body && to>low && from<high;
        }

        void Pierce(Wall wall,Func<Vector2,bool> free)
        {
            float length=wall.To-wall.From, deck=Deck(wall.Storey);
            var use=Rooms[wall.Room].Use;
            if (use==Use.Shop && wall.Storey==0 && wall.Street && length>1.8f)
            {
                wall.Openings.Add(new Opening { From=wall.From+.32f,To=wall.To-.32f,Sill=deck-.12f,Head=deck+2.55f,Kind=Gap.Shutter });
                return;
            }
            if (use==Use.Porch && wall.Storey==0 && length>1.2f)
            {
                wall.Openings.Add(new Opening { From=wall.From+.35f,To=wall.To-.35f,Sill=deck-.12f,Head=deck+2.6f,Kind=Gap.Porch });
                return;
            }
            if (length<1.3f) return;
            // Families look into their own yard and the street, less at the sides.
            int most=Mathf.Clamp(Mathf.FloorToInt((length+.9f)/(Mosque ? 3 : 2.9f)),1,6);
            float wide=wall.Street ? 1.5f : 1.2f;
            for (int k=0;k<most;k++)
            {
                float at=wall.From+length*(k+.5f)/most, share=Next(), size=Next();
                if (share>(wall.Street ? .93f : .66f)) continue;
                bool vent=!wall.Street && size<.25f && !Mosque;
                float w=vent ? .6f : Mathf.Min(length/most-.55f,wide*(.8f+.35f*size));
                if (w<.5f) continue;
                var door=wall.AlongX ? new Vector2(at,wall.Line-wall.Into*1.1f) : new Vector2(wall.Line-wall.Into*1.1f,at);
                if (BehindStairs(wall,at-w/2-.1f,at+w/2+.1f) || !Open(door,wall.Storey,free)) continue;
                wall.Openings.Add(new Opening { From=Millimetres(at-w/2),To=Millimetres(at+w/2),
                    Sill=deck+(vent ? 1.75f : Mosque ? .8f : .95f),Head=deck+(Mosque ? 2.75f : 2.3f),Kind=vent ? Gap.Vent : Gap.Window });
            }
        }

        bool Open(Vector2 at,int storey,Func<Vector2,bool> free)
        {
            int below=RoomAt(at);
            if (below>=0) return Rooms[below].Storeys<=storey;
            return free(ToWorld(at));
        }

        // Every room of a storey can be reached: the widest shared walls get a door until it is one house, then a few more.
        void Join(List<(Wall wall,int a,int b,float length)> doors)
        {
            var set=new int[Rooms.Count];
            for (int i=0;i<set.Length;i++) set[i]=i;
            int Root(int i) { while (set[i]!=i) i=set[i]; return i; }
            float Rank((Wall wall,int a,int b,float length) d) => Mathf.Min(d.length,4)+
                (Rooms[d.a].Use==Use.Stairs || Rooms[d.b].Use==Use.Stairs ? 3 : 0)-(Rooms[d.a].Use==Use.Shop && Rooms[d.b].Use==Use.Shop ? 5 : 0);
            var order=new List<int>();
            for (int i=0;i<doors.Count;i++) order.Add(i);
            order.Sort((a,b)=>Rank(doors[a])!=Rank(doors[b]) ? Rank(doors[b]).CompareTo(Rank(doors[a])) : a.CompareTo(b));
            joined=set;
            foreach (int i in order)
            {
                var (wall,a,b,length)=doors[i];
                if (Shallow(a) || Shallow(b))
                {
                    if (length<1.2f) continue;
                    wall.Openings.Add(new Opening { From=Millimetres(wall.From+.1f),To=Millimetres(wall.To-.1f),
                        Sill=wall.Storey==0 ? 0 : Deck(wall.Storey),Head=Deck(wall.Storey)+2.6f,Kind=Gap.Arch });
                    set[Root(a)]=Root(b);
                    continue;
                }
                if (Root(a)==Root(b) && Next()>.16f) continue;
                const float w=.95f;
                float at=float.NaN;
                bool first=Next()<.5f;
                // Near a corner, in the middle, or right in the corner where the stairs leave no more.
                for (int k=0;k<5 && float.IsNaN(at);k++)
                {
                    float corner=k<2 ? .3f : .1f;
                    float p=k==2 ? (wall.From+wall.To-w)*.5f : first==(k is 0 or 3) ? wall.From+corner : wall.To-corner-w;
                    if (length>=w+2*Mathf.Min(corner,.15f) && !BehindStairs(wall,p-.05f,p+w+.05f)) at=Millimetres(p);
                }
                if (float.IsNaN(at)) continue;
                set[Root(a)]=Root(b);
                float deck=Deck(wall.Storey);
                bool porch=wall.Storey==0 && (Rooms[a].Use==Use.Porch || Rooms[b].Use==Use.Porch);
                wall.Openings.Add(new Opening { From=at,To=at+w+(porch ? .15f : 0),Sill=wall.Storey==0 ? 0 : deck,Head=deck+2.12f,Kind=Gap.Door });
            }
        }

        // Behind a small step in the front there is no room for a man, only depth. It lies open to the room next to it.
        bool Shallow(int room) => Mathf.Min(Rooms[room].Area.width,Rooms[room].Area.height)<Outer+Aside+2*Body;

        // Rooms with the same root have doors between them.
        int[] joined,ground;
        int Root(int i) { while (ground[i]!=i) i=ground[i]; return i; }
        bool Apart(int room) => Front!=null && Root(room)!=Root(Front.Room);
        int Cut(int room)
        {
            int cut=0;
            for (int i=0;i<ground.Length;i++) if (Root(i)!=Root(room)) cut++;
            return cut;
        }

        internal Wall Front { get; private set; }
        internal int FrontGap { get; private set; }

        // The widest part of a small step in the front that lies open to a room behind it.
        (float low,float high) Behind(Wall front)
        {
            var widest=(low:0f,high:0f);
            foreach (var wall in Walls)
            {
                if (wall.Storey!=front.Storey || wall.AlongX!=front.AlongX || wall.Openings.Count==0 || wall.Openings[0].Kind!=Gap.Arch) continue;
                if (wall.Room!=front.Room && wall.Beyond!=front.Room || Shallow(wall.Room) && Shallow(wall.Beyond)) continue;
                float low=Mathf.Max(front.From,wall.Openings[0].From), high=Mathf.Min(front.To,wall.Openings[0].To);
                if (high-low>widest.high-widest.low) widest=(low,high);
            }
            return widest;
        }

        // The way in from the street: through the porch or a shop, or else a door of its own.
        void Enter()
        {
            ground=joined;
            float best=float.PositiveInfinity;
            foreach (var wall in Walls)
            {
                if (wall.Part!=Part.Outside || wall.Storey!=0 || !wall.Street || wall.To-wall.From<1.5f) continue;
                float cost=(wall.Line+Half.y)*4+Mathf.Abs((wall.From+wall.To)*.5f)*.3f-(Rooms[wall.Room].Use==Use.Porch ? 9 : 0)+
                    // Better round the corner than into a room without a way on.
                    9*Cut(wall.Room)+(Shallow(wall.Room) && Behind(wall) is var gap && gap.high-gap.low<1.5f ? 9*Rooms.Count : 0);
                if (cost<best) (best,Front)=(cost,wall);
            }
            if (Front==null) return;
            FrontGap=Front.Openings.FindIndex(o=>o.Kind is Gap.Shutter or Gap.Porch);
            if (FrontGap>=0) return;
            float low=Front.From, high=Front.To, width=Mosque ? 1.8f : 1.1f;
            if (Shallow(Front.Room)) (low,high)=Behind(Front);
            float length=high-low, at=Millimetres((low+high-width)*.5f);
            for (int side=0;side<2 && BehindStairs(Front,at-.3f,at+width+.3f);side++) at=Millimetres(side==0 ? low+.4f : high-.4f-width);
            Front.Openings.RemoveAll(o=>o.From<at+width+.35f && o.To>at-.35f);
            if (Front.Openings.Count==0 && length>width+1.6f && !Shallow(Front.Room) && !BehindStairs(Front,Front.From,Front.To))
            {
                // A narrow front has its door at one side and the window beside it.
                bool right=Next()<.5f;
                at=Millimetres(right ? Front.To-.4f-width : Front.From+.4f);
                float from=right ? Front.From+.35f : at+width+.35f, to=right ? at-.35f : Front.To-.35f;
                float wide=Mathf.Min(to-from,1.5f), middle=(from+to)*.5f;
                Front.Openings.Add(new Opening { From=Millimetres(middle-wide*.5f),To=Millimetres(middle+wide*.5f),
                    Sill=Deck(0)+.95f,Head=Deck(0)+2.3f,Kind=Gap.Window });
            }
            Front.Openings.Add(new Opening { From=at,To=at+width,Sill=Deck(0)-.12f,Head=Deck(0)+(Mosque ? 2.7f : 2.2f),Kind=Gap.Door });
            Front.Openings.Sort((a,b)=>a.From.CompareTo(b.From));
            FrontGap=Front.Openings.FindIndex(o=>o.Kind==Gap.Door);
        }

        // Where a storey ends its roof is a floor with a breast wall, up against whatever goes on higher.
        void Roof(int storeys)
        {
            int Side(int i,int j) => At(i,j,storeys-1)>=0 ? At(i,j,storeys)>=0 ? 2 : 1 : -1;
            Runs(Side,(alongX,line,from,to,before,after)=>
            {
                if (before==2 || after==2) return;
                var along=alongX ? xs : zs;
                var wall=new Wall { Part=Part.Parapet,AlongX=alongX,Line=(alongX ? zs : xs)[line],From=along[from],To=along[to],Storey=storeys,
                    Bottom=Deck(storeys),Top=Deck(storeys)+Parapet,Into=before<0 ? 1 : -1,Room=-1,Beyond=-1 };
                wall.Street=alongX && wall.Into>0;
                Trim(wall,line,from,to,Side,Inner);
                if (wall.To-wall.From>.05f) Walls.Add(wall);
            });
        }

        void Floor(Room r,int storey)
        {
            float top=Deck(storey);
            void Add(float x0,float z0,float x1,float z1)
            {
                if (x1-x0<.01f || z1-z0<.01f) return;
                var low=new Vector3(x0,storey==0 ? 0 : top-Slab,z0);
                var high=new Vector3(x1,top,z1);
                Decks.Add(new Bounds((low+high)*.5f,high-low));
            }
            var a=r.Area;
            if (storey==0 || r.Use!=Use.Stairs || !HasWell) { Add(a.xMin,a.yMin,a.xMax,a.yMax); return; }
            Add(a.xMin,a.yMin,Well.xMin,a.yMax);
            Add(Well.xMax,a.yMin,a.xMax,a.yMax);
            Add(Well.xMin,a.yMin,Well.xMax,Well.yMin);
            Add(Well.xMin,Well.yMax,Well.xMax,a.yMax);
        }

        // Up on one side, a landing, back on the other side. The house over the last flight keeps the rain out.
        void Stairs()
        {
            if (!HasWell) return;
            bool z=WellWay.y!=0, forward=WellWay.x+WellWay.y>0;
            void Add(List<Bounds> list,float along0,float along1,float across0,float across1,float bottom,float top)
            {
                if (!forward) (along0,along1)=(WellDeep-along1,WellDeep-along0);
                var origin=Well.min;
                var low=z ? new Vector3(origin.x+across0,bottom,origin.y+along0) : new Vector3(origin.x+along0,bottom,origin.y+across0);
                var high=z ? new Vector3(origin.x+across1,top,origin.y+along1) : new Vector3(origin.x+along1,top,origin.y+across1);
                list.Add(new Bounds((low+high)*.5f,high-low));
            }
            const float rise=Pitch/Risers, end=WellDeep-Landing;
            int storeys=0;
            foreach (var r in Rooms) if (r.Use==Use.Stairs) storeys=r.Storeys;
            for (int s=0;s<storeys;s++)
            {
                float deck=Deck(s);
                for (int k=1;k<Risers/2;k++)
                {
                    Add(Steps,(k-1)*Going,k*Going,0,Flight,deck+k*rise-.24f,deck+k*rise);
                    float back=deck+Pitch/2+k*rise;
                    Add(Steps,end-k*Going,end-(k-1)*Going,WellWide-Flight,WellWide,back-.24f,back);
                }
                Add(Steps,end,WellDeep,0,WellWide,deck+Pitch/2-.18f,deck+Pitch/2);
            }
            // The stair head: three walls, a fourth with the door, a small roof.
            float roof=Deck(storeys), high=roof+HeadRoom;
            HeadSide=BestHeadSide();
            const float before=HeadLanding;
            var box=Rect.MinMaxRect(Well.xMin,Well.yMin,Well.xMax,Well.yMax);
            if (z) { if (forward) box.yMin-=before; else box.yMax+=before; }
            else { if (forward) box.xMin-=before; else box.xMax+=before; }
            box=Rect.MinMaxRect(box.xMin-Inner,box.yMin-Inner,box.xMax+Inner,box.yMax+Inner);
            var way=HeadDoor(HeadSide,0);
            void Side(bool alongX,float line,float from,float to,int into)
            {
                var wall=new Wall { Part=Part.StairHead,AlongX=alongX,Line=line,From=from,To=to,Bottom=roof,Top=high-.15f,Into=into,Storey=storeys,Room=-1,Beyond=-1 };
                float middle=alongX ? way.x : way.y;
                if (Mathf.Abs((alongX ? way.y : way.x)-line)<Inner && middle>from && middle<to)
                {
                    float at=Millimetres(middle-.45f);
                    wall.Openings.Add(new Opening { From=at,To=at+.9f,Sill=roof,Head=roof+2,Kind=Gap.Door });
                }
                Walls.Add(wall);
            }
            Side(true,box.yMin,box.xMin,box.xMax,1);
            Side(true,box.yMax,box.xMin,box.xMax,-1);
            Side(false,box.xMin,box.yMin+Inner,box.yMax-Inner,1);
            Side(false,box.xMax,box.yMin+Inner,box.yMax-Inner,-1);
            Decks.Add(new Bounds(new((box.xMin+box.xMax)*.5f,high-.075f,(box.yMin+box.yMax)*.5f),new(box.width+.3f,.15f,box.height+.3f)));
            StairHead=box;
        }
        internal Rect StairHead { get; private set; }
        int HeadSide;
    }
}
