using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A house of a surveyed city. It keeps its outline, its door and how many can stand in it. Walls and rooms are worked
    // out from the survey when a ray comes near or somebody goes in. They depend on nothing else, so it does not matter
    // when, on which computer or how often that happens.
    internal sealed class CityHouse
    {
        readonly Vale map;
        readonly int address;
        internal readonly Rect[] Parts;
        internal readonly Vector2 Center,Half,Entry;
        internal readonly Vector2? Drop;
        internal readonly Vector2 Head;
        internal readonly Rect Well;
        internal readonly float Yaw,DoorWide,DoorHigh;
        internal readonly int Seats,Levels,Floors;
        internal readonly bool Stairs,Leaf,Mosque,Shop;

        internal CityHouse(Vale map,int address,Wire survey=null)
        {
            this.map=map;
            this.address=address;
            if (survey?.Reading!=true)
            {
                var plan=Plan();
                stairs=plan.StairPlace;
                Parts=plan.Parts.ToArray();
                (Center,Half,Yaw)=(plan.Center,plan.Half,plan.Yaw);
                (Entry,DoorWide,DoorHigh,Leaf)=(plan.Entry,plan.DoorWide,plan.DoorHigh,plan.Leaf);
                (Seats,Levels,Floors)=(plan.Stands.Count,plan.Reached,plan.Floors);
                (Drop,Head,Well)=(plan.Drop,plan.Head,plan.Well);
                Stairs=plan.Stands.Exists(s=>s.Storey==plan.Floors);
                (Mosque,Shop)=(plan.Mosque,plan.Shop);
            }
            // Keep the public face of the plan in the survey. Only a visit needs its rooms and paths.
            if (survey==null) return;
            stairs=survey.Int(stairs,0);
            Center=survey.Point(Center);
            Half=survey.Point(Half);
            Yaw=survey.Float(Yaw);
            Entry=survey.Point(Entry);
            DoorWide=survey.Float(DoorWide);
            DoorHigh=survey.Float(DoorHigh);
            Leaf=survey.Bit(Leaf);
            Seats=survey.Int(Seats,0);
            Levels=survey.Int(Levels,1);
            Floors=survey.Int(Floors,1);
            Drop=survey.Bit(Drop.HasValue) ? survey.Point(Drop.GetValueOrDefault()) : null;
            Head=survey.Point(Head);
            Well=Box(Well);
            Stairs=survey.Bit(Stairs);
            Mosque=survey.Bit(Mosque);
            Shop=survey.Bit(Shop);
            int count=survey.Int(Parts?.Length ?? 0,0,survey.Left/16);
            if (survey.Reading) Parts=new Rect[count];
            for (int i=0;i<count;i++) Parts[i]=Box(Parts[i]);

            Rect Box(Rect rect) => new(survey.Point(rect.position),survey.Point(rect.size));
        }

        internal HousePlan Plan() => new(map.houses[address],address,at=>map.Vacant(at,address),stairs);
        readonly int stairs=-1;

        internal BuildingPlan Model => new() { name="CityHouse",label=Mosque ? "Mosque" : Shop ? "Shop" : "House",family="city",wall="brick",
            x=Half.x,z=Half.y,top=HousePlan.Deck(Floors)-HousePlan.Slab,height=HousePlan.Deck(Floors)+(Stairs ? HousePlan.HeadRoom : HousePlan.Parapet),
            upper=Floors>1,terrace=Stairs };

        volatile Opened opened;
        internal sealed class Opened
        {
            internal Masonry Shell;
            internal HousePlan.Stand[] Stands;
            internal readonly Dictionary<float[],ShotPath.Course[]> Courses=new();
        }

        internal Opened Open()
        {
            if (opened is { } now) return now;
            lock (this)
            {
                if (opened!=null) return opened;
                var plan=Plan();
                var open=new Opened { Shell=plan.Boxes(Laws.Heap.Level(Half,Model.height)),Stands=plan.Stands.ToArray() };
                foreach (var boxes in new[]{ open.Shell.intact,open.Shell.rooms,open.Shell.floors,open.Shell.fallen })
                    Battlefield.IndexCourses(open.Courses,boxes);
                return opened=open;
            }
        }
        internal Masonry Shell => Open().Shell;
        internal Dictionary<float[],ShotPath.Course[]> Courses => Open().Courses;
        internal float Wide(int post) => Open().Stands[post].Wide;
        internal float Sill(int post) => Open().Stands[post].Sill;
        internal bool Open(int post) => Open().Stands[post].Open;

        // The house as it was built, with its posts, and later with the stops between them. Every structure at this address
        // copies it, so no hit it has taken changes the way through it.
        volatile Structure built,joined;
        internal Structure Built()
        {
            if (built is { } now) return now;
            lock (this) return built??=Structure.AsBuilt(this);
        }
        // Whether the ways through it are worked out.
        internal bool Known => joined!=null;
        internal Structure Joined()
        {
            if (joined is { } now) return now;
            lock (this)
            {
                if (joined!=null) return joined;
                var house=Built();
                house.JoinWays();
                return joined=house;
            }
        }
    }

    // Works out the walls around the troops before anybody looks at them, the nearest house first, and the ways through a
    // house before anybody ordered there arrives. Whoever needs one that isn't done works it out himself or waits for it,
    // and gets the same house. Nothing in the battle can tell the difference.
    internal sealed class CityScout
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        // A browser works them out within the battle's own step, so only where the troops are: farther than a truck drives
        // before its turn comes again.
        const float Around=40;
