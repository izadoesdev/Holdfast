using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Works { Trench, ForwardBase, Clinic, Fortify, Bunker, MGNest, Sandbags, Wire, TankTraps, Depot, Relay, Bunkhouse, Outpost, Barrier, Helipad }

    // Who can put it up without an excavator.
    internal enum Builders { None, Engineers, Anybody }

    // One row for everything that can be built. Whoever needs to know something about a building asks its row and never its
    // name, so a new one is one row and its model. Lines follow a dragged path. Earthworks take time even when supplies are free.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class Blueprint
    {
        public readonly Works Type;
        public readonly string Name, Description;
        public string Model { get; private set; }
        // Its sign on the map and at the pointer.
        public string Icon { get; private set; }
        // Its card and its sign in the strips, like a unit's.
        internal int Picture { get; private set; }
        internal int Insignia { get; private set; }
        // Anything but a base and the services around it.
        public bool Defence => !Base && !Support;
        public bool Line { get; private set; }
        // Supplies (per metre for lines), personnel taken from the pool.
        public int Cost { get; private set; }
        public int Staff { get; private set; }
        // What one site takes, or one metre of a line: cubic metres for the bucket, hours of one man for the rest,
        // the metres to get along, and how many men the excavator replaces at that rest.
        internal float Earth { get; private set; }
        internal float ManHours { get; private set; }
        internal float Way { get; private set; }
        internal float Driver { get; private set; }=1;
        internal Builders ByHand { get; private set; }
        // Anybody on foot can dig and can lay bags and wire. Steel takes engineers, and the other buildings the excavator.
        internal bool CanLead(Role role) => Profile.Roster[(int)role] is var lead && (lead.Excavates || ByHand switch
        {
            Builders.Anybody=>lead.Human,
            Builders.Engineers=>lead.EngineeringTools,
            _=>false
        });
        // What people at work on it are seen doing.
        internal Labour Labour { get; private set; }=Labour.Build;
        // Model metres before rotation, shared by construction, cover and the finished site.
        internal Vector2 ModelSize => new(Width,Depth);
        internal const float Gap=1.2f;
        internal float Edge(int face) => ((face&1)==0 ? Depth : Width)*.5f;
        // Leave a trench lane beside the initial compound for arrivals and turning trucks.
        internal float MainApron => Width*.5f+Of(Works.Trench).Radius;

        // Separate an accessory from the rotated plot along the nearest edge.
        internal Vector2 Clearance(float yaw,Vector2 offset,Vector2 axis,Vector2 half,float gap)
        {
            var right=Footprint.ToWorld(Vector2.right,Vector2.zero,yaw);
            float apart=Routes.Gap(ModelSize*.5f,right,half,axis,offset,out var normal);
            if (apart>=gap) return default;
            return normal*(Mathf.Sign(Vector2.Dot(offset,normal))*(gap-apart));
        }
        public float Width { get; private set; }
        public float Depth { get; private set; }
        public float Radius { get; private set; }
        internal int Beds { get; private set; }
        internal int StockGoal { get; private set; }
        // Goes up on open ground. The others are done to a building that stands.
        public bool Placeable { get; private set; }=true;
        // A service for the units around it.
        internal bool Support { get; private set; }
        // It has a staff of medics, keeps a record of every patient and treats faster. A base keeps patients as well, and
        // an outpost only gives aid.
        internal bool Medical { get; private set; }
        internal bool TakesPatients => Base || Medical;
        public bool ProvidesCare => TakesPatients || Ring;
        // A squad holds it from posts of its own: a gun behind a slit, or a ring of trench.
        public bool Garrison => Gun || Ring;
        internal bool Removable => Garrison || Support && !Pad;
        internal bool Gun { get; private set; }
        internal bool Ring { get; private set; }
        // Its outline on the ground: the ring of a post, or the four corners of its plot.
        internal int Corners => Ring ? Skirmish.PostRingSides : 4;
        internal Vector2 Corner(int i,Vector2 at,float yaw) => Ring ? Skirmish.PostRingPoint(at,yaw,i) :
            Footprint.ToWorld(new Vector2((i==1 || i==2 ? .5f:-.5f)*Width,(i>=2 ? .5f:-.5f)*Depth),at,yaw);
        internal bool Roofed { get; private set; }
        // Where the gun's muzzle is on the model: metres in front of the middle, and above the ground.
        internal Vector2 Muzzle { get; private set; }
        // How high it stands, and how far its deck lies above the ground.
        internal float Height { get; private set; }=5.3f;
        internal float Floor { get; private set; }
        // Trenches run out from it.
        internal bool Hub => Base || Ring;
        // A base of its own: units gather here and a supply road leads to it.
        internal bool Base { get; private set; }
        // The ground around it that a side holds with it.
        internal int BaseReach { get; private set; }
        internal int RadioReach { get; private set; }
        internal bool MendsVehicles { get; private set; }
        // It repairs vehicles, or takes squads in. A commander may only count on the stock and the places he has word of.
        internal bool Serves(bool repair) => repair ? MendsVehicles : Hub || Beds>0;
        // Aircraft land on it, and its service bay stands beside it.
        internal bool Pad { get; private set; }
        // A house can be fitted out as one.
        public bool Adaptable => Support && !Pad;
        // Or this work can be made into it.
        internal Works? UpgradeOf { get; private set; }
        internal string ConversionLabel { get; private set; }
        internal bool CanRefit => Adaptable || UpgradeOf!=null;
        public int ConversionCost => !Placeable ? Cost : UpgradeOf is Works from ? Cost-Of(from).Cost : (Cost+1)/2;
        internal int ConversionStaff => Adaptable ? 1 : 0;

        Blueprint(Works type,string name,string description) => (Type,Name,Description,Model)=(type,name,description,type.ToString());

        void Finish()
        {
            if (Line) Way=1;
            Radius=Line ? Width*.5f : .5f*Mathf.Sqrt(Width*Width+Depth*Depth);
            ConversionLabel=Adaptable ? "Fit out "+Name : Name+" upgrade";
            models.TryAdd(Model,this);
        }

        public static Blueprint Of(Works type) => Catalog[(int)type];

        static readonly Dictionary<string,Blueprint> models=new(System.StringComparer.Ordinal);
        static Blueprint()
        {
            foreach (Works type in System.Enum.GetValues(typeof(Works)))
            {
                if ((int)type>=Catalog.Length || Of(type) is var plan && (plan.Type!=type || plan.Icon==null || plan.Picture==0 || plan.Insignia==0))
                    throw new System.InvalidOperationException(type+" has no row in its place, or one without icon, picture and map sign");
                Of(type).Finish();
            }
            PadBay.Finish();
        }

        internal static Blueprint OfModel(string model) =>
            model!=null && models.TryGetValue(model,out var plan) ? plan : null;

        // The Free Towns have a base and services of their own.
        internal static string ModelFor(string name,Faction faction) =>
            faction==Faction.FreeTowns && OfModel(name) is { Defence:false, Pad:false } ? "Free"+name : name;

        // Two armies share the tent and the outpost's deck and put a roof of their own over them.
        internal static string Fallen(string model,Faction faction) =>
            faction!=Faction.Union ? ModelFor(model,faction) : OfModel(model)?.Hub==true ? "Union"+model : model;

        // The whole of it: a site, a line that long, or what is missing on a building that stands already.
        internal (float earth,float manHours,float way) Effort(float length,Structure host)
        {
            if (!Placeable)
                // Bags around a house, or the share that was shot away from a work.
                return host.Walled ? (0,host.Shell.Bags/Laws.BagRate,0) : OfModel(host.Model).Share(1-host.Integrity);
            if (host!=null && UpgradeOf is Works from) return (Earth,ManHours-Of(from).ManHours,0);
            // A house already has walls and a roof. What that saves is set by eye.
            return Share(host!=null ? .55f : Line ? Mathf.Max(1,length) : 1);
        }

        (float earth,float manHours,float way) Share(float part) => (Earth*part,ManHours*part,Way*part);

        // A base's front: two sandbag walls as wide as the base with room for a squad behind. A vehicle, a squad in line
        // or a trench can leave between them. Metres to either side of the middle, and ahead of it.
        internal const float FrontGap=2.5f, FrontEnd=6, FrontAhead=6.5f;
        const float FrontRun=2*(FrontEnd-FrontGap), WallBags=35.1f;
        const int WallPrice=2;

        const float PostRing=2*Mathf.PI*Skirmish.PostRadius;

        // The buildings count what their models show at full size, as an army puts it up. The base's wall is 409 real
        // bags and its front as many as any wall of that length, the bunkhouse's floor six slabs.
        public static readonly Blueprint[] Catalog =
        {
            new(Works.Trench,"Trench","Drag a line. The selected squad or your digger digs it. It costs nothing.")
                { Model="Cut", Line=true, Width=3.3f, Earth=Battlefield.TrenchEarth, Icon="trench", Picture=24, Insignia=41, ByHand=Builders.Anybody, Labour=Labour.Dig },
            new(Works.ForwardBase,"Forward base","New units can start here instead of at HQ. Trucks supply it, and your radio reaches farther.")
                { Model="Command", Cost=291+(int)FrontRun*WallPrice, Staff=4, Width=12, Depth=10, StockGoal=720, Icon="hq", Picture=25, Insignia=10,
                  Base=true, BaseReach=50, RadioReach=52, MendsVehicles=true,
                  ManHours=35.4f*Laws.TentHours+Laws.StoveHours+
                      Laws.MastHours+Laws.LampHours+Laws.GeneratorHours+4*Laws.LiftHours+(409+FrontRun*WallBags)/Laws.BagRate },
            new(Works.Clinic,"Medbay","Heals wounded soldiers. Request medics to carry them here.")
                { Cost=110, Staff=2, Width=9, Depth=7, Icon="pulse", Picture=26, Insignia=2, Support=true, Medical=true,
                  ManHours=30.7f*Laws.TentHours+Laws.StoveHours+Laws.LampHours+Laws.GeneratorHours+Laws.LiftHours },
            new(Works.Fortify,"Fortify","Reinforce a building with sandbags.")
                { Model="Frame", Placeable=false, Cost=Structure.Price, Icon="hammer", Picture=27, Insignia=3, ByHand=Builders.Anybody, Labour=Labour.Bags },
            new(Works.Bunker,"Bunker","Room for five under a roof. The gun can't turn as far as in an open nest. A squad can build it.")
                { Gun=true, Roofed=true, Muzzle=new(1.84f,.78f), Height=1.9f, Floor=-1, UpgradeOf=Works.MGNest, Cost=140, Width=5, Depth=4, Icon="bunker", Picture=31, Insignia=36, Earth=5.7f, ManHours=24, ByHand=Builders.Anybody },
            new(Works.MGNest,"MG nest","Room for three, with a machine gun that covers a wide area. A squad can build it.")
                { Gun=true, Muzzle=new(1.85f,1.295f), Height=1.6f, Cost=80, Width=3.5f, Depth=3.5f, Icon="nest", Picture=32, Insignia=37,
                  ManHours=224/Laws.BagRate, ByHand=Builders.Anybody, Labour=Labour.Bags },
            new(Works.Sandbags,"Sandbag wall","Cover from both sides. A squad can build it. Heavy shells break it.")
                { Line=true, Cost=WallPrice, Width=2, Icon="bags", Picture=33, Insignia=38, ManHours=WallBags/Laws.BagRate, ByHand=Builders.Anybody, Labour=Labour.Bags },
            new(Works.Wire,"Wire","Stops soldiers, not vehicles. A squad can lay it.")
                { Line=true, Cost=1, Width=1.6f, Icon="wire", Picture=34, Insignia=39, ManHours=.1f, ByHand=Builders.Anybody, Labour=Labour.Wire },
            new(Works.TankTraps,"Tank traps","Steel crosses that stop vehicles. Soldiers can walk through.")
                { Line=true, Cost=5, Width=2.4f, Icon="traps", Picture=35, Insignia=40, ManHours=.2f, Driver=12, ByHand=Builders.Engineers },
            new(Works.Depot,"Supply depot","Stores ammunition. Supply trucks refill here.")
                { Cost=130, Staff=2, Width=10, Depth=8, StockGoal=480, Icon="depot", Picture=36, Insignia=11, Support=true, BaseReach=28, MendsVehicles=true,
                  ManHours=12*Laws.FuelHours+Laws.LampHours+Laws.GeneratorHours+6*Laws.LiftHours },
            new(Works.Relay,"Radio station","Hears enemy orders nearby. Speeds up orders and reports for nearby units.")
                { Cost=95, Staff=1, Width=6, Depth=5, Icon="radio", Picture=37, Insignia=27, Support=true, RadioReach=65,
                  ManHours=Laws.MastHours+Laws.LinkHours+Laws.GeneratorHours+4*Laws.LiftHours },
            new(Works.Bunkhouse,"Bunkhouse","More recruits with every truck. Squads get replacements here.")
                { Cost=120, Staff=2, Width=9, Depth=6, Beds=8, Icon="bunk", Picture=38, Insignia=8, Support=true,
                  ManHours=46*Laws.HutHours+6*Laws.LiftHours },
            new(Works.Outpost,"Outpost","A round trench for twelve, with first aid and ammunition. A squad can dig it. You send the soldiers yourself.")
                { Cost=135, Width=11, Depth=11, StockGoal=240, Icon="post", Picture=31, Insignia=7, Ring=true, Height=4, BaseReach=28,
                  Earth=PostRing*Battlefield.TrenchEarth, Way=PostRing, ByHand=Builders.Anybody, Labour=Labour.Dig },
            new(Works.Barrier,"Earth barrier","Wire baskets filled with earth. They stop tank and mortar shells. A squad can build it.")
                { Line=true, Cost=5, Width=2, Icon="barrier", Picture=52, Insignia=59, Earth=1.293f, ManHours=1/15f, ByHand=Builders.Anybody, Labour=Labour.Dig },
            new(Works.Helipad,"Helipad","Helicopters land here for fuel, ammunition and repairs.")
                { Cost=225, Staff=3, Width=Landing.PadWidth, Depth=Landing.PadWidth, StockGoal=480, Icon="helipad", Picture=54, Insignia=98,
                  Support=true, Pad=true, ByHand=Builders.Engineers,
                  Earth=Landing.PadWidth*Landing.PadWidth*Landing.PadBed, ManHours=Landing.PadWidth*Landing.PadWidth/Laws.MatRate }
        };

        // Part of a single pad order. Only the service bay blocks traffic.
        internal static readonly Blueprint PadBay=new(Works.Helipad,"Service bay",null)
            { Model="HelipadBay", Width=6, Depth=12, Support=true, Pad=true };
    }

    // Finished work stays with the place. Whoever is there goes on with it, as fast as they are many.
    public abstract class Workplace
    {
        // The share that is done, from 0 to 1.
        internal double Completed;
        public float Done { get => (float)Completed; set => Completed=value; }
        public float Progress => Mathf.Min(1,Done);
        // One tick of work by people who would need so long for all of it. True once it is done.
        internal bool Advance(double crewSeconds) => Advance(ref Completed,crewSeconds);
        internal static bool Advance(ref double completed,double crewSeconds)
        {
            completed+=1/(crewSeconds*Production.TicksPerSecond);
            return (float)completed>=1;
        }
        internal int SecondsLeft(double crewSeconds) =>
            (int)System.Math.Ceiling(System.Math.Max(0,1-Completed)*crewSeconds);
        internal int Unspent(int paid) => Mathf.FloorToInt(paid*(1-Progress));
        // The game calls it by this name and says these words wherever it shows it.
        internal abstract string Name { get; }
        internal const string Unfinished="Unfinished ", GoOn="Another crew can go on", Taken="Another crew is at work here";
        internal string Left => Unfinished+Name+" / "+GoOn;
    }

    // One stretch of a trench, in metres along its line. Whoever digs it opens it from its near end.
    internal sealed class Face
    {
        internal float From, To;
        // As far as it is cut to the full depth, and how many layers of the next metre are out.
        internal float Open;
        internal int Layer;
        // As far as the ground is broken.
        internal float Broken => Layer>0 ? Mathf.Min(To,Open+1) : Open;
        // What was dug here, as a share of the whole line.
        internal double Share;
        internal Person Hand;
        internal bool Contested;
        internal int RetryAt;
        // The earth his hands move here in this tick, against the others' at the same trench.
        internal float Rate;
    }

    // The resolved preview is the ordered path, including each corner.
    public sealed class Assignment : Workplace
    {
        internal int Ticket;
        public Works Type;
        public PostRoster Watch { get; internal set; } = PostRoster.Empty;
        public int Side = 1;
        public Vector2 Start, End;
        public readonly List<Vector2> Path = new List<Vector2>();
        public int Paid, Staff, Dug;
        internal int StaffNeeded => Building==null ? Plan.Staff : Plan.ConversionStaff;
        public bool Contested { get; internal set; }
        // Its supplies and people are there. Until then the crew waits at the site.
        internal bool Funded;
        // This helipad was ordered together with a helicopter.
        internal bool ForAircraft;
        public bool Stalled => Contested || !Funded;
        internal int ResumeAt;
        // The last tick an excavator held the front of a trench: from its first bucket for as long as it stays there.
        internal int Fronted=-1;
        // The stretches of a trench, from its start to its end, once somebody is to dig it.
        internal readonly List<Face> Faces=new();
        // Every cut made for it, in the order it was dug.
        internal readonly List<(float from,float to,int cut)> Spits=new();
        [LanLocal("Its place in the pattern, derived from the ordered cuts")]
        internal TrenchBanks.Look? Origin;
        // The selected squad or queued excavator. It starts once its earlier work is done.
        internal Section Builders;
        internal int BuildersSent=int.MinValue/2;
        // Who is at work here now: cubic metres in the buckets, the hands their drivers are worth and everybody else's.
        internal float Bucket, Drivers, Hands;
        internal int RetryAt;
        internal bool RoadWatched;
        // Where its excavator stood and couldn't work from. Forgotten once there is no other place left to try.
        internal readonly List<Vector2> Tried=new();
        public bool Excavating { get; internal set; }
        public int Helpers { get; internal set; }
        public float Length, Yaw;
        public Structure Building;
        public bool Conversion => Building!=null && Plan.Adaptable;
        internal bool Hardening => Building!=null && Plan.UpgradeOf!=null;
        internal override string Name => Building!=null && Plan.CanRefit ? Plan.ConversionLabel : Plan.Name;
        internal int LastWorkTick=-1;
        public Blueprint Plan => Blueprint.Of(Type);
        public bool Line => Plan.Line;
        // Cancelling the site includes unfinished automatic access. Cancelling
        // just the access leaves the independently buildable site in place.
        internal Assignment Access, AccessFor;
        internal Site Front; // The base whose front walls wait for this trench.
        public int CancellationRefund => (Funded ? Unspent(Paid) : 0)+(Access?.CancellationRefund ?? 0);
        // How far along the line the work has got, and its advancing face. A trench goes on where its first gap is.
        public float Metres => !Line ? 0 : Faces.Count==0 ? Progress*Length : FirstFace is Face face ? face.From+Dig(face) : Length;
        internal Face FirstFace
        {
            get
            {
                foreach (var face in Faces) if (!Finished(face)) return face;
                return null;
            }
        }
        internal Face FaceOf(Person hand)
        {
            foreach (var face in Faces) if (face.Hand==hand) return face;
            return null;
        }
        float Part(Face face) => (face.To-face.From)/Length;
        internal bool Finished(Face face) => (float)face.Share>=Part(face);
        // The metres dug on one stretch.
        internal float Dig(Face face) => Mathf.Min(Part(face),(float)face.Share)*Length;
        // Digs on there and gives back what the stretch had no more use for.
        internal double Dig(Face face,double share)
        {
            face.Share+=share;
            if (!Finished(face)) return 0;
            double spare=System.Math.Max(0,face.Share-Part(face));
            face.Share=Part(face);
            return spare;
        }
        // Bags go up on every course at once, over a stretch with the face in its middle. The wall is drawn rising along it.
        internal const float BagFrontage=6;
        // So many hands stand along that stretch, a metre to each. This is where they begin.
        internal int Stretch(int hands) => Mathf.FloorToInt(Mathf.Clamp(Metres-.5f*hands,0,Mathf.Max(0,Length-hands)));
        // How far along the line one of them works. When the stretch moves on, the hindmost goes round to the front and
        // the others stay where they are.
        internal float Stand(int hand,int hands)
        {
            if (Length<=hands) return (hand+.5f)*Length/hands;
            int from=Stretch(hands);
            return from+(hand-from%hands+hands)%hands+.5f;
        }
        // A solid wall's collision advances in half-metre steps.
        internal float Laid;
        public float VisibleMetres => Battlefield.Solid(Type) ? Laid : Metres;
        public Vector2 Focus => Line ? Along(Metres+.5f) : Start;

        public Vector2 Along(float metres)
        {
            for (int i = 1; i < Path.Count; ++i)
            {
                float leg = (Path[i]-Path[i-1]).magnitude;
                if (metres <= leg) return Vector2.Lerp(Path[i-1],Path[i],leg > 0 ? metres/leg : 0);
                metres -= leg;
            }
            return Path.Count > 0 ? Path[Path.Count-1] : Start;
        }

        // How far along the line a point on it lies.
        internal float At(Vector2 p)
        {
            float best=float.MaxValue, at=0, walked=0;
            for (int i=1;i<Path.Count;i++)
            {
                var q=Battlefield.NearestOnLine(p,Path[i-1],Path[i]);
                float d=(q-p).sqrMagnitude;
                if (d<best) (best,at)=(d,walked+(q-Path[i-1]).magnitude);
                walked+=(Path[i]-Path[i-1]).magnitude;
            }
            return at;
        }

        // Distance from a point to the work: the line, or the building's footprint.
        public float Away(Vector2 p) => Away(p,out _);

        // The same from what is still to be dug.
        internal float AwayFromRest(Vector2 p)
        {
            if (Faces.Count==0) return Away(p);
            float best=float.MaxValue;
            foreach (var face in Faces)
                if (!Finished(face)) best=Mathf.Min(best,Away(p,out _,face.Open,face.To));
            return best;
        }

        // And the point of a line to face or step away from.
        internal float Away(Vector2 p,out Vector2 nearest,float skip=0,float until=float.MaxValue)
        {
            nearest=Start;
            if (Line)
            {
                float best=float.MaxValue;
                for (int i=1;i<Path.Count;i++)
                {
                    var a=Path[i-1];
                    var b=Path[i];
                    float leg=Vector2.Distance(a,b);
                    if (until<=0) break;
                    if (until<leg) b=Vector2.Lerp(a,b,until/leg);
                    until-=leg;
                    if (skip>0)
                    {
                        if (skip>=leg) { skip-=leg; continue; }
                        a=Vector2.Lerp(a,Path[i],skip/leg);
                        skip=0;
                    }
                    var q=Battlefield.NearestOnLine(p,a,b);
                    float d=(q-p).sqrMagnitude;
                    if (d<best) { best=d; nearest=q; }
                }
                return Mathf.Sqrt(best);
            }
            if (Building!=null && !Hardening || Plan.Width <= 0) return (p-Start).magnitude;
            var local = Footprint.ToLocal(p,Start,Yaw);
            float dx = Mathf.Max(0,Mathf.Abs(local.x)-Plan.Width*.5f), dz = Mathf.Max(0,Mathf.Abs(local.y)-Plan.Depth*.5f);
            return Mathf.Sqrt(dx*dx+dz*dz);
        }

        internal static float PathLength(List<Vector2> path)
        {
            float length=0;
            for (int i=1;i<path.Count;i++) length+=(path[i]-path[i-1]).magnitude;
            return length;
        }

        // A machine begins a line at the end it comes to first and drives on along it. From the far one it would have to turn
        // right about. Not once somebody has dug there or has his stretch.
        internal bool BeginNear(Vector2 machine)
        {
            if (!Line || Done>0 || Faces.Count>0 || (End-machine).sqrMagnitude>=(Start-machine).sqrMagnitude) return false;
            Path.Reverse();
            Measure();
            return true;
        }

        public void Measure()
        {
            Length = PathLength(Path);
            if (Path.Count > 0) { Start = Path[0]; End = Path[Path.Count-1]; }
        }
    }
}