#else
        // A gun's sight line can meet any house of the town. All of Fallujah's take 21 MB.
        const float Around=float.PositiveInfinity;
#endif
        readonly Vale map;
        readonly CityHouse[] city;
        readonly bool[] asked;
        int left;
        readonly HashSet<CityHouse> entered=new();
        readonly Queue<(CityHouse house,bool ways)> due=new();
        bool working;

        internal CityScout(Vale map)
        {
            this.map=map;
            city=map.City();
            asked=new bool[city.Length];
            left=city.Length;
        }

        // One house for each look. Many at once would leave more garbage than the collector clears unnoticed.
        internal void Look(Vector2 at)
        {
            if (left==0) return;
            int next=-1;
            float nearest=Around*Around;
            for (int i=0;i<city.Length;i++)
                if (!asked[i] && (city[i].Center-at).sqrMagnitude is var far && far<nearest) (next,nearest)=(i,far);
            if (next<0) return;
            asked[next]=true;
            --left;
            Prepare(city[next],false);
        }

        internal void Enter(CityHouse house)
        {
            if (house!=null && entered.Add(house)) Prepare(house,true);
        }

        void Prepare(CityHouse house,bool ways)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // A browser gives the game one thread.
            WorkOut(house,ways);
#else
            lock (due)
            {
                due.Enqueue((house,ways));
                if (working) return;
                working=true;
            }
            System.Threading.ThreadPool.QueueUserWorkItem(_=>{ while (Next()) {} });
#endif
        }

        static void WorkOut(CityHouse house,bool ways)
        {
            house.Open();
            if (ways) house.Joined();
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        bool Next()
        {
            (CityHouse house,bool ways) next;
            lock (due) if (!(working=due.TryDequeue(out next))) return false;
            WorkOut(next.house,next.ways);
            return true;
        }
#endif
    }

    public sealed partial class Structure
    {
        [LanLocal("Static geometry from the selected district survey")] internal readonly CityHouse City;
        // Whether posts and ways are copied from there. In a house of the city that waits until somebody asks.
        [LanLocal("Follows the survey, whenever it is worked out")] bool settled=true, connected=true;

        internal Structure(int id,CityHouse city,FieldSize size) : this(city)
        {
            Id=id;
            Name=Plan.label+" "+size.Grid(Center);
            BreakOrigin=Corner(Id%4);
            settled=connected=false;
        }

        Structure(CityHouse city)
        {
            City=city;
            Plan=city.Model;
            Model=Plan.name;
            TwoStorey=Plan.upper;
            Center=city.Center;
            Yaw=city.Yaw;
            cos=BattleMath.Cos(Yaw*Mathf.Deg2Rad);
            sin=BattleMath.Sin(Yaw*Mathf.Deg2Rad);
            half=city.Half;
            Radius=half.magnitude;
            Floor=HousePlan.Plinth;
            Heap=Laws.Heap.Level(half,Built);
            Doorway=ToWorld(Entry+Vector2.up*.45f);
            portCount=city.Seats;
        }

        // With all its posts, on no map.
        internal static Structure AsBuilt(CityHouse city)
        {
            var house=new Structure(city);
            int count=city.Seats;
            var layout=new List<(Vector2 at,Vector2 facing)>(count);
            var rooms=new List<(float storey,Vector3[] via,Vector2 cover)>(count);
            foreach (var stand in city.Open().Stands)
            {
                layout.Add((stand.At,stand.Facing));
                rooms.Add((stand.Storey,stand.Via,stand.Cover));
            }
            house.places=new Vector2[count];
            house.outlooks=new Vector2[count];
            house.openings=new PostGeometry[count];
            house.Face(layout);
            house.LayWays(rooms,new(){ new[]{ new Vector3(city.Entry.x,city.Entry.y+.45f,0) } });
            return house;
        }

        void Settle()
        {
            if (settled) return;
            settled=true;
            var built=City.Built();
            (places,outlooks,openings,paths)=((Vector2[])built.places.Clone(),(Vector2[])built.outlooks.Clone(),
                (PostGeometry[])built.openings.Clone(),(Vector3[][])built.paths.Clone());
            halls=built.halls;
            holders=new Person[places.Length];
        }

        // Its stops and the ways between them, once somebody has to walk or look around inside.
        void Connect()
        {
            if (connected) return;
            Settle();
            connected=true;
            var built=City.Joined();
            (stopped,marked,links,coursed)=(built.stopped,(int[][])built.marked.Clone(),built.links,new (int[],float[])[built.stopped.Length]);
            (pieces,middles,beside,floored,climbs)=(built.pieces,built.middles,built.beside,built.floored,built.climbs);
            (covered,corners,aside)=(built.covered,built.corners,built.aside);
            (overlooked,searched)=(new FloorSet[middles.Length],new FloorSet[middles.Length]);
        }
    }
}
