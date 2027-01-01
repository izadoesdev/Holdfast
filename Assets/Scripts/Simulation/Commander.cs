using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Directive { Move, Garrison, Build, Line, Recruit, ExpandFleet, Base, Refit, Board, Unload, Cancel, Capture, Smoke, Suppress, Run, Occupy, CallAir, Repair, Tow, Illuminate, Engage, Stock }

    // How the resident commander went about an operation: an advance to one
    // of its own checkpoints, or against an enemy objective by a direct
    // advance, fire and flank, or a fight met on the way.
    public enum Approach { Stop, Advance, Flank, Contest }

    // One operation as the commander itself saw it: when, how, from which
    // side of the objective, with what, and what its own reports said came of it.
    public sealed class Operation
    {
        public int Start, End, Key, Groups, Committed, Left;
        public Approach Kind;
        // Axis: where it formed up or opened fire from; Main: where the main
        // effort went in (the flank group's way for fire and flank).
        public Vector2 Objective, Axis, Main;
        public bool Armour, AntiArmor, Failed;
    }

    public struct Direction
    {
        public Directive Kind;
        internal MovePurpose Purpose;
        internal bool? Evade;
        // Building: also the roster number of the vehicle to board, the key of whom to attack, and the ticket of the job to call off.
        public int Group, Building;
        public Vector2 Point;
        public string Reason;
        public Works Type;
        internal Profile Stats;
        public Role Role => Stats?.Family ?? default;
        public float Yaw;
        public List<Vector2> Path;
        // Which way it faces once there. Zero leaves it as it arrived.
        internal Vector2 Front;
        // The place an attack goes in for.
        internal Vector2 Entry;
        // The vehicle they are sent after, where it was last reported.
        internal Sighting? Quarry;
        // People ride along. They get out where it is going, or on a leg of the way there only if somebody shoots at them.
        internal bool Carries, Passing;

        public Direction(int group, Vector2 point, string reason, int building = -1, Vector2 front = default)
            : this(building>=0 ? Directive.Garrison : Directive.Move,group,reason,point,building) => Front=front;

        Direction(Directive kind,int group,string reason,Vector2 point=default,int building=-1) : this()
        {
            Kind=kind;
            Group=group;
            Reason=reason;
            Point=point;
            Building=building;
        }

        // Pausing at our last report means brake when the order arrives.
        internal Intent MoveIntent(Group g) => Purpose==MovePurpose.Other && Front==Vector2.zero && Point==g.Position
            ? Intent.SupplyWait : Intent.Move;

        internal static Direction Attack(int group,Vector2 point) => new(group,point,"Attack") { Purpose=MovePurpose.Attack, Entry=point };
        internal static Direction DefendBase(int group,Vector2 point) => new(group,point,"Defend the base") { Purpose=MovePurpose.DefendBase };
        internal static Direction Board(int group,int vehicle) => new(Directive.Board,group,"Board",building:vehicle);
        internal static Direction Unload(int vehicle) => new(Directive.Unload,vehicle,"Unload");
        internal static Direction Capture(int group,Vector2 hull) => new(Directive.Capture,group,"Secure vehicle",hull);
        internal static Direction Recover(int group,Group hull,bool tow) =>
            new(tow ? Directive.Tow : Directive.Repair,group,(tow ? "Tow " : "Repair ")+hull.Call,hull.Position,hull.Id);
        internal static Direction Smoke(int group,Vector2 at) => new(Directive.Smoke,group,"Screen advance",at);
        internal static Direction Illuminate(int group,Vector2 at) => new(Directive.Illuminate,group,"Light the contact",at);
        internal static Direction Engage(int group,in Sighting seen) => new(Directive.Engage,group,Commander.EngageArmour,seen.Position,seen.Key);
        internal static Direction Suppress(int group,Vector2 at) => new(Directive.Suppress,group,"Cover advance",at);
        internal static Direction Occupy(int group,Vector2 at) => new(Directive.Occupy,group,"Occupy trench",at);
        internal static Direction Run(int group,Vector2 at) => new(Directive.Run,group,"Run",at);

        static readonly string[] buildNames=new string[Blueprint.Catalog.Length], lineNames=new string[Blueprint.Catalog.Length];

        public static Direction Build(Works type, Vector2 near, float yaw) =>
            new(Directive.Build,-1,buildNames[(int)type]??="Build "+Blueprint.Of(type).Name.ToLowerInvariant(),near) { Type=type, Yaw=yaw };
        internal static Direction Refit(Works type,Structure house) =>
            new(Directive.Refit,-1,Blueprint.Of(type).Name,house.Center,house.Id) { Type=type };
        internal static Direction Cancel(Assignment job) =>
            new(Directive.Cancel,-1,"Call off "+job.Plan.Name.ToLowerInvariant(),job.Start,job.Ticket) { Type=job.Type };
        public static Direction Line(Works type, List<Vector2> path) =>
            new(Directive.Line,-1,lineNames[(int)type]??="Lay "+Blueprint.Of(type).Name.ToLowerInvariant(),path[0]) { Type=type, Path=path };
        internal static Direction Recruit(Profile stats) => new(Directive.Recruit,-1,"Recruit") { Stats=stats };
        internal static Direction CallAir(Vector2 at) => new(Directive.CallAir,-1,"Call air support",at);
        public static Direction Fleet() => new(Directive.ExpandFleet,-1,"Expand convoy") { Stats=Profile.Roster[(int)Role.Hauler] };
        public static Direction Base(int index) => new(Directive.Base,-1,"Select FOB",building:index);
        // One truck load for a post that runs low.
        internal static Direction Stock(int site) => new(Directive.Stock,-1,"Stock outpost",building:site);
    }

    // The resident force's commander. It plans from its own command post, its own
    // stock, buildings and works, the public map, and the company buildings its
    // people have seen. It never reads the company's units or plans.
    public sealed partial class Commander
    {
        internal enum Habit { Voss, Haddad, Nadir, Vale }
        internal Habit Style;
        internal static Habit DrawHabit(int seed,int turn) =>
            (Habit)((PersonalKit.MixKey(unchecked((uint)seed))+(uint)turn)&3);
        internal string Name => NameOf(Style);
        // Where a habit changes what its commander does. Elsewhere only his name is given: flanks go round a base,
        // escorts need a town to hold and the central crossing is one town of several.
        internal static bool Shows(Habit style,BattleMode mode) => style switch
        {
            Habit.Haddad => mode==BattleMode.Conquest,
            Habit.Voss => mode!=BattleMode.Conquest,
            Habit.Vale => mode==BattleMode.TownControl,
            _ => true
        };
        internal static string NameOf(Habit style) => style switch
        {
            Habit.Voss => "Mara Voss", Habit.Haddad => "Samir Haddad",
            Habit.Nadir => "Leila Nadir", _ => "Tomas Vale"
        };

        // One extra quarter of the relevant work in a close choice. Never changes the quote or the odds.
        const float Preference=1f/Town.BlockCount;

        readonly List<Vector2> trenches=new();
        internal const float TrenchSpan=12;
        bool TownUpkeep => !SupportOnly && towns.Count>0;

        readonly Force own;
        readonly IReadOnlyList<Structure> buildings;
        // Public terrain only: heights, buildings, hedges and what blocks the way.
        readonly Battlefield map;
        readonly Vector2 home, ahead, side;
        [LanLocal("Follows from the district survey")] readonly Vector2 middle;
        // Where people step out of the yard: ground they can walk to is reached from here.
        readonly Vector2 gate;
        // Where the armies start is public. `seat` is our yard there, and our road leads to the one of `rival`.
        Vale layout => map.Layout;
        readonly int seat;
        int rival;
        internal Vector2 OpponentYard => layout.homes[rival];
        readonly float facing;
        readonly Dictionary<int,int> claimed=new();
        readonly HashSet<Role> posted=new();
        int nextService, fieldPatients, fieldShortages, nextExpansion;
        enum Placing { Approach, HomePost, Forward, Service, Post, Clinic }
        Placing placing;
        int fortifying=-1;
        internal Town Fortifying => fortifying<0 ? null : towns[fortifying];
        readonly List<Group> available = new List<Group>(), answering=new(), armour = new List<Group>();
        readonly List<Vector2> patrol=new();
        // The commander's terrain is immutable. Keep only the most recent
        // objective's nine public-map samples; rescore reports on each visit.
        readonly List<(float angle,float terrain,Vector2 at)> approachesOnMap=new(9);
        (Vector2 objective,Vector2 from) sampled;
        bool approachDug, homePost;
        int retryConstruction, failedBuilds, plotUntil;
        readonly int[] purchaseAfter=new int[Profile.Roster.Length];
        // What it keeps its stores back for although they would pay for a squad: a role, the convoy after the last one, or nothing.
        int saving=-1;
        Site blockedArmourExit;
        int retryArmourExit;
        readonly int[] roster=new int[Profile.Roster.Length];
        readonly List<Group> escorted=new(4);
        // What the buyer reckons with for an advance of 250 m.
        internal const string EngageArmour="Engage armour";
        internal const int AdvanceTicks=270*Production.TicksPerSecond;
        readonly Dictionary<int,int> avoidBuildings=new();
        // Site indices are stable. Positive keys are reported bases, negative
        // keys our own sites (both one-based); zero is a public map visit.
        readonly List<(int key,int retry)> failures=new();
        int objectiveKey, nextVisit;
        // Checkpoints are measured from our yard, not from whichever group
        // last reported. A late roll call cannot undo a completed stop.
        // Two lie on the road. The last is one of the two flanks of the enemy's yard, beside the road: on it
        // he has his own first stop.
        readonly Vector2[] stops=new Vector2[3], flanks=new Vector2[2];
        [LanLocal("The road they lie on, from the map and the stops above.")]
        Passage way;
        internal int Secured { get; set; }
        // How often he was thrown back on the way to the next stop.
        internal int stopRetries;
        int buildRetry, musterBy=-1, nextDiversion;
        Vector2 Frontier => Secured==0 ? home : stops[Secured-1];
        // Where everybody comes together for the next attack.
        internal Vector2 Gathering => Secured==0 ? home+ahead*36 : Frontier;
        internal bool Committed(int id) => attack.Squads.Exists(g=>g.Id==id);
        // Those of the attack who are free for an order.
        List<Group> Attackers => available.FindAll(attack.Squads.Contains);
        // Crew reviews also run between field decisions. An earlier dispatch
        // can already have taken the other section off the flag.
        internal bool CanSpare(Group g,CommandPost reports,int tick,Structure post) =>
            !Committed(g.Id) && !Notes(g).Recovering.HasValue && (AtHome(post.Center) || !guards.Contains(g)) && (towns.Count==0 ||
                CanRelieve(g,tick) && !g.Contact && !g.RecentFire(tick) &&
                (!avoidBuildings.TryGetValue(post.Id,out int until) || tick>=until) &&
                !UnrelievedPost(g,reports,tick,post).HasValue);
        const float CheckpointRadius=17;
        readonly HashSet<int> visitedStructures=new();
        const float TurnArrivalSquared=15*15;
        // The last stop before they go in. From here on a rifle hits a man on his feet more often than it misses him.
        internal static readonly float CloseReach=Laws.RangeFor(Weapon.Rifle,Stance.Stand,.5f);
        // Where the attack comes together out of the enemy's reach.
        Vector2 assembly;
        internal Attack attack=new();
        // Anti-armour teams going with the attack.
        readonly List<Group> hunters=new();

        // The commander's own record of its operations, newest last: the
        // main one under way (`current`) and a fight met on its way (`met`).
        internal readonly List<Operation> Operations=new(64);
        int current=-1, met=-1;
        internal readonly Picture picture;
        CommandPost desk { get => picture.Desk; set => picture.Desk=value; }
        int now { get => picture.Now; set => picture.Now=value; }

        int Open(Approach kind,Vector2 target,Vector2 from)
        {
            if (Operations.Count==64)
            {
                Operations.RemoveAt(0);
                --current;
                --met;
            }
            var op=new Operation { Start=now, End=-1, Kind=kind, Objective=target, Axis=from, Main=from, Key=objectiveKey, Armour=armour.Count>0 };
            foreach (var g in attack.Squads)
            {
                ++op.Groups;
                op.Committed+=Strength(g);
                op.AntiArmor|=LauncherReady(g);
            }
            op.Left=op.Committed;
            Operations.Add(op);
            return Operations.Count-1;
        }

        void Close(ref int index,bool failed)
        {
            if (index<0) return;
            var op=Operations[index];
            op.Left=0;
            foreach (var g in desk.Units)
                if (attack.Committed.Contains(g.Id)) op.Left+=Strength(g);
            op.End=now;
            op.Failed=failed;
            index=-1;
        }

        // The last stretch of an attack on a base, inside rifle range of it.
        bool Storming => (objectiveKey!=0 || attack.Stop) && !attack.Diversion.HasValue && (attack.Attacking>=0 ||
            (attack.Flanking ? attack.Phase>0 : attack.Released>=0 && !attack.Rally.HasValue && attack.InRange(objective)));

        // He stands round the objective or in the attack's way, so he fights there and marches nowhere.
        bool Facing(Vector2 at) => Skirmish.At(at,objective) || attack.InRange(at);

        // Where a unit stands or is on its way to, as its headquarters has it.
        static Vector2 Goal(Group g) => g.EnRoute || g.Pending ? g.Destination : g.Position;

        // The ally's men who go for the same place.
        float Allied(Vector2 at)
        {
            float men=0;
            if (desk.Ally!=null)
                foreach (var g in desk.Ally.Units)
                    if (g.Stats.CanCapture && g.Ready && !g.Safe && g.Party<0 && Skirmish.At(Goal(g),at)) men+=Men(g);
            return men;
        }

        // The one risk the computer takes. It starts no fight for a place with less than one chance in nine, against twice as
        // many, and an attack that has come down to that is given up.
        internal const float Lost=1/9f;

        // An attack that has set out stays together and is given up together. Out in front, what is left of it stands
        // against whoever has shown himself there in the last quarter minute.
        bool Hopeless(int left)
        {
            float ours=left*.5f+Allied(objective), theirs=0;
            foreach (var c in picture.Contacts.Values)
                if (now-c.At<300 && Facing(c.Position)) theirs+=c.Stats.Human ? 1 : Armed(c) ? Laws.GunVehicle : 0;
            foreach (var t in picture.Threats)
                if (t.Site && Skirmish.At(t.At,objective)) theirs+=Laws.Quarter;
            foreach (var g in armour)
                if (!g.EmptyAmmo && (g.Position-objective).sqrMagnitude<200*200) ours+=Laws.GunVehicle;
            return Laws.Odds(ours,theirs)<Lost;
        }

        // On the last stretch nobody stops for his own side's barrage. A crew that picks its own targets ends it when they
        // come close, and would go on for as long as it has rounds if they waited. In about a thousand Conquest games three men
        // were hit by their own shells, and the side that walked on won 279 of 576 and lost 225.
        bool Closing(Group g) => Storming && attack.Squads.Contains(g);

        bool MainYard => objectiveKey>0 && desk.KnownBases.TryGetValue(objectiveKey-1,out var known) && known.main;

        // In how many seconds a squad can set out from the last stop with the others, by how far off it is. One that has yet
        // to answer its radio is a moment behind. Never, if it has something else to do.
        float Due(Group g)
        {
            // By the pace Mustered compares it with.
            float March(Vector2 from) => Vector2.Distance(from,Gathering)/MarchPace(g.Stats);
            // Whoever still sits in a vehicle isn't here before he is out of it, even at the very place.
            if (SeatOf(g) is { } lift)
                return 1+(lift.Leg<=Leg.Board ? RideTime(lift.Meet,lift.Who,lift.Drop,PassengerCount(lift)) : DriveTime(lift.Who,lift.Who.Position,lift.Drop))
                    +March(lift.Drop);
            bool free=available.Contains(g);
            if (!free && !answering.Contains(g) || Notes(g).LightDuty || guards.Contains(g)) return float.PositiveInfinity;
            return !AtMuster(g) ? March(g.Position) : free ? 0 : 1;
        }

        // The chance that so many men take a place from the last stop held, with the guns that can be there in time.
        float Chance(Vector2 at,float men,float wait)
        {
            float theirs=picture.Against(at,Skirmish.ContestRadius,objectiveKey==0 ? 0 : 1), support=0;
            foreach (float delay in escortDelays)
                if (delay<=wait) support+=Laws.GunVehicle;
            // Somewhere on the road each side may meet a vehicle nobody has reported. At their yard only what is known tells.
            if (!MainYard)
            {
                support+=Laws.Unseen(Exposed(at));
                theirs+=Laws.Unseen(-Exposed(at));
            }
            // A tank that covers a base comes first. Only who has beaten it gets to fight for the place.
            int tanks=objectiveKey==0 ? 0 : picture.Threats.FindAll(t=>t.Armour && t.Still && picture.Covers(t,at)).Count;
            float duel=1;
            if (tanks>0)
            {
                int ours=desk.Units.FindAll(g=>LauncherReady(g) && Vector2.Distance(g.Position,at)<Vector2.Distance(Frontier,at)+80).Count;
                foreach (float delay in duelDelays) if (delay<=wait) ++ours;
                duel=Laws.Odds(ours,tanks);
                theirs-=tanks*Laws.GunVehicle;
            }
            return duel*Laws.Odds(Laws.OnTheWay*(men+Allied(at))+support,theirs);
        }

        // The same for the vehicles whose guns can hurt a tank.
        readonly List<float> escortDelays=new(), duelDelays=new();

        // In how many seconds those vehicles can be at a place that are still in the workshop or on order.
        List<float> GunsComing(Vector2 at)
        {
            var seconds=new List<float>();
            foreach (var g in desk.Units)
                if (g.Ready && Hunts(g.Stats) && !g.EmptyAmmo && !g.Disabled && Repairing(g) && !armour.Contains(g))
                {
                    var shop=g.EnRoute ? g.Destination : g.Position;
                    seconds.Add(DriveTime(g,g.Position,shop)+Laws.RepairSetup*Skirmish.Step+
                        (g.Durability-g.Hull)*Laws.RepairSeconds(false,g.CrewSize)+DriveTime(g,shop,at));
                }
            foreach (var order in own.Queue)
            {
                if (order.Fleet || !Hunts(order.Stats) || Force.ReliefCancelled(order) || order.BlockedSince>=0) continue;
                int paid=own.PaidIn(order), ticks=0;
                if (paid<0) continue;
                foreach (var item in own.Queue)
                {
                    if (item.At(order.Source) && !Force.ReliefCancelled(item)) ticks+=item.Left;
                    if (item==order) break;
                }
                seconds.Add(paid+ticks*Skirmish.Step+DriveTime(VehicleLibrary.For(order.Stats,own.Faction),order.Source.Position,at));
            }
            return seconds;

            static bool Hunts(Profile unit) => unit.DirectArmor && !unit.Helicopter && !unit.MountedGun;
        }

        // The one judgement before an attack sets out. No squad goes alone into a fight, and none into one it would give up at once.
        // Then they go, unless the place falls sooner, on average, if they wait for somebody who is on his way here. A try
        // takes the way there and the fight, and one that fails also the time until as many have come up from home.
        bool Mustered()
        {
            float pace=MarchPace(Profile.Roster[(int)Role.Line]);
            float march=Vector2.Distance(Frontier,objective)/pace;
            float way=march+Stand, again=Vector2.Distance(home,Frontier)/pace;
            float With(float wait)
            {
                float men=0;
                foreach (var g in desk.Units) if (Due(g)<=wait) men+=Men(g);
                return Chance(objective,men,wait);
            }
            float Falls(float wait,float chance) => (wait+way+(1-chance)*again)/chance;
            int ready=0;
            bool fit=true;
            foreach (var g in desk.Units)
                if (Due(g)<=0) { ++ready; fit&=CanRelieve(g,now) && !Engaged(g); }
            // One fit squad can look whether the next stop is free as long as nobody of his has been reported anywhere. It
            // looks and fights nobody yet, so it waits for no one.
            bool looks=ready==1 && fit && attack.Stop && picture.Contacts.Count==0;
            // A gun can catch up on the march. Only the rest of its drive costs the squads time.
            escortDelays.Clear();
            duelDelays.Clear();
            foreach (var g in armour) Join(g,g.EmptyAmmo || Stranded(g) ? float.PositiveInfinity : DriveToAttack(g)-march);
            foreach (float coming in GunsComing(objective))
            {
                escortDelays.Add(coming-march);
                duelDelays.Add(coming-march);
            }
            void Join(Group g,float delay)
            {
                escortDelays.Add(delay);
                if (!g.Stats.MountedGun) duelDelays.Add(delay);
            }
            // With a gun beside it a squad isn't alone on the road.
            if (!looks && (ready==0 || ready==1 && !escortDelays.Exists(static delay=>delay<=0))) { musterBy=-1; return false; }
            float chance=With(0);
            if (chance<Lost) { musterBy=-1; return false; }
            // Whoever needs longer than all the way from home is held up somewhere.
            float most=Vector2.Distance(home,Gathering)/pace, wait=0;
            bool Sooner(float delay) => delay>0 && delay<=most && Falls(delay,With(delay))<Falls(0,chance);
            // A base takes one that holds him down in front and one that comes round the side, if there is a second one coming.
            bool single=ready==1 && !attack.Stop;
            if (!looks)
            {
                foreach (var g in desk.Units) if (Due(g) is var due && due>wait && (Sooner(due) || single && due<=most)) wait=due;
                foreach (float delay in escortDelays) if (delay>wait && Sooner(delay)) wait=delay;
            }
            // They wait for whoever was coming when they could first go, as long as he said then. Somebody new is always on the
            // way, and for each of them alone it would pay.
            if (musterBy<0) musterBy=now+(int)(wait*Production.TicksPerSecond);
            if (wait>0 && now<musterBy) return false;
            musterBy=-1;
            return true;
        }

        // At the last stop held, or standing further forward already: nobody comes back to set out again.
        bool AtMuster(Group g) => (g.Position-Frontier).sqrMagnitude<80*80 ||
            !g.EnRoute && (g.Position-objective).sqrMagnitude<(Frontier-objective).sqrMagnitude;

        void Recall()
        {
            // The plan ends on this review, so everyone is called back on it,
            // however recent their last order. A squad sent forward seconds
            // earlier used to miss the recall and walk on alone.
            var point=Secured>0 ? Frontier : home+ahead*30;
            foreach (var g in attack.Squads)
                if (g.AllowsDispatch && !AtOrHeadingTo(g,point))
                    QueueTask(g,new Direction(g.Id,point,"Fall back"));
        }

        void Finish(bool failed)
        {
            if (failed && attack.Stop) ++stopRetries;
            Close(ref met,false);
            Close(ref current,failed);
            if (failed && objectiveKey!=0)
            {
                for (int i=failures.Count-1;i>=0;--i)
                    if (failures[i].key==objectiveKey || failures[i].retry+1800<=now) failures.RemoveAt(i);
                failures.Add((objectiveKey,now+1800));
            }
            attack=new Attack();
        }

        const int PressureMemory=600;
        readonly List<(Sighting seen,bool current)> activeGuns=new();

        // Whoever takes over knows what his desk knows, and goes through it at once. Guns already firing ask him before that.
        internal void TakeOver(CommandPost reports,int tick)
        {
            now=tick;
            desk=reports;
            desk.ReviewPending=true;
            picture.ReadContacts();
            for (int i=0;i<towns.Count;i++) views[i].Report=towns[i].Reported(own.Side,now);
        }

        // The flank of the enemy's yard on whose side he stands. From the road itself, the one he drew.
        int NearFlank => (flanks[1]-Frontier).magnitude+60<(flanks[0]-Frontier).magnitude ? 1 : 0;

        internal Vector2 NextStop()
        {
            // Thrown back on one flank, he tries the other.
            if (Secured==stops.Length-1) return Uncovered(flanks[(NearFlank+stopRetries)%2]);
            var stop=stops[Secured];
            if (stopRetries==0) return Uncovered(stop);

            // Whoever threw him back still stands there. He passes the place out of reach of their machine guns,
            // first on the side of the flank he drew.
            var across=way?.Across(stop,Person.GunRange) ?? Vector2.Perpendicular((OpponentYard-home).normalized);
            if (Vector2.Dot(across,flanks[0]-flanks[1])<0) across=-across;
            var round=across*(stopRetries%2==1 ? Person.GunRange : -Person.GunRange);
            for (int i=0;i<2;++i,round=-round)
            {
                var point=stop+round;
                var at=own.Size.Clamp(point);
                if (!map.Routes.NearestReachable(Frontier,point,Travel.Foot,out at,12)) continue;
                at=Uncovered(at);
                if (!picture.Swept(at) && Recent(at)<=.5f) return at;
            }
            return Uncovered(stop);
        }

        // An outlying base is not permission to jump the whole map.
        bool BeyondStop(Vector2 site) => Secured<stops.Length && Vector2.Distance(home,site)>
            Mathf.Max(110,Vector2.Distance(home,stops[Secured])+20);

        bool Choose()
        {
            float best=float.PositiveInfinity;
            objectiveKey=0;
            bool known=desk.KnownBases.Count>0;
            bool needsStop=false;
            // When stock cannot cover a post, favour shorter trips from the yard.
            float shortage=1-Mathf.Clamp01(own.Supplies/Blueprint.Of(Works.Outpost).Cost);
            // An objective held by reported armour waits for the means to fight it.
            bool armoured=CanFightArmour();
            void Consider(int key,Vector2 point,float priority)
            {
                if (!armoured && picture.CoveringArmour(point,stationary:true)!=null) priority+=120;
                // A recent failure makes another route preferable without ruling out the only objective.
                foreach (var failure in failures)
                {
                    if (failure.key!=key) continue;
                    priority+=24*Mathf.Clamp01(1-(now-failure.retry)/1800f);
                }
                float score=priority+Vector2.Distance(Frontier,point)+shortage*Vector2.Distance(home,point)
                    +picture.Danger(point)*12+16*Mathf.Min(4,Recent(point));
                if (score>best || score==best && key>=objectiveKey) return;
                best=score;
                objectiveKey=key;
                objective=point;
            }
            for (int i=0;i<own.Sites.Count;++i)
            {
                var site=own.Sites[i];
                if (!site.Lost || site.Host!=null && site.Host.Collapsed) continue;
                known=true;
                Consider(-1-i,site.Position,i==0 ? -2000 : site.Plan.Base ? -500 : 0);
            }
            foreach (var pair in desk.KnownBases)
            {
                if (BeyondStop(pair.Value.at))
                {
                    needsStop=true;
                    continue;
                }
                Consider(pair.Key+1,pair.Value.at,0);
            }
            // A distant report offers only the next stop, never the final site,
            // and never one its desk put in the enemy's field of fire.
            // Prefer a direct local visit unless it entails a costly detour.
            if (needsStop) Consider(0,NextStop(),60+Mathf.Min(3,stopRetries)*12);
            attack.Stop=needsStop && objectiveKey==0 && best<float.PositiveInfinity;
            if (attack.Stop || objectiveKey!=0) return true;
            if (known) return false;
            objective=patrol[nextVisit];
            nextVisit=(nextVisit+1)%patrol.Count;
            return true;
        }
        public void PurchaseResult(Role role,string error,int tick,Site blockedExit=null)
        {
            if (error!=null) purchaseAfter[(int)role]=tick+300;
            if (blockedExit==null || towns.Count==0 || !Profile.Armored(role,own.Faction)) return;
            // A refund empties the queue, making the same blocked gate look ideal again.
            blockedArmourExit=blockedExit;
            retryArmourExit=tick+2*Production.RefundSeconds*Production.TicksPerSecond;
        }
        Vector2 objective;
        public readonly List<Direction> Orders = new List<Direction>();
        // Guards told to lie in wait. That sends nobody anywhere, so it is not one of the orders.
        internal readonly List<int> Ambushes=new();
        public int Attacks { get; private set; }

        // The survey is the ground as it was at the start, which everybody knows: Battlefield.Survey().
        public Commander(Force own,Battlefield survey,IReadOnlyList<Structure> buildings=null,int seed=0,IReadOnlyList<Town> towns=null,
            CommandPost desk=null,int deadline=0)
        {
            this.deadline=deadline;
            desk??=new CommandPost(own.Size);
            this.own = own;
            this.towns=towns ?? System.Array.Empty<Town>();
            views=new TownView[this.towns.Count];
            for (int i=0;i<views.Length;i++) views[i]=new TownView();
            // From the match and the yard: no two armies of a match, and no army in two matches, draw the same.
            this.seed=seed;
            // Turn is the yard's seed-drawn place, independent of seat or viewer. Four armies get four names.
            Style=DrawHabit(seed,own.Turn);
            luck=Skirmish.Lot(seed,own.Yard);
            this.buildings = buildings ?? System.Array.Empty<Structure>();
            map=survey;
            // When he takes over in the middle of a battle, his mortars ask him for a target before his first review.
            picture=new Picture(own,this.buildings,survey) { Desk=desk };
            barrages=new BarrageEstimate(survey);
            home = own.Yard;
            survey.Routes.Nearest(home,Travel.Foot,out gate,8);
            seat=layout.NearestYard(home);
            rival=NextRival();
            middle = layout.Middle;
            ahead = (middle-home).normalized;
            side = Vector2.Perpendicular(ahead);
            int crossroads=-1;
            for (int i=0;i<this.towns.Count;i++)
            {
                if (rearTown<0 || (this.towns[i].Center-home).sqrMagnitude<(this.towns[rearTown].Center-home).sqrMagnitude) rearTown=i;
                if (Crossroads(i)) crossroads=i;
            }
            townPlan=new TownPlan(views,own.Alliance,rearTown,crossroads);
            // Service entrances face forward along the model's -z axis.
            facing = BattleMath.Atan2(-ahead.x,-ahead.y)*Mathf.Rad2Deg;
            LayRoad();
        }

        // The planners run one after the other on one starting survey. Each owns
        // its decisions, intelligence and luck. Movement uses the live field.
        internal Commander Opponent(Force force,CommandPost desk=null) => new(force,map,buildings,seed,towns,desk,deadline);

        internal Battlefield PlanningMap => map;

        // The number of the one that costs least, or `otherwise` if none will do. Of two at the same cost the first.
        // What takes long to find out is asked last, and only of one that would be the cheapest so far.
        static int Least<T>(int count,System.Func<int,T?> cost,int otherwise=-1,System.Predicate<int> fits=null)
            where T : struct,System.IComparable<T>
        {
            T best=default;
            bool found=false;
            for (int i=0;i<count;i++)
                if (cost(i) is T one && (!found || one.CompareTo(best)<0) && fits?.Invoke(i)!=false) (best,otherwise,found)=(one,i,true);
            return otherwise;
        }

        // An army that went home for good is no enemy any more.
        bool Enemy(int army) => layout.Alliance(MatchRules.SideAt(army))!=layout.Alliance(MatchRules.SideAt(seat)) && !desk.Gone(army);

        // Whoever has the shortest way to a place is the one to expect there. Between two equally near, our own neighbour.
        internal Vector2 EnemyYard(Vector2 place) => layout.homes[NearestEnemy(place)];

        int NearestEnemy(Vector2 place) => Least<(float,float)>(layout.Armies,i=>!Enemy(i) ? null :
            ((layout.homes[i]-place).sqrMagnitude,(layout.homes[i]-home).sqrMagnitude),rival);

        // Whose headquarters it goes for. By lot, each as often as its yard can be reached in the same time: were it always
        // the nearest, whoever has two neighbours close by would be the first to fall in every battle. With towns to take,
        // the way leads to the nearest.
        int NextRival()
        {
            if (towns.Count>0) return NearestEnemy(home);
            return Least<float>(layout.Armies,i=>
            {
                if (!Enemy(i)) return null;
                // The lot belongs to the yard, whichever player sits there.
                uint lot=Skirmish.Lot(unchecked((int)luck),layout.homes[i]);
                return -BattleMath.Log(1-Dice.Roll(ref lot))*Vector2.Distance(layout.homes[i],home);
            },rival);
        }

        // The way to the enemy's yard: two stops, his two flanks and what a scout looks at. It begins at home. Whoever is
        // out already goes on from the stop he holds. That one counts as the first, and on a short way as both.
        void LayRoad()
        {
            var start=Frontier;
            // With towns to take they are what counts, and the road is only for looking round.
            way=towns.Count==0 ? new Passage(map.Routes,start,OpponentYard) : null;
            Vector2 Along(float share) => way?.At(way.Length*share) ?? Vector2.Lerp(start,OpponentYard,share);
            // Two armies meet in the town halfway. Of three, two have a road of their own.
            var centre=way!=null && layout.Armies==2 ? middle : Along(.51f);
            // From wherever he comes, the last stop lies as far from the yard as on the way from home.
            float last=Vector2.Distance(home,OpponentYard)*.27f;
            var beside=((way?.At(way.Length-last) ?? start)-OpponentYard).normalized*last;
            if (Secured>0) Secured=(centre-OpponentYard).sqrMagnitude>beside.sqrMagnitude ? 1 : 2;
            for (int i=0;i<Secured;i++) stops[i]=start;
            stopRetries=nextVisit=0;
            patrol.Clear();
            // A scout's round: the relays, then the ground either side of the
            // company's main FOB where it would put a forward base, then back
            // through the middle of the district.
            var posts=layout.relays;
            foreach (var post in posts) patrol.Add(post);
            if (posts.Length>1 && (posts[0]-home).sqrMagnitude>(posts[posts.Length-1]-home).sqrMagnitude)
                patrol.Reverse();
            Vector2 Open(Vector2 point)
            {
                point=own.Size.Clamp(point);
                return map.Routes.NearestReachable(home,point,Travel.Foot,out var open,12) ? open : point;
            }
            if (Secured<1) stops[0]=Open(Along(.29f));
            if (Secured<2) stops[1]=Open(posts.Length>1 && (posts[1]-centre).sqrMagnitude<24*24 ? posts[1] : centre);
            int hand=towns.Count==0 && Luck()<.5f ? 1 : -1;
            // As far round to that side as the ground goes, short of a river.
            Vector2 Flank(int to)
            {
                for (int turn=50;turn>0;turn-=10)
                    if (map.Routes.NearestReachable(home,own.Size.Clamp(OpponentYard+Turn(beside,to*turn)),Travel.Foot,out var open,12)) return open;
                return Open(OpponentYard+beside);
            }
            for (int i=0;i<2;++i,hand=-hand) flanks[i]=Flank(hand);
            stops[2]=flanks[0];
            var approach=OpponentYard+(start-OpponentYard).normalized*70;
            patrol.Add(own.Size.Clamp(approach+side*45));
            patrol.Add(own.Size.Clamp(approach));
            patrol.Add(own.Size.Clamp(approach-side*45));
            patrol.Add((home+OpponentYard)*.5f);
        }

        // Feedback from its own staff: the last placement went through, found no
        // room (three times and it moves on), or waits for the next truck.
        public void Placed(bool success,bool shortOfStock=false)
        {
            var asked=placing;
            int town=fortifying;
            placing=Placing.Approach;
            fortifying=-1;
            if (asked==Placing.Service) nextExpansion=success ? now : now+400;
            else if (asked==Placing.Approach && town<0) approachDug=success;
            else if (asked==Placing.HomePost) homePost=success;
            else if (asked==Placing.Post) buildRetry=now+(success ? 600 : 200);
            else if (asked==Placing.Clinic)
            {
                if (success) failedBuilds=0;
                else retryConstruction=now+Mathf.Min(1200,200*++failedBuilds);
            }
            // There is room and only the stores are missing.
            else if (town>=0 && shortOfStock) plotUntil=now+1200;
            else if (town>=0) views[town].FortifyAfter=now+(success ? 400 : 1200);
        }

        public void Think(CommandPost reports, int tick, bool planEconomy=true, IReadOnlyList<Town> crossing=null)
        {
            now=tick;
            desk=reports;
            if (deadline>0) ForecastLeft=Mathf.Max(0,(deadline-now)/Production.TicksPerSecond);
            ++decision;
            Orders.Clear();
            Ambushes.Clear();
            claimed.Clear();
            placing=Placing.Approach;
            fortifying=-1;
            bool review=planEconomy || tick>=nextService;
            if (review)
            {
                requests.Clear();
                kept.Clear();
                responders.Clear();
                fieldPatients=fieldShortages=0;
            }
            if (planEconomy) System.Array.Clear(roster,0,roster.Length);
            mortarWarnings.Clear();
            picture.ReadContacts();
            picture.ForgetScars();
            int casualties=0,shortages=0;
            foreach (var g in reports.Units)
            {
                if (g.ReportedAt>=0 && tick-g.ReportedAt is >=0 and <CommandPost.Expiry)
                {
                    WarnOfFire(g);
                    if (g.Ready && g.Garrison>=0) Claim(g,g.Garrison);
                    if (g.Ready && g.Target>=0 && (g.Pending || g.EnRoute || towns.Count>0 && g.Order==Intent.Garrison && !StalledEntry(g)))
                        Claim(g,g.Target);
                    foreach (ref readonly var p in g.Reports)
                    {
                        if (towns.Count>0 && g.Ready && p.Building!=g.Garrison && ReportedInside(p)) Claim(g,p.Building);
                    }
                }
                // A failed entry clears the accepted building. Match the reply
                // to our dispatch before another group is offered the same door.
                if (!g.Pending && g.Order==Intent.Garrison && tick-g.ReportedAt<CommandPost.Expiry &&
                    (g.Reply==OrderReply.Unreachable || towns.Count>0 &&
                        (g.Reply==OrderReply.Refused && g.Target<0 || StalledEntry(g))) &&
                    Notes(g).Last is { } sentOrder && sentOrder.building>=0 &&
                    sentOrder.serial==g.Acknowledged && sentOrder.tick==g.OrderedAt &&
                    (!avoidBuildings.TryGetValue(sentOrder.building,out int until) || until<=sentOrder.tick))
                    avoidBuildings[sentOrder.building]=Mathf.Max(g.OrderedAt+1200,tick+300);
                if (g.ReportedAt>=0)
                {
                    if (!g.Stats.Human) NoteHeadway(g);
                    int losses=g.Wounded+g.Dead+(g.Disabled ? 1 : 0);
                    var notes=Notes(g);
                    if (losses!=notes.Losses)
                    {
                        if (losses>notes.Losses)
                        {
                            picture.Scars.Add(new Sighting(g.Disabled ? g.Id : -1,g.ReportedAt,g.Call,g.Position,Vector2.zero,g.Stats.Human ? Role.Line : Role.IFV));
                            NoteBloodied(g);
                        }
                        else if (notes.Recovering is { } place) notes.Recovering=(place.at,tick+Patience);
                        if (losses>notes.Losses || losses*2<g.Reports.Length) notes.LightDuty=false;
                        notes.Losses=losses;
                    }
                }
                if (!review || g.Party>=0 || g.Safe || g.Stats.Unarmed) continue;
                // A lone survivor can no longer take a block.
                if (planEconomy && g.Stats!=Profile.Convoy && (!g.Disabled || Mender(g)!=null) && !Stranded(g) && (g.ReportedAt<0 || g.Dead<g.Reports.Length &&
                    (towns.Count>0 ? !g.Stats.CanCapture || g.Reports.Length-g.Dead>=2 : !Notes(g).LightDuty)))
                {
                    var role=g.Role==Role.AntiArmor && g.ReportedAt>=0 && !g.ArmedLauncher ? Role.Line : g.Role;
                    if (role==g.Role || g.Ready) ++roster[(int)role];
                }
                var run=RunOf(g);
                if (run!=null && (SupportOnly && run.Serial!=g.Issued || !g.Ready || g.Disabled || g.Holding || g.Supply!=null || g.Posted ||
                    !SupportOnly && run.For.Mends && !desk.Units[run.For.Team].Damaged))
                {
                    trips.Remove(run);
                    run=null;
                }
                if (g.Ready && Heard(g) && !g.Busy && !g.Disabled && g.Stats!=Profile.Convoy &&
                    (g.Role is Role.Hauler or Role.Ambulance or Role.Medic || !SupportOnly && g.Stats.ArmoredSupply ||
                        run!=null && g.Stats.FieldRepairs))
                    responders.Add(g);
                if (g.ReportedAt<0 || tick-g.ReportedAt>=240) continue;
                if (g.Stats.Human) Needs(g,ref casualties);
                if (!g.Disabled && g.Ready && !g.Stats.Helicopter && g.Stats.StoresFor(g.Equipment)>0) SupplyNeeds(g,ref shortages);
            }

            Sighting? threat=null, airThreat=null;
            int sawArmor=0;
            int lastLoad=-1;
            activeGuns.Clear();
            foreach (var c in picture.Contacts.Values)
            {
                if (intercept.HasValue && c.Evacuating && c.At>lastLoad && reports.IsContact(c,tick))
                {
                    intercept=c.Position;
                    lastLoad=c.At;
                }
                // Vehicles can still screen a retreat after infantry lose contact.
                if (Armed(c)) activeGuns.Add((c,reports.IsContact(c,tick)));
                if (c.Airborne)
                {
                    if (c.Stats.Gunship) gunships[c.Key]=c;
                    if (airThreat is not Sighting last || c.At>last.At || c.At==last.At && c.Key<last.Key) airThreat=c;
                    continue;
                }
                picture.Heavy.Note(c);
                if (c.Stats.DirectArmor) { ++sawArmor; hulls[c.Key]=c; }
                if (c.Stats==Profile.Crewman) continue;
                if (threat is Sighting t && (c.At<t.At || c.At==t.At && c.Key>=t.Key)) continue;
                foreach (var site in own.Sites)
                {
                    if (site.Lost || !c.CloseTo(site.Position,tick)) continue;
                    threat=c;
                    break;
                }
            }
            picture.Remember();
            // Consider help after the last section's contact report, irrespective of roster order.
            if (review)
            {
                foreach (var g in reports.Units)
                    if (g.ReportedAt>=0 && tick-g.ReportedAt<240 && !g.Busy && (g.Disabled ||
                        TownUpkeep && g.Damaged && !g.ActiveOrder && !g.OnMission && !g.Stats.Helicopter &&
                        HeldTown(g.Position))) RepairNeeds(g);
                if (requests.Exists(r=>r.Mends))
                    foreach (var g in reports.Units)
                        if (g.Stats.FieldRepairs && g.Ready && Heard(g) && !g.Busy && !g.Posted && !g.Disabled &&
                            g.Party<0 && g.Riding==null && g.PendingWork==null && RunOf(g)==null)
                            responders.Add(g);
            }
            if (SupportOnly)
            {
                ResumeDrivers();
                if (review) DispatchServices();
                return;
            }
            if (towns.Count>0) ReadTownReports();
            // Read the actual cut after siting has shifted it, never an unbuilt plan.
            foreach (var work in own.Works)
                if (work.Type==Works.Trench && work.AccessFor==null && work.Dug>0 && work.Dug>=work.Length*.5f)
                {
                    var cut=work.Along(work.Length*.5f);
                    if (!trenches.Contains(cut)) trenches.Add(cut);
                }
            if (planEconomy) Economy(casualties,shortages,Mathf.Max(sawArmor,picture.ArmourReported),airThreat.HasValue);
            ResumeDrivers();
            RecallCrews();
            // People before stores: a truck that is free fetches a squad before it gets the next delivery.
            CatchUp();
            if (review) DispatchServices();
            Army(threat,airThreat,crossing);
            CoveringFire();
            if (review) Illuminate();
        }

        // Another of ours stands here or is on its way here, so whoever is sent here too will be set aside.
        bool Taken(Group g,Vector2 at)
        {
            // Reports don't say how a hull stands.
            static float Room(Profile unit) => unit.Travel==Travel.Wheel ? 3.5f : Skirmish.Camp(unit);
            return desk.Units.Exists(other=>other!=g && other.Ready && other.Garrison<0 &&
                Room(g.Stats)+Room(other.Stats) is var room && (Goal(other)-at).sqrMagnitude<room*room);
        }

        // The near side first, but a free one if there is any.
        bool ParkBeside(Group g,Vector2 point,out Vector2 goal)
        {
            var from=g.Stats.Human ? Departure(g) : g.Position;
            var approach=(from-point).normalized;
            if (approach==Vector2.zero) approach=ahead;
            goal=point+approach*8;
            bool found=false;
            for (int i=0;i<4;i++,approach=Vector2.Perpendicular(approach))
            {
                var at=point+approach*8;
                if (!map.Routes.NearestReachable(from,at,g.Stats.Travel,out at,2) || (at-point).sqrMagnitude is <36 or >=100) continue;
                if (g.Stats.Human && !Unseen(from,at)) continue;
                bool free=!Taken(g,at);
                if (free || !found) goal=at;
                if (free) return true;
                found=true;
            }
            return found;
        }

        // Allow a retreat out of contact, but never through a reported fight, even after a failed delivery.
        bool SafeWithdrawal(Vector2 from,Vector2 to)
        {
            // Whoever shut the last way shuts most of those beside it. Asked first, he saves asking all the others.
            if (picture.Contacts.TryGetValue(inTheWay,out var last) && Shuts(last)) return false;
            if (CrossesFire(from,to,out _,nearest:false)) return false;
            // The end is remembered for every metre of the map, the way there isn't.
            foreach (var threat in picture.Threats) if (picture.Covers(threat,to)) return false;
            foreach (var threat in picture.Threats)
                if (Battlefield.NearestOnLine(threat.At,from,to) is var pass && pass!=from && picture.Covers(threat,pass)) return false;
            foreach (var (key,seen) in picture.Contacts)
                if (Shuts(seen))
                {
                    inTheWay=key;
                    return false;
                }
            return true;

            bool Shuts(in Sighting seen)
            {
                if (seen.Stats==Profile.Crewman) return false;
                var closest=Battlefield.NearestOnLine(seen.Position,from,to);
                return seen.CloseTo(closest==from ? to : closest,now);
            }
        }
        [LanLocal("Whom to ask first, which never changes the answer")] int inTheWay=int.MinValue;

        // Whoever has the choice stays out of their sights the whole way, not only where he passes closest.
        bool Unseen(Vector2 from,Vector2 to) => SafeWithdrawal(from,to) && !picture.Threats.Exists(t=>picture.Crosses(t,from,to));

        bool Ready(Works type) => own.Sites.Exists(s=>s.Type==type && !s.Lost && (!Blueprint.Of(type).Base || s!=own.Sites[0]));

        bool BuildingPost() => placing==Placing.Post || BuildingPost(objective);
        bool BuildingPost(Vector2 stop) => own.Works.Exists(w=>w.Plan.Ring && (w.Start-stop).sqrMagnitude<25*25);

        // The post takes its digger half a minute and the road to it often several. The attack only waits for one that will
        // stand before the guard leaves. Every other is finished behind it.
        bool WaitForPost(int left)
        {
            if (left<=0 || CheckpointReady() || own.Works.Find(w=>w.Plan.Ring && (w.Start-objective).sqrMagnitude<25*25) is not { } job) return false;
            return desk.Units.Exists(g=>g.Stats.Excavates && g.Ready && !g.Disabled && DriveTime(g,g.Position,job.Start)+
                job.SecondsLeft(Skirmish.CrewSeconds(own,job.Start,job.Plan.Effort(job.Length,job.Building),0,g.Vehicle.Bucket,job.Plan.Driver))<
                left/(float)Production.TicksPerSecond);
        }

        bool CrewsFree => MachineJobs<=Count(Role.Mole);
        bool CanPlacePost => now>=buildRetry && CrewsFree && QuietSite(Works.Outpost,objective);

        bool CheckpointReady() => own.Sites.Exists(site=>Guards(site,objective));

        static bool Guards(Site site,Vector2 stop) => site is { Plan: { Ring: true }, Lost: false, Host: { Collapsed: false } } &&
            (site.Position-stop).sqrMagnitude<25*25;

        bool HasPost(Vector2 stop) => own.Sites.Exists(site=>Guards(site,stop)) || BuildingPost(stop);

        // One queue per FOB. Prefer a short trip to the current front, but send the next order elsewhere if that queue is
        // backed up or threatened: the enemy is taking the base, or gun vehicles on report see every way out of it that
        // this unit fits through.
        int ReinforcementBase(Profile unit,Site avoid=null)
        {
            bool unarmed=Unarmoured(unit.Family);
            var target=towns.Count>0 ? (home+OpponentYard)*.5f : Frontier;
            return Least<float>(own.Sites.Count,i=>
            {
                var site=own.Sites[i];
                if (site.Lost || !site.Plan.Base || site==avoid) return null;
                int waiting=own.QueueDepth(site);
                if (unarmed && !picture.OutOfSight(site.Position)) return null;
                bool threatened=site.Capture>0 || !unarmed && picture.Heavy.AtExit(site,unit)>0;
                if (threatened && avoid!=null) return null;
                return Vector2.Distance(target,site.Position)+waiting*60+(threatened ? 1000 : 0);
            });
        }

        // Recruits report and squads are made up at a forward base, so it follows the front: one is due whenever
        // none stands at the last stop held.
        bool BaseAtFront() => own.Sites.Exists(site=>!site.Lost && site.Plan.Base && AtFront(site.Position));
        bool AtFront(Vector2 at) => (at-Frontier).sqrMagnitude<150*150;

        // Where there is no room beside the front he looks further round, but never on the enemy's side of it. The first one
        // helps anywhere on the way. A second one has to be nearer than that.
        internal bool BehindFront(Vector2 at) => towns.Count>0 ||
            !Beyond(at,Frontier) && !Abandoned(Works.ForwardBase,at) && (own.Bases<2 || AtFront(at));

        // Dig for the guard where it has taken up duty. A missing guard or a blocked road leaves
        // the excavator free for a base or an outpost elsewhere.
        bool NextBuild(out Works type,out Vector2 at,out int flag)
        {
            flag=-1;
            at=own.Sites[0].Lost ? own.Depot.Position : home;
            type=Works.Trench;
            bool town=towns.Count>0;
            if (!approachDug && !FailedSite(Works.Trench).HasValue && !own.Works.Exists(static w=>w.Type==Works.Trench))
            {
                bool rear=town && (towns[rearTown].Center-home).sqrMagnitude<(towns[rearTown].Center-middle).sqrMagnitude;
                if (rear && desk.Units.Find(g=>g.Stats.CanCapture && g.Ready && Heard(g) &&
                    OnPost(g,towns[rearTown],now)>=0) is Group section) at=section.Position;
                if ((!rear || at!=home) && CrewCanReach(at) && TimeFor(type,at,TrenchSpan)) return true;
            }
            if (town)
            {
                type=Ready(Works.ForwardBase) ? Works.Outpost : Works.ForwardBase;
                if (Ready(type) || own.Works.Exists(static w=>w.Plan.Ring || w.Plan.Base)) return false;
                flag=TownSite(type,out at);
                if (flag<0) return false;
                if (type==Works.Outpost) at+=ahead*17+side*6;
            }
            else if (Secured>0 && !BaseAtFront() && !own.Works.Exists(static w=>w.Plan.Base))
            {
                type=Works.ForwardBase;
                int back=18;
                // Further back than halfway it would be nearer to home than to the squads.
                while (!QuietSite(type,at=Vector2.MoveTowards(Frontier,home,back)))
                    if ((back+=40)*2>Vector2.Distance(home,Frontier)) return false;
            }
            // The squads don't always stay until their stop has its post. It gets one when it is quiet there.
            else if (Secured>0 && Secured<=stops.Length && !HasPost(Frontier) && !FailedSite(Works.Outpost).HasValue &&
                QuietSite(Works.Outpost,Frontier))
            {
                type=Works.Outpost;
                at=Frontier+side*7;
            }
            else
            {
                type=Works.Outpost;
                if (homePost || FailedSite(Works.Outpost).HasValue || own.Sites[0].Lost || own.Sites.Exists(s=>s.Plan.Ring && !s.Lost && AtHome(s.Position)) ||
                    own.Works.Exists(w=>w.Plan.Ring && AtHome(w.Start))) return false;
                at=home+ahead*22+side*4;
            }
            return TimeFor(type,at);
        }

        // Only act on a recent report from our garrison. Reserve the next
        // combat purchase before spending on a repair or a local service.
        bool Refit(int cash,int staff,int casualties,bool crowded)
        {
            if (MachineJobs!=0 || now<nextExpansion) return false;
            foreach (var g in desk.Units)
            {
                if (!g.Ready || g.Garrison<0 || g.Garrison>=buildings.Count || g.Entry.Active ||
                    !Heard(g) || Engaged(g)) continue;
                var house=buildings[g.Garrison];
                if (house.Collapsed || house.BuiltBy!=0 && house.BuiltBy!=own.Side) continue;
                Works type;
                // The garrison mends its own walls. The rest is for the excavator.
                if (house.Stage>0) type=Works.Fortify;
                else if (house.CanAdapt && house.Service==null && staff>0 && CrewCanReach(house.Door))
                {
                    if (casualties>0 && !Ready(Works.Clinic)) type=Works.Clinic;
                    else if (crowded) type=Works.Bunkhouse;
                    else if (fieldShortages>0 && !Ready(Works.Depot)) type=Works.Depot;
                    else if (!Ready(Works.Relay) && !AtHome(house.Center)) type=Works.Relay;
                    else continue;
                }
                else continue;
                var plan=Blueprint.Of(type);
                if (cash<(plan.Adaptable ? plan.ConversionCost : plan.Cost) || !TimeFor(type,house.Door,0,house) ||
                    FailedSite(type) is Vector2 failed && (house.Center-failed).sqrMagnitude<1) continue;
                placing=Placing.Service;
                Orders.Add(Direction.Refit(type,house));
                return true;
            }
            return false;
        }

        Direction BuildOrder(Works type,Vector2 at) =>
            Direction.Build(type,at,fortifying>=0 && Blueprint.Of(type).Ring ? facing+180 : facing);

        // Jobs that wait for the excavator. Squads mend the houses they are in.
        int MachineJobs => own.Works.FindAll(static job=>job.Plan.Placeable).Count;

        // No armed enemy on report is at this place, or will probably have come that far before so many seconds are over.
        bool AloneFor(float seconds,Vector2 at)
        {
            int then=now+(int)(seconds*Production.TicksPerSecond);
            return !activeGuns.Exists(gun=>Laws.ReportChance(gun.seen,then,Vector2.Distance(gun.seen.Position,at)-Skirmish.ContestRadius)<=.5f);
        }

        // Optional services use surplus after the opening, a new stop, and
        // replacement buildings. Never count a queued building as operational.
        bool ExpandServices(bool crowded,bool hasArmour,int held)
        {
            if (now<nextExpansion || MachineJobs!=0) return false;
            Works type;
            var anchor=home;
            if (crowded) type=Works.Bunkhouse;
            else if (Secured==0 || !hasArmour) return false;
            else if (fieldShortages>=2 && !Ready(Works.Depot) && !own.Sites[0].Lost)
            {
                type=Works.Depot;
                anchor=Frontier-ahead*12;
            }
            else return false;
            // The next squad is not to wait for it, unless it waits for people anyway.
            return Place(type,anchor+side*18,Placing.Service,held+own.UnitCost(Role.Line),crowded ? 0 : own.Draft);
        }

        // Has a service built at once if stores and people last for it, with so much left over.
        bool Place(Works type,Vector2 at,Placing purpose,int stores=0,int people=0)
        {
            var plan=Blueprint.Of(type);
            if (own.Supplies<plan.Cost+stores || own.Personnel<plan.Staff+people || !TimeFor(type,at)) return false;
            placing=purpose;
            Orders.Add(Direction.Build(type,at,facing));
            return true;
        }

        Vector2 PadSite => home+side*Landing.Reach;

        bool HeldTown(Vector2 at)
        {
            foreach (var town in towns)
                if (town.Owner==own.Alliance && !town.Contested && town.Contains(at)) return true;
            return false;
        }

        Vector2? DugPost(int index,int block)
        {
            foreach (var cut in trenches)
                if (index<0 ? AtHome(cut) : towns[index].BlockAt(cut)==block) return cut;
            return null;
        }

        void DigAcross(Vector2 at,Vector2 approach,float span)
        {
            var wing=Vector2.Perpendicular((approach-at).normalized)*(span*.5f);
            Orders.Add(Direction.Line(Works.Trench,new List<Vector2>{at-wing,at+wing}));
        }

        // A blocked forward base can leave a machine free even after the last opening work comes due.
        void ReinforceTowns(int funds)
        {
            if (own.Works.Count!=0 || !desk.Units.Exists(g=>g.Stats.Excavates && g.Ready && Heard(g) &&
                g.AllowsDispatch && !g.ActiveOrder && g.Details.Pause==OrderPause.None && !OnRun(g.Id))) return;
            const float span=TrenchSpan;
            for (int i=0;i<towns.Count;i++)
            {
                var town=towns[i];
                var view=views[i];
                if (view.FortifyAfter>now || !view.Report.SecureFor(own.Alliance)) continue;
                var guard=Nearest(desk.Units,town.Center,g=>g.Ready && Heard(g) && g.Stats.CanCapture &&
                    OnPost(g,town,now)>=0);
                if (guard==null) continue;
                if (funds>=Blueprint.Of(Works.Fortify).ConversionCost)
                    foreach (var house in view.Buildings)
                    {
                        if (house.Stage==0 || house.Collapsed || !town.Contains(house.Center) ||
                            Hostile(house) || !CrewCanReach(house.Door) || !TimeFor(Works.Fortify,house.Door,host:house)) continue;
                        fortifying=i;
                        Orders.Add(Direction.Refit(Works.Fortify,house));
                        return;
                    }
                var approach=view.Seen.approach ?? EnemyYard(town.Center);
                Vector2 Site(int b) => town.BlockCenter(b);
                int block=Least<float>(Town.BlockCount,b=>view.Report.Block(b) is { Contested:false,Claimant:0 } street &&
                    (street.Owner==0 || street.Owner==own.Alliance) && !DugPost(i,b).HasValue ?
                    (town.BlockCenter(b)-approach).sqrMagnitude : null,
                    fits:b=>town.BlockAt(Site(b))==b && CrewCanReach(Site(b)) && TimeFor(Works.Trench,Site(b),span));
                if (block<0) continue;
                fortifying=i;
                DigAcross(Site(block),approach,span);
                return;
            }
        }

        void Economy(int casualties,int shortages,int sawArmor,bool sawAir)
        {
            foreach (var job in own.Queue)
            {
                if (!job.Fleet) ++roster[(int)job.Role];
                if (job.Mounted) ++roster[(int)Role.Line];
            }
            int line=Count(Role.Line);
            int posts=line+Count(Role.Guard)+Count(Role.AntiArmor)+Count(Role.Sniper)+Count(Role.Specialist);
            // One that is broken or goes home holds no block when it gets there.
            if (towns.Count>0) foreach (var g in desk.Units) if (g.Ready && g.Stats.CanCapture && !Holding(g)) --posts;
            bool hasArmour=Count(own.LightTransport)+Count(Role.IFV)+Count(Role.Tank)>0, townMatch=towns.Count>0;
            int required=0;
            for (int i=0;i<towns.Count;i++)
                required+=Mathf.Max(views[i].Needed,Mathf.Min(Town.FrontBlocks,views[i].Posts));
            // Outposts off the home guard's beat need relief of their own.
            foreach (var site in own.Sites)
                if (site.Plan.Ring && !site.Lost && !AtHome(site.Position) && site.Host is { Collapsed:false } door &&
                    !claimed.ContainsKey(door.Id) && Threatened(door)) ++required;
            int depot=ReinforcementBase(Profile.Roster[(int)Role.Line]);
            // One that stands broken builds nothing unless a base or a truck mends it.
            bool needsBuilder=own.Serials[(int)Role.Mole]>0 && !own.Queue.Exists(static job=>job.Role==Role.Mole) &&
                !desk.Units.Exists(g=>g.Stats.Excavates && g.Ready &&
                    (!g.Disabled || Mender(g)!=null || Serves(g.Position,true,out _)));
            // The squads at a stop wait for their post. Its price is kept back from the order on, while they march,
            // for as long as that attack stands. Only a clinic for the wounded comes before it.
            bool postDue=!needsBuilder && attack.Stop && attack.Launched>=0 && !CheckpointReady() && !BuildingPost();
            bool needsPost=postDue && attack.Arrived>=0;
            int held=postDue ? Blueprint.Of(Works.Outpost).Cost : 0, funds=(int)own.Supplies-Promised()-held;
            bool due=NextBuild(out var next,out var at,out int flag);
            var (recruit,price,crew,needsPad,groundOrder,squad,answer)=Purchase(posts,required,casualties,shortages,sawArmor,sawAir,depot,funds,
                needsBuilder && CrewHasWork(due ? at : null));
            // A flight spends its stores immediately, without a production queue.
            if (Orders.Exists(static order=>order.Kind==Directive.CallAir)) return;
            // A pad under construction holds only the cost of its aircraft. The other queues can keep working.
            int flightStaff=0;
            // A gun vehicle stands at a town of his, what he has doesn't answer it, and he can pay for what does. That comes
            // before whatever he still saves for, and then he goes on saving.
            bool answered=price>0 && (funds<price || own.Personnel<crew) && answer.role.HasValue;
            if (answered)
            {
                saving=recruit is Role wanted ? (int)wanted : Profile.Roster.Length;
                (recruit,price,crew)=answer;
                needsPad=false;
            }
            else if (needsPad && own.Works.Exists(static w=>w.Plan.Pad))
            {
                funds-=price;
                flightStaff=crew;
                (recruit,price,crew)=groundOrder;
                needsPad=false;
            }
            bool room=!needsBuilder && CrewsFree && flightStaff==0;
            // It finishes what it has begun to save for. It doesn't begin while a town is short of a squad it can pay for, nor
            // while the first base near the front is due and can be paid for: until it stands, the wounded walk all the way home.
            bool baseNow=false;
            int wish=recruit is Role role ? (int)role : Profile.Roster.Length;
            if (price==0 || funds>=price && own.Personnel>=crew) saving=answered ? saving : -1;
            else if (townMatch && wish!=saving && squad.role is Role relief && funds>=squad.stores && own.Personnel>=squad.people)
            {
                saving=wish;
                if (ShortOfSquads())
                {
                    saving=-1;
                    (recruit,price,crew,needsPad)=(relief,squad.stores,squad.people,false);
                }
            }
            else if (!townMatch && wish!=saving && funds>=Skirmish.Price(Works.ForwardBase) && own.Personnel>=Blueprint.Of(Works.ForwardBase).Staff)
            {
                baseNow=due && next==Works.ForwardBase && own.Bases<2 && room && !needsPost;
                if (!baseNow) saving=wish;
            }
            int spare=funds-price;
            bool holdForBase=townMatch && !Ready(Works.ForwardBase) && picture.Contacts.Count==0;
            // Early on another squad does more than a medic who walks half the map to a patient.
            bool careDue=!townMatch || posts>=5;
            // The stores for what it wants are in and the people aren't: more beds bring more of them with every truck.
            bool crowded=price>0 && spare>=0 && own.Personnel<crew;
            bool retry=now>=retryConstruction && room;
            int budget=due ? Skirmish.Price(next,next==Works.Trench ? TrenchSpan*1.3f : 0) : 0;
            // Keep digging and building defences with surplus stores while recruits arrive.
            bool canStaff=next!=Works.Outpost || posts>0 || recruit is Role holder && Profile.Roster[(int)holder].CanCapture;
            // The first forward base brings everybody to the front sooner. A further one waits for the gun vehicle that is saved for.
            bool baseFirst=sawArmor==0 && (townMatch || own.Bases<2 || recruit is not (Role.IFV or Role.Tank));
            bool build=baseNow || due && room && canStaff && !needsPost && !needsPad && (price==0 ||
                Blueprint.Of(next).Base && baseFirst ||
                Blueprint.Of(next).Staff==0 && spare>=budget);
            if (needsPost && own.Supplies>=held && CanPlacePost)
            {
                placing=Placing.Post;
                Orders.Add(BuildOrder(Works.Outpost,objective+side*7));
            }
            // One early bunkhouse brings recruits while the excavator moves forward.
            else if (room && !needsPost && (!holdForBase || casualties>0 || crowded && !Ready(Works.Bunkhouse)) &&
                Refit(spare,own.Personnel-crew,casualties,crowded)) { }
            else if (retry && needsPad && !baseNow && !needsPost && now>=nextExpansion && MachineJobs==0 &&
                // The crew levels the ground while the stores for the aircraft come in.
                Place(Works.Helipad,PadSite,Placing.Service,(int)own.Supplies-funds)) { }
            else if (retry && casualties>=3 && careDue && MachineJobs==0 && !Ready(Works.Clinic) &&
                Place(Works.Clinic,home+side*16,Placing.Clinic)) { }
            else if (retry && Rebuild()) { }
            else if (retry && !needsPost && (!holdForBase || !Ready(Works.Bunkhouse)) &&
                (crowded && !(due && (next==Works.Bunkhouse || Blueprint.Of(next).Base)) || price==0 && !due) &&
                ExpandServices(crowded,hasArmour,held)) { }
            // Ask the crew for a plot before saving up for a town work.
            else if (build && (flag>=0 && now>=plotUntil || own.Supplies-held>=budget && own.Personnel>=Blueprint.Of(next).Staff))
            {
                fortifying=flag;
                if (next==Works.Trench)
                {
                    // Across the approach, inside the ground a guard has to hold.
                    var approach=(rearTown>=0 ? views[rearTown].Seen.approach : null) ?? EnemyYard(at);
                    if (at==home) at=Vector2.MoveTowards(home,approach,own.Sites[0].CaptureReach);
                    DigAcross(at,approach,TrenchSpan);
                }
                else
                {
                    placing=flag<0 && next==Works.Outpost && AtHome(at) ? Placing.HomePost : Placing.Forward;
                    Orders.Add(BuildOrder(next,at));
                }
            }
            else if (TownUpkeep && room && !needsPost && !due && !requests.Exists(r=>r.Mends)) ReinforceTowns(price<=funds ? spare : funds);
            // A build placed this now spends its stores and staff first.
            int cash=funds+(placing==Placing.Post ? held : 0), staff=own.Personnel;
            foreach (var order in Orders)
            {
                var plan=Blueprint.Of(order.Type);
                bool converting=order.Kind==Directive.Refit && plan.Adaptable;
                cash-=converting ? plan.ConversionCost : Skirmish.Price(order.Type,plan.Line ? Vector2.Distance(order.Path[0],order.Path[1])*1.3f : 0);
                staff-=converting ? 1 : plan.Staff;
            }
            if (build && !postDue && (townMatch || line>=2) && Orders.Count==0)
            {
                cash-=budget;
                staff-=Blueprint.Of(next).Staff;
            }
            if (needsPad || price==0 || cash<price || staff-flightStaff<crew) return;
            if (recruit is not Role chosen)
            {
                Orders.Add(Direction.Fleet());
                return;
            }
            // A transport bought for lifts can trade cargo for seats at the same price.
            var model=Profile.Roster[(int)chosen];
            if (model.Seats>0 && fieldShortages==0)
                foreach (var option in Profile.Orders)
                    if (option.Family==chosen && own.Offers(option) && option.SeatsFor(own.Faction)>model.SeatsFor(own.Faction))
                        model=option;
            depot=ReinforcementBase(model);
            if (Profile.Armored(chosen,own.Faction) && now<retryArmourExit && own.Sites[depot]==blockedArmourExit)
            {
                int alternate=ReinforcementBase(model,blockedArmourExit);
                if (alternate>=0) depot=alternate;
            }
            if (!model.Helicopter && !InTime(own.Sites[depot],Skirmish.Duration(chosen))) return;
            if (!model.Helicopter && depot!=own.DeploymentBase) Orders.Add(Direction.Base(depot));
            Orders.Add(Direction.Recruit(model));
        }

        static int Strength(Group g)
        {
            int points=0;
            foreach (ref readonly var p in g.Reports)
                points+=p.Condition switch { Condition.Fit=>2,Condition.Injured or Condition.Exhausted=>1,_=>0 };
            return points;
        }

        // The same in men: whoever is hurt or worn out counts half.
        static float Men(Group g) => Strength(g)*.5f;

        bool NeedsRest(Group g) => g.Stats.Human && Laws.Worn(g.Wounded+g.Dead,g.Reports.Length) &&
            !Notes(g).LightDuty;

        // Where it is fit for action again soonest: the nearest place that can help it. A hurt squad goes on from there
        // while somebody else can still make it stronger. It keeps the spot it was sent to until another place is better.
        Vector2? RecoveryPoint(Group g,bool stock,bool lastGuard,bool repair=false)
        {
            if (repair && Serves(g.Position,true,out _)) return g.Position;
            bool hurt=!stock && !repair;
            Vector2? agreed=!repair && Notes(g).Recovering is { } sent ? sent.at :
                g.EnRoute || g.Pending || repair && g.Details.Pause==OrderPause.RoadClosed ? g.Destination : null;
            bool Agreed(Vector2 place,int reach) => agreed is Vector2 spot && (spot-place).sqrMagnitude<reach*reach &&
                (g.EnRoute || g.Pending || !Taken(g,spot));
            Vector2 start=default;
            bool checkRoute=repair || lastGuard || stock && (!g.Stats.Human || g.EmptyAmmo);
            var mode=g.Stats.Human ? Travel.Foot : Travel.Wheel;
            if (checkRoute && !map.Routes.Nearest(Departure(g),mode,out start,4)) return null;
            Vector2? chosen=null;
            float nearest=float.MaxValue;
            foreach (var site in own.Sites)
            {
                if (repair ? !site.Plan.Serves(true) || !SafeService(site) :
                    site.Lost || site.Capture>0 || stock && !HasStores(site,g.Stats.RoundCost)) continue;
                float score=(site.Position-g.Position).sqrMagnitude;
                if (score>=nearest || ApproachSite(site) is not Vector2 at || hurt && !Helped(g,at)) continue;
                nearest=score;
                chosen=at;
            }
            // An ambulance or a loaded truck behind the front beats the walk to any yard.
            if (g.Stats.Human && !repair)
                foreach (var truck in desk.Units)
                {
                    if (stock ? truck.Stats.Cargo==0 || lastGuard || !ServiceStop(truck) :
                        !AidStop(truck) && !(Skirmish.CanService(truck.Role,false) && ServiceStop(truck))) continue;
                    // Not the driver it has just waited for in vain.
                    if (stock && GaveUpOn(truck,g.Id)) continue;
                    float score=(truck.Position-g.Position).sqrMagnitude;
                    if (score>=nearest) continue;
                    var beside=agreed.GetValueOrDefault();
                    if (!(Agreed(truck.Position,truck.Role==Role.Ambulance ? Skirmish.AmbulanceReach : own.TruckReach) &&
                        Unseen(Departure(g),beside)) && !ParkBeside(g,truck.Position,out beside) || hurt && !Helped(g,beside)) continue;
                    nearest=score;
                    chosen=beside;
                }
            if (chosen.HasValue || hurt || repair || lastGuard || checkRoute) return chosen;
            return ApproachSite(own.Depot);

            Vector2? ApproachSite(Site site)
            {
                int reach=stock || repair ? own.ResupplyReach : own.CareReach(site);
                var at=agreed.GetValueOrDefault();
                if (!Agreed(site.Position,reach))
                {
                    var direction=(g.Position-site.Position).normalized;
                    at=site.Position+(direction==Vector2.zero ? ahead : direction)*(site.Plan.Radius+3);
                }
                if (checkRoute && (!map.Routes.NearestReachable(start,at,mode,out at,5) ||
                    (at-site.Position).sqrMagnitude>=reach*reach)) return null;
                // A detour can bypass a gun on the way, never one covering the door.
                if (repair ? !Unseen(g.Position,at) : picture.Swept(at)) return null;
                return at;
            }
        }

        // Orders on the road change at once, but not back again for a moment's news: whoever has just been turned round
        // isn't again until the other place has been better for a while on end. Whoever is `settled` waits for that the first time too.
        bool Hesitates(Group g,bool elsewhere,bool settled=false)
        {
            var notes=Notes(g);
            if (elsewhere && (settled || now<notes.TurnedUntil) && now-(notes.Elsewhere??=now)<Settling) return true;
            notes.Elsewhere=null;
            return false;
        }

        void NoteTurn(Group g) => Notes(g).TurnedUntil=now+3*Settling;

        // A base on the way is taken at once. A longer way, or a truck that may drive on, only if it stays the better one. A stop
        // that is gone or under guns is left whatever was before, and so is one it has come to.
        bool KeepsStop(Group g,Vector2 stop,Vector2 other,bool repair)
        {
            bool turns=(g.EnRoute || g.Pending) && !SameGoal(stop,other);
            if (Hesitates(g,turns && StopStands(stop,repair) && (repair ? Unseen(g.Position,stop) : !picture.Swept(stop)),
                !AtSite(other,repair) || (other-g.Position).sqrMagnitude>(stop-g.Position).sqrMagnitude)) return true;
            if (turns) NoteTurn(g);
            return false;
        }

        bool AtSite(Vector2 stop,bool repair) => own.Sites.Exists(site=>
            (repair ? site.Plan.Serves(true) && SafeService(site) : !site.Lost && site.Capture<=0) &&
            (site.Position-stop).sqrMagnitude<Laws.Square(Mathf.Max(own.ResupplyReach,own.CareReach(site))));

        // Whether anything there can help at all, be it busy or out of stores just now.
        bool StopStands(Vector2 stop,bool repair) => AtSite(stop,repair) || !repair && desk.Units.Exists(truck=>
            truck.Ready && !truck.Disabled && !truck.Pending && !truck.EnRoute && (truck.Role==Role.Ambulance || truck.Stats.Cargo>0) &&
            (truck.Position-stop).sqrMagnitude<Laws.Square(truck.Role==Role.Ambulance ? Skirmish.AmbulanceReach : own.TruckReach));

        bool Repairing(Group g) => Notes(g).Repair is { retry:0 };

        bool RepairDue(Group g)
        {
            if (!g.Damaged || g.OnMission) return false;
            int full=g.Durability, hull=g.Hull;
            var visit=Notes(g).Repair ?? default;
            bool active=Repairing(g);
            // If only the driver can still take the exposed gun, get him out while he can drive.
            if ((active || g.UnderFire) && g.Vehicle.OpenGun && g.Reports[0].Crew.Wounds==(1<<g.CrewSize)-2)
                return now>=visit.retry;
            if (full<=1 || hull<=0) return false;
            // Down to half its strength it leaves at once. With less damage it goes when nobody needs its gun and the way is as short
            // as the damage is small: the whole way between the two bases for a half, a tenth of it for a twentieth.
            if (now<visit.retry || !active && hull*2>full && (Engaged(g) || !Spared(g) ||
                Vector2.Distance(g.Position,home)*full>2*(full-hull)*Vector2.Distance(home,EnemyYard(home)))) return false;
            // Spending stores while a driver is on the road doesn't recall him to combat.
            return active || own.Supplies>=g.RepairCost;
        }

        // Until there is something to show for a repair, with only the crew at work on it. A crew that is hurt takes longer.
        float FirstStep(Group g)
        {
            var crew=g.Reports[0].Crew;
            return Laws.RepairSetup+Production.TicksPerSecond*
                Laws.RepairSeconds(crew.TrackBroken,Laws.RepairHands(g.CrewSize-crew.Wounded,0,g.Role,own.Faction));
        }

        bool WithdrawForRepairs(Group g,bool defence)
        {
            var visit=Notes(g).Repair ?? default;
            bool active=Repairing(g);
            bool paused=g.Details.Pause==OrderPause.RoadClosed;
            bool ours=active && visit.serial==g.Issued && (g.Pending || g.EnRoute || paused) && Incoming(g).HasValue;
            if (g.Pending && !ours || g.OnMission || OnRun(g.Id)) return false;
            bool due=(active || Notes(g).Supplier==null) && RepairDue(g);
            if (!active && (!due || defence)) return false;
            var stop=due && !defence ? RecoveryPoint(g,false,false,repair:true) : null;
            // A road closed by fire is not a failed visit. Keep the return ticket and its place in the queue.
            if (active && due && !stop.HasValue)
            {
                visit.progress=now;
                Notes(g).Repair=visit;
                if (ours && !g.Pending && !paused) Shelter(g);
                return true;
            }
            if (stop is Vector2 at)
            {
                if (ours && KeepsStop(g,g.Destination,at,true)) at=g.Destination;
                int hull=g.Hull;
                float gap=Vector2.Distance(g.Position,at);
                if (!active || hull>visit.hull || gap<visit.gap-4 || gap==0 && visit.gap>0)
                    visit=(hull,gap,now,0,active ? visit.serial : -1);
                if (now-visit.progress<(gap>0 ? StuckAfter : 300+FirstStep(g)))
                {
                    // Only redirect a pending move if this desk sent it for repairs.
                    if (ours && g.Destination!=at)
                    {
                        QueueTask(g,new Direction(g.Id,at,"Return for repairs"));
                        visit.serial=g.Issued+1;
                    }
                    else if (ours && paused) ResumeDriver(g);
                    else if (!ours && (gap>0 || g.EnRoute) &&
                        Task(g,new Direction(g.Id,at,"Return for repairs"),100,true)) visit.serial=g.Issued+1;
                    Notes(g).Repair=visit;
                    Notes(g).Post=null;
                    return true;
                }
            }

            // Don't let a stalled visit bench the crew or send it straight back.
            Notes(g).Repair=g.Damaged ? (0,0,0,now+900,-1) : null;
            if (!ours) return false;
            QueueTask(g,new Direction(g.Id,g.Position,"Hold for orders"),waiting:true);
            return true;
        }

        // A clinic that was lost is built again.
        bool Rebuild() => own.Sites.Exists(static site=>site.Plan.Medical) && !Ready(Works.Clinic) &&
            !own.Works.Exists(static work=>work.Plan.Medical) && Place(Works.Clinic,own.Depot.Position-ahead*10-side*14,Placing.Clinic);

        // Candidate places to form up round an objective, on its own side, each
        // scored by how much of the final approach is hidden from the objective
        // (behind buildings, rises, hedges and trees) and how far it keeps from
        // recent kill zones. The best, and for a pincer the best at least 50
        // degrees round from it.
        void Plan(Vector2 target)
        {
            var back = Back(target,Frontier);
            if (sampled!=(target,Frontier) || approachesOnMap.Count==0) SampleApproaches(target,back);
            System.Span<float> scores=stackalloc float[9];
            int best=-1, second=-1;
            for (int i=0;i<approachesOnMap.Count;i++)
            {
                var c=approachesOnMap[i];
                scores[i]=c.terrain-picture.Danger(c.at)*25-picture.Danger(Vector2.Lerp(target,c.at,.5f))*25+
                    25*Record(target,Approach.Advance,Sector(target,c.at));
                if (best<0 || scores[i]>scores[best]) best=i;
            }
            for (int i=0;i<approachesOnMap.Count;i++)
                if (Mathf.Abs(approachesOnMap[i].angle-approachesOnMap[best].angle)>=50 && (second<0 || scores[i]>scores[second])) second=i;
            attack.Approaches.Add(best>=0 ? approachesOnMap[best].at : target+back*40);
            if (second>=0 && scores[second]>scores[best]-40) attack.Approaches.Add(approachesOnMap[second].at);
        }

        void SampleApproaches(Vector2 target,Vector2 back)
        {
            sampled=(target,Frontier);
            approachesOnMap.Clear();
            for (float angle = -80; angle <= 80; angle += 20)
            {
                var dir=Turn(back,angle);
                if (!Ground(target+dir*40,gate,out var at)) continue;
                float cover = 0;
                for (int k = 1; k <= 8; ++k)
                {
                    // Sample cover across the exposed approach, including the stretch before the final assault.
                    var q=own.Size.Clamp(target+dir*Mathf.Lerp(8,Person.RifleRange,k/8f));
                    if (!map.ClearSight(target,1.6f,q,1.4f,smoke:false,reach:Laws.Eye.Clear)) cover += 1;
                    if (map.Sheltered(q)) cover += .5f;
                }
                approachesOnMap.Add((angle,cover*10-Mathf.Abs(angle)*.06f,at));
            }
        }

        internal static Vector2 Turn(Vector2 v,float degrees)
        {
            float r=degrees*Mathf.Deg2Rad;
            return v*BattleMath.Cos(r)+Vector2.Perpendicular(v)*BattleMath.Sin(r);
        }

        // Open ground for people on foot near a point, reachable from `start`.
        bool Ground(Vector2 point,Vector2 start,out Vector2 at) =>
            map.Routes.Nearest(own.Size.Clamp(point),Travel.Foot,out at,6) && map.Routes.Reachable(at,start,Travel.Foot);

        // The fire position: in sight of the target's near edge, on the side we
        // come from (`from`), by cover and clear of recent kill zones and reported
        // enemies; or, for a fight met on the way, where the nearer group already
        // is (`hold`). As far out as the squad still makes out a man who fires from
        // cover: closer in it only gets hit more often, further out it is blind.
        // No closer than where it sees one who lies still. Then the flank,
        // 75 to 110 degrees round from it: the pair of wide and close points whose
        // way in is most hidden from the target. Of both, the way there counts too:
        // what reported weapons see of it. Planned on the starting terrain, like
        // every route.
        // Sight samples per metre when planning: a post or a flank is chosen
        // on approximate cover; a hundred long sight lines at full density cost
        // the commander 2.7 ms in one decision.
        internal const float Planning=.5f;

        // From how far an enemy we can only guess at makes out a man on his feet at this hour. Nobody has reported his
        // kit, so he gets the one on the contact card.
        float Unreported(Laws.Optic glass) => map.SightLimit(now,glass.Reach(map.SightShare(now),InfantryKit.For(Faction.Union).Night(Profile.Roster[(int)Role.Line],0)));

        // The share of a day's view that is left at this hour to the line squad leader.
        float ViewLeft(Faction kit) => map.SightLimit(now,Laws.Eye.Reach(map.SightShare(now),InfantryKit.For(kit).Night(Profile.Roster[(int)Role.Line],0)))/Laws.Eye.Clear;

        float FlankCover(Vector2 threat,Vector2 at,Structure house=null,int window=-1,Threat armour=null)
        {
            float reach=armour!=null ? map.SightLimit(now,armour.Reach) : Unreported(house!=null ? InfantryKit.Watch : Laws.Eye);
            bool visible=Look.InReach((threat-at).sqrMagnitude,reach) && (house!=null
                ? Look.Through(map,house,window,at,Skirmish.BodyHeight(map,at,true,Stance.Stand),planning:Planning)
                : map.ClearView(threat,armour!=null ? 2.24f : 1.6f,at,1.4f,Planning));
            return (visible ? 0 : 2)+(map.Sheltered(at) ? 1 : 0);
        }

        [LanLocal("Scratch for one weighing")] readonly List<Vector2> legs=new(2);
        // How much longer riflemen's way there is for the reported weapons that see it: what they can expect to lose on the
        // whole of it, as a share of the walk. It weighs like that many threats standing over a post.
        float WayWatched(Vector2 from,Vector2 to,Vector2? then=null)
        {
            legs.Clear();
            legs.Add(to);
            if (then is Vector2 next) legs.Add(next);
            var fire=own.Known?.For(Profile.Roster[(int)Role.Line],own.Faction,0,0,default,from,legs[^1],legs);
            return fire==null ? 0 : Mathf.Max(0,fire.Way(from,legs,0)/Mathf.Max(1,map.Routes.Ride(from,legs,0,null))-1);
        }

        internal bool PlanFlank(Vector2 target,Vector2 from,Vector2? hold=null)
        {
            map.Routes.Nearest(from,Travel.Foot,out var start,8);
            var back=Back(target,from);
            float best=float.MinValue;
            if (hold.HasValue && map.Routes.Nearest(hold.Value,Travel.Foot,out var here,4)) { attack.FirePost=here; best=0; }
            else
            {
                // No further off than our men still make out who fires from there.
                float view=ViewLeft(own.Faction);
                for (float angle=-60;angle<=60;angle+=15)
                {
                    var bearing=Turn(back,angle);
                    for (int step=0;step<3;step++)
                    {
                        if (!Ground(target+bearing*(view*Mathf.Lerp(Laws.Eye.Firing,Laws.Eye.Still,step*.5f)),start,out var at)) continue;
                        // Use the same remembered map sectors as the other plans.
                        // Otherwise retries can pick the last failed route again.
                        float score=(map.AtEdge(at) ? 12 : 0)-picture.Danger(at)*25-Recent(at)*20-
                            Mathf.Abs(angle)*.08f+25*Record(target,Approach.Flank,Sector(target,at));
                        if (Style==Habit.Haddad && map.Sheltered(at)) score+=12*Preference;
                        // The way and the sight line only take away: skip them for a post that can't win.
                        if (score<=best || (score-=WayWatched(from,at)*25)<=best) continue;
                        // Planning on the starting terrain: a sample every two metres.
                        if (!map.ClearView(at,1.5f,target+(at-target).normalized*7,1.2f,Planning)) continue;
                        best=score; attack.FirePost=at;
                    }
                }
            }
            if (best==float.MinValue) return false;
            best=float.MinValue;
            var line=(attack.FirePost-target).normalized;
            // Keep the way round outside the target's close ring: the wide point
            // is a little over halfway round, and no straight leg from the fire
            // position to it may pass nearer the target than the fire position is.
            float clear=Mathf.Min(35,.8f*Vector2.Distance(attack.FirePost,target));
            // From there nobody at the target makes out a man on his feet. Those who are closer already don't go back.
            float round=Mathf.Min(Unreported(Laws.Eye),Vector2.Distance(from,target));
            const int outer=110;
            float preferred=Style==Habit.Haddad ? outer : 90;
            for (int hand=1;hand>=-1;hand-=2)
            for (float angle=75;angle<=outer;angle+=7)
            {
                var dir=Turn(line,hand*angle);
                if (!Ground(target+Turn(line,hand*angle*.7f)*round,start,out var wide) ||
                    !Ground(target+dir*CloseReach,start,out var close) ||
                    Battlefield.DistanceToLine(target,attack.FirePost,wide)<clear) continue;
                float rest=-(picture.Danger(wide)+picture.Danger(close))*25-
                    (Recent(wide)+Recent(close))*15-Mathf.Abs(angle-preferred)*.12f;
                // Each remaining sight line can add at most three points of cover.
                float hidden=0;
                for (int k=1;k<=4;++k)
                {
                    if ((hidden+(5-k)*3)*10+rest<=best) break;
                    var q=Vector2.Lerp(close,wide,k/4f);
                    hidden+=FlankCover(target+dir*6,q);
                }
                float score=hidden*10+rest;
                if (score>best) score-=WayWatched(from,wide,close)*25;
                if (score>best) { best=score; attack.FlankWay=wide; attack.FlankPost=close; }
            }
            if (best==float.MinValue) return false;
            attack.Mark=target;
            return true;
        }

        const int CaptureInterval=Site.CaptureSeconds*Production.TicksPerSecond;

        Vector2 Breach(Group g,Vector2 from,Vector2 target)
        {
            var approach=(from-target).normalized;
            // The solid centre can leave both groups stuck at the same edge.
            // Let one stay for the capture and the other check a new side.
            // If the site is still contested, alternate which group moves.
            // Only the reported site and our own arrival time are known.
            if (attack.Arrived>=0 && objectiveKey!=0 && attack.Squads.Count>1 && target==objective)
            {
                int moving=attack.Turning;
                if (moving<0)
                    foreach (var other in attack.Squads) moving=Mathf.Max(other.Id,moving);
                int visits=(now-attack.Arrived)/CaptureInterval;
                int turns=(visits+(g.Id==moving ? 1 : 0))/2;
                for (int i=0;i<turns;i++) approach=Vector2.Perpendicular(approach);
            }
            // The main yard has a solid central footprint. Send each team
            // to reachable ground on the side it was actually assigned.
            bool yard=MainYard && target==objective;
            float radius=yard ? Blueprint.Of(Works.ForwardBase).Radius : 5;
            var point=target+approach*radius+Vector2.Perpendicular(approach)*((g.Id%3)-1)*4;
            return yard && map.Routes.NearestReachable(g.Position,point,Travel.Foot,out var open,3) ? open : point;
        }

        // A reserve waiting out a barrage still owes its turn, even if the lead has arrived.
        bool TurnReached()
        {
            var turn=attack.Phase==0 ? attack.Swung<attack.Swing.Count ? attack.Swing[attack.Swung] : attack.FlankWay : attack.FlankPost;
            bool together=true;
            foreach (var g in attack.Squads)
            {
                if (g.Id==attack.Holding) continue;
                if (!attack.Goals.TryGetValue(g.Id,out var at)) attack.Goals[g.Id]=at=FlankStation(g,turn);
                if ((g.Position-at).sqrMagnitude<TurnArrivalSquared) continue;
                together=false;
                if (!Closing(g) && mortarWarnings.Count>0 && CrossesFire(Departure(g),at,out _,nearest:false)) attack.PhaseAt=now;
            }
            return together || now-attack.PhaseAt>(attack.Phase==0 ? attack.Diverted ? 1600 : 2400 : 1000);
        }

        // Reach the fire post as the first squad rounds the yard. Once support is on its way,
        // a slower report from the flank must not call it back to assembly.
        bool WaitForFlank(Group holder)
        {
            if (attack.Diverted || attack.Phase!=0) return false;
            if (!MainYard || attack.Swung<attack.Swing.Count) return true;
            if (attack.Goals.TryGetValue(holder.Id,out var goal) && goal!=assembly) return false;
            float lead=Walk(holder,holder.Position,attack.FirePost);
            foreach (var g in attack.Squads)
                if (g!=holder && Walk(g,g.Position,attack.Goals[g.Id])<=lead) return false;
            return true;
        }

        void Maneuver()
        {
            var holder=desk.Units[attack.Holding];
            while (attack.Phase<2 && TurnReached())
            {
                if (attack.Phase==0 && attack.Swung<attack.Swing.Count) ++attack.Swung;
                else ++attack.Phase;
                if (attack.Phase<2) attack.Goals.Clear();
                attack.PhaseAt=now;
                attack.NewBound(now);
            }
            // A fire group trading shots short of its post stays where it is,
            // if it can fire on the mark from there.
            if (attack.Phase==0 && holder.Contact && (holder.Position-attack.Mark).sqrMagnitude<=Laws.Square(Laws.Eye.Firing*ViewLeft(own.Faction)) &&
                (holder.Position-attack.FirePost).sqrMagnitude>8*8)
                attack.FirePost=holder.Position;
            bool closing=attack.Phase==2 && now-attack.PhaseAt>=300;
            bool early=WaitForFlank(holder);
            attack.Goals[attack.Holding]=closing ? Breach(holder,attack.FirePost,attack.Mark) : early ? assembly : attack.FirePost;
            foreach (var g in Attackers)
            {
                if (g.Id!=attack.Holding)
                {
                    var at=attack.Goals[g.Id];
                    Task(g,attack.Phase==2 ? Direction.Attack(g.Id,Breach(g,at,attack.Mark)) : new Direction(g.Id,at,"Flank"),0,true);
                }
                // Settled near its post, the fire group is left to find its own cover.
                else if (closing || g.EnRoute || (g.Position-attack.Goals[attack.Holding]).sqrMagnitude>=TurnArrivalSquared)
                    Task(g,closing ? Direction.Attack(g.Id,attack.Goals[attack.Holding]) :
                        new Direction(g.Id,attack.Goals[attack.Holding],early ? "Wait for the flank" : "Support by fire"),0,true);
            }
            Escort();
        }

        // Keep the outside and inside files on their own side of the lead at each turn.
        Vector2 FlankStation(Group g,Vector2 turn)
        {
            if (g.Id==attack.Turning) return turn;
            bool second=attack.Squads.Exists(other=>other.Id!=attack.Holding && other.Id!=attack.Turning && other.Id<g.Id);
            float angle=(second ? -1 : 1)*(attack.Phase==0 ? 12 : 30);
            var point=attack.Mark+Turn(turn-attack.Mark,angle);
            return map.Routes.NearestReachable(turn,point,Travel.Foot,out var open,5) ? open : turn;
        }

        // Prefer a machine gun for support and the nearest remaining group for the wide turn. Whoever is in touch already holds
        // himself: he would have to come back out of it to go round.
        void Pair(Group touching=null)
        {
            var holder=touching;
            if (holder==null) foreach (var g in attack.Squads)
            {
                bool gun=holder?.Role==Role.Guard;
                if (gun && g.Role!=Role.Guard) continue;
                if (holder==null || !gun && g.Role==Role.Guard ||
                    (g.Position-attack.FirePost).sqrMagnitude<(holder.Position-attack.FirePost).sqrMagnitude) holder=g;
            }
            var lead=Nearest(attack.Squads,attack.FlankWay,g=>g!=holder);
            Debug.Assert(holder!=null && lead!=null);
            attack.Goals.Remove(attack.Holding);
            attack.Holding=holder.Id;
            attack.Turning=lead.Id;
        }

        // From a start near the mark round to the wide point, in steps of at
        // most 35 degrees on the outside. A start far off needs none.
        void Swing()
        {
            attack.Goals.Clear();
            attack.Swing.Clear();
            attack.Phase=attack.Swung=0;
            attack.PhaseAt=now;
            var from=desk.Units[attack.Turning].Position-attack.Mark;
            float wide=Vector2.Distance(attack.FlankWay,attack.Mark), radius=Mathf.Max(wide,from.magnitude);
            if (from.magnitude>wide*1.6f) return;
            float first=BattleMath.Atan2(from.y,from.x)*Mathf.Rad2Deg;
            float sweep=Mathf.DeltaAngle(first,BattleMath.Atan2(attack.FlankWay.y-attack.Mark.y,attack.FlankWay.x-attack.Mark.x)*Mathf.Rad2Deg);
            int steps=Mathf.CeilToInt(Mathf.Abs(sweep)/35);
            for (int k=1;k<steps;++k)
            {
                float angle=(first+sweep*k/steps)*Mathf.Deg2Rad;
                var point=attack.Mark+new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*radius;
                if (map.Routes.Nearest(own.Size.Clamp(point),Travel.Foot,out var open,8)) attack.Swing.Add(open);
            }
        }

        float Recent(Vector2 center)
        {
            // Sum float probabilities in double precision so arrival order cannot sway ties.
            double strength=0;
            foreach (var contact in desk.Contacts.Values)
                strength+=contact.ChanceAt(center,now);
            return (float)strength;
        }

        Vector2? ReportedApproach(Vector2 center,int town=-1)
        {
            Sighting? nearest=null;
            float best=float.PositiveInfinity;
            if (town>=0) townApproaches.Clear();
            foreach (var contact in (town<0 ? desk.Contacts : picture.Contacts).Values)
            {
                float d=(contact.Position-center).sqrMagnitude;
                float chance=contact.ChanceAt(town>=0 && towns[town].Contains(contact.Position) ? contact.Position : center,now);
                if (!contact.Stats.Human || chance<=.5f || picture.ArmourCovers(contact.Position)) continue;
                if (town>=0) townApproaches.Add(contact);
                if (d>best || d==best && nearest is Sighting other && contact.Key>=other.Key) continue;
                nearest=contact;
                best=d;
            }
            if (nearest is not Sighting seen) return null;
            return town>=0 ? TownApproach(towns[town],seen.Position) : Vector2.MoveTowards(center,seen.Position,CheckpointRadius);
        }

        bool CanCheckApproach(Group g) =>
            !g.EnRoute && !g.Posted && !g.LowAmmo && !Notes(g).LightDuty &&
            (g.Role is Role.Line or Role.Guard) && !Engaged(g) && !OnDuty(g);

        // Sent to defend a post he goes into it, which is an order to hold a building.
        bool SentTo(Group g,Vector2 point) => (g.Order==Intent.Move || g.Purpose==MovePurpose.DefendBase) && ReportedTask(g,out var last) &&
            (towns.Count==0 || last.response) && SameGoal(last.point,point);

        bool CheckApproach(Group g,Vector2 point)
        {
            if (!CanCheckApproach(g)) return false;
            if (AtOrHeadingTo(g,point)) return true;
            // A section shifted beside another has covered the approach. A
            // failed entry leaves it open for a different section.
            if (SentTo(g,point)) return !FailedMove(g).HasValue;
            return Task(g,new Direction(g.Id,point,"Contest nearby ground"),200,response:true);
        }

        // Pin a nearby report for a short visit. Do not chase every position
        // update, or repeatedly visit an empty building on the same route.
        bool VisitLocal()
        {
            if (attack.Diversion is Vector2 spot && (now>=attack.ResumeAt || Cleared(spot)))
            {
                if (attack.Visiting>=0) visitedStructures.Add(attack.Visiting);
                Close(ref met,false);
                attack.Diversion=null;
                if (attack.Diverted) attack.Holding=attack.Turning=-1;
                attack.Diverted=false;
                nextDiversion=now+400;
                // Pause the travel clock only for the scheduled visit.
                // Repeated desk must not reset the entire leg's progress.
                attack.ProgressAt+=800;
                // The visit took them off their way. From here on they get closer, not from where they had been before it.
                attack.Measured=-1;
                // With him gone they settle on the stop anew. If he is still there after all, their time on it runs on and
                // they go round.
                if (attack.Arrived>=0 && !ReportedApproach(objective).HasValue) attack.Arrived=now;
            }
            if (!attack.Diversion.HasValue && now>=nextDiversion)
            {
                // Take on whoever is where they pass, a pair by fire and flank.
                // Nobody turns aside for a headquarters and whoever is at it:
                // that is an attack of its own, planned as one.
                float nearest=Skirmish.ContestRadius*Skirmish.ContestRadius;
                bool AtHeadquarters(Vector2 point)
                {
                    foreach (var site in desk.KnownBases.Values)
                        if (site.main && Skirmish.At(point,site.at)) return true;
                    return false;
                }
                // On a stop they hold one of them looks, for as far as he plainly sees from its edge. Only who is further off
                // draws them all.
                float looked=attack.Arrived>=0 ? CheckpointRadius+Look.Close : 14;
                // Infantry without anti-armour or a tank leave reported armour,
                // and the ground it was reported to cover, alone.
                bool armoured=CanFightArmour();
                // What a straggler meets doesn't turn round those who are farther on: nobody gives up more ground for it than that.
                float ground=attack.Arrived>=0 ? float.PositiveInfinity :
                    Vector2.Distance(Nearest(attack.Squads,objective).Position,objective)+Skirmish.ContestRadius;
                // Straight in, and then round the side. Whoever is still there after that is left where he is, and they go on.
                bool Tried(Vector2 point) => attack.Arrived<0 && Operations.FindAll(op=>op.Start>=attack.Launched && op.End>0 &&
                    (op.Kind is Approach.Contest or Approach.Flank) && Skirmish.At(op.Objective,point)).Count>1;
                foreach (var g in attack.Squads)
                {
                    var forward=(objective-g.Position).normalized;
                    void Consider(Vector2 point,Structure building=null)
                    {
                        float d=(point-g.Position).sqrMagnitude;
                        if (d>=nearest || (point-objective).sqrMagnitude<looked*looked ||
                            attack.Arrived<0 && Vector2.Dot(point-g.Position,forward)<-10 || Vector2.Distance(point,objective)>ground || AtHeadquarters(point) || Tried(point) ||
                            !armoured && picture.ArmourCovers(point)) return;
                        if (building!=null && !map.ClearView(g.Position,g.Stats.Eye,building.Center,3.5f,null,building)) return;
                        nearest=d;
                        attack.Visiting=building?.Id ?? -1;
                        attack.Diversion=point;
                    }
                    // Nobody turns round for an unarmed crew out of its vehicle. Whoever has time picks them up.
                    foreach (var c in desk.Contacts.Values)
                        if (c.Stats!=Profile.Crewman && (armoured || !c.Armored))
                            Consider(c.Position);
                    foreach (var site in desk.KnownBases)
                        Consider(site.Value.at);
                    for (int i=0;i<buildings.Count;i++)
                    {
                        var b=buildings[i];
                        if (!b.Holdable || !Skirmish.At(b.Center,g.Position) || visitedStructures.Contains(b.Id) ||
                            (!picture.Theirs(b.BuiltBy) || b.Ring) && desk.OccupiedAt(b.Center)<0) continue;
                        Consider(b.Door,b);
                    }
                }
                if (attack.Diversion.HasValue)
                {
                    attack.ResumeAt=now+800;
                    // A pair takes on what it met by fire and flank: the group
                    // nearer it holds where it is and fires, the other goes round.
                    var near=Nearest(attack.Squads,attack.Diversion.Value);
                    var centre=Vector2.zero;
                    foreach (var g in attack.Squads) centre+=g.Position/attack.Squads.Count;
                    // Fire and flank against a machine gun, or where going
                    // straight in failed nearby; otherwise mostly straight in.
                    bool round=attack.Squads.Count>=2 && (picture.GunNear(attack.Diversion.Value) || Record(attack.Diversion.Value,Approach.Contest)<0 || Luck()<.35f);
                    if (round && PlanFlank(attack.Diversion.Value,centre,near.Position))
                    {
                        Pair(near);
                        Swing();
                        attack.Diverted=true;
                        attack.ResumeAt=now+3000;
                    }
                    Close(ref met,false);
                    met=Open(attack.Diverted ? Approach.Flank : Approach.Contest,attack.Diversion.Value,centre);
                }
            }
            if (!attack.Diversion.HasValue) return false;
            if (attack.Flanking)
            {
                Maneuver();
                // Over once both have gone in.
                if (attack.Phase==2 && now-attack.PhaseAt>=600) attack.ResumeAt=Mathf.Min(attack.ResumeAt,now);
                return true;
            }
            foreach (var g in Attackers) Task(g,new Direction(g.Id,attack.Diversion.Value,"Contest nearby ground"),200);
            Escort();
            return true;
        }

        // One of them is there, and nobody is reported there any more: shot, gone, or it was a wreck.
        bool Cleared(Vector2 spot)
        {
            if (attack.Visiting>=0 || !attack.Squads.Exists(g=>Skirmish.At(g.Position,spot))) return false;
            foreach (var c in desk.Contacts.Values) if (c.CloseTo(spot,now)) return false;
            foreach (var site in desk.KnownBases.Values) if (Skirmish.At(site.at,spot)) return false;
            return true;
        }

        void StartLeg()
        {
            foreach (var n in allNotes) n.Halted=null;
            // A base is taken round the side: one squad fires from the front while the others come in where fewer
            // look. Straight in only alone, or where there is no way round.
            attack.Kind=attack.Stop ? Approach.Stop : objectiveKey!=0 && attack.Squads.Count>1 && PlanFlank(objective,Frontier)
                ? Approach.Flank : Approach.Advance;
            if (attack.Kind==Approach.Flank)
            {
                Pair();
                Swing();
                attack.Approaches.Add(attack.FirePost);
                attack.Approaches.Add(attack.FlankWay);
            }
            else if (!attack.Stop) Plan(objective);
            else attack.Approaches.Add(Vector2.MoveTowards(Frontier,objective,Mathf.Min(48,Vector2.Distance(Frontier,objective)*.55f)));
            // Against an enemy objective the groups first assemble out of its
            // reach on the side they will come from, where its observers can
            // see them gather.
            bool screened=false;
            if (objectiveKey!=0 && !attack.Stop)
            {
                attack.Rally=RallyFor(attack.Flanking ? attack.FirePost : attack.Approaches[0]);
                // All the usual assembly ground can be under a parked gun.
                // Give the staff a chance to send its counter before any advance.
                screened=!attack.Rally.HasValue && picture.CoveringArmour(objective,stationary:true)!=null;
                if (screened) { assembly=Frontier; attack.Released=now; }
            }
            foreach (var g in attack.Squads)
            {
                attack.Committed.Add(g.Id);
                if (attack.Flanking)
                {
                    attack.Axis[g.Id]=g.Id==attack.Holding ? attack.FirePost : FlankStation(g,attack.FlankWay);
                    continue;
                }
                var stage=attack.Approaches[attack.Axis.Count%attack.Approaches.Count];
                if (attack.Approaches.Count==1)
                    stage+=Vector2.Perpendicular((stage-objective).normalized)*Lane(g);
                // A section still out by the old stop can approach the
                // replacement directly, without first marching back to base.
                if (attack.Stop && (g.Position-objective).sqrMagnitude<(stage-objective).sqrMagnitude)
                    stage=g.Position;
                attack.Axis[g.Id]=stage;
                if (!attack.Rally.HasValue && !screened) Task(g,new Direction(g.Id,stage,"Form up"),0);
            }
            attack.Launched=now;
            attack.NewBound(now);
            ++Attacks;
            current=Open(attack.Kind,objective,attack.Flanking ? attack.FirePost : attack.Approaches[0]);
            Operations[current].Main=attack.Flanking ? attack.FlankWay : attack.Approaches[0];
            if (screened) return;
            if (attack.Rally.HasValue && Assemble()) return;
            if (attack.Flanking) Maneuver();
            else Escort();
        }

        // Where an attack assembles: on the line from the objective out
        // through the way it will come in. Leave enough room for the section
        // to form up beyond rifle fire, even before defenders are reported.
        Vector2? RallyFor(Vector2 toward)
        {
            var u=(toward-objective).sqrMagnitude>1 ? (toward-objective).normalized : (home-objective).normalized;
            float reach=Mathf.Min(Person.RifleRange+35,Vector2.Distance(home,objective)*.6f);
            if (reach<70) return null;
            // Nearest the line first; then further out or a little round,
            // never where its reports place the enemy's guns or armour in range.
            foreach (float turn in turns)
            {
                var bearing=Turn(u,turn);
                foreach (float step in steps)
                    if (Ground(objective+bearing*(reach+step),gate,out var at) && !picture.Swept(at))
                    {
                        assembly=at;
                        return at;
                    }
            }
            return null;
        }

        static readonly float[] turns={0,25,-25}, steps={0,-15,-30,20,40};

        // Where a squad stands at a stop: in its own lane across the way it came.
        Vector2 Station(Group g)
        {
            var at=objective+Vector2.Perpendicular((objective-Frontier).normalized)*Lane(g);
            return map.Routes.NearestReachable(objective,at,Travel.Foot,out var open,8) ? open : objective;
        }

        Vector2 RallySpot(Group g) => assembly+Vector2.Perpendicular((assembly-objective).normalized)*Lane(g);

        // Each squad keeps its own lane, far enough from the next that nobody
        // fires through the people in front.
        const float LaneGap=18;

        float Lane(Group g)
        {
            int rank=attack.Squads.FindIndex(other=>other.Id>=g.Id);
            return ((rank<0 ? attack.Squads.Count : rank)-(attack.Squads.Count-1)*.5f)*LaneGap;
        }

        // Release the groups on arrival, or after two minutes with whoever came.
        bool Assemble()
        {
            // A group that has already passed its rally on this same advance
            // should not march back to join it.
            bool AtRally(Group g)
            {
                // Squads mustered at the last stop can start the wide turn together from there.
                if (attack.Flanking && AtMuster(g)) return true;
                var spot=RallySpot(g);
                return attack.Kind==Approach.Advance
                    ? Battlefield.DistanceToLine(g.Position,spot,attack.Axis[g.Id])<20
                    : (g.Position-spot).sqrMagnitude<20*20;
            }
            // Arrival of the last group releases the order, including after a diversion.
            if (attack.Squads.TrueForAll(AtRally) || now-attack.Launched>=2400)
            {
                attack.Rally=null;
                attack.Released=attack.Launched=now;
                attack.NewBound(now);
                var u=(assembly-objective).normalized;
                attack.PhaseLine=null;
                const float regroup=Person.RifleRange+12;
                // A halt just past the assembly ground only holds the squads in the open.
                if (attack.Kind==Approach.Advance && Vector2.Distance(assembly,objective)>=regroup+40)
                    // If a group already reported from the far side, the
                    // intermediate stop has served its purpose.
                    if (Ground(objective+u*regroup,gate,out var line) &&
                        !attack.Squads.Exists(g=>Vector2.Dot(g.Position-line,u)<=0)) attack.PhaseLine=line;
                if (attack.Flanking) Swing();
                return false;
            }
            foreach (var g in Attackers)
                if (!AtRally(g)) Task(g,new Direction(g.Id,RallySpot(g),"Form up"),600);
            Escort();
            return true;
        }

        // Keep a support posting across several reports before reconsidering.
        bool Cover(Group g)
        {
            // With no reported target, snipers and launcher teams can take their turn on the road.
            if (towns.Count==0 && g.Stats.CanCapture && (attack.Squads.Contains(g) ||
                Secured<stops.Length && picture.Contacts.Count==0)) return false;
            // Keep stationary support off the flag rotation. Entering a
            // building or marching to the next flag cancels their work.
            bool fieldTeam=g.Stats.EngineeringTools || g.Stats.Recon;
            if (fieldTeam && g.Posted) return true;
            if (!fieldTeam && !g.Stats.PilotsDrone && !Profile.Indirect(g.Role) &&
                (towns.Count>0 || g.Role!=Role.Sniper && (g.Stats.Raid || !LauncherReady(g)))) return false;
            if (g.Role==Role.Sniper && !g.EnRoute)
            {
                Sighting? mark=null;
                foreach (var seen in picture.Contacts.Values)
                {
                    var c=picture.Latest(seen);
                    if (c.Stats.Human && Job(c,now)==FireJob.Open && (!mark.HasValue || c.At>mark.Value.At)) mark=c;
                }
                if (mark is Sighting exposed)
                {
                    if (FirePosition(map,g,g.Position,ahead,exposed.Position,false) is Vector2 perch)
                        Task(g,new Direction(g.Id,perch,"Cover the approach"),200);
                    return true;
                }
            }
            bool first=posted.Add(g.Role);
            var post=Notes(g).Post ?? default;
            if (g.Stats.PilotsDrone)
            {
                if (map.WeatherAt(now).Grounded || g.FlightState==DroneState.Diving || g.Posted || g.Pending || Riding(g) || g.Riding!=null ||
                    g.Scouting && Adjustment(g,null,now).HasValue) return true;
                if (g.EnRoute)
                {
                    // Only the crew's own walk to a launch post can be cut short.
                    if (ReportedTask(g,out var walk) && walk.point==post.point && ScoutObjective(g) is Vector2 mark &&
                        CanSeeFromPad(g.Position,mark) && !picture.UnderGuns(g.Position) &&
                        Task(g,new Direction(g.Id,g.Position,"Launch scout"),100,urgent:true))
                        Notes(g).Post=(g.Position,now+600);
                    return true;
                }
            }
            if (now<post.until) return true;
            var anchor=first && Secured>0 ? Frontier : own.Depot.Position;
            if (g.Stats.EngineeringTools && own.Works.Count>0)
                anchor=own.Works[0].Focus;
            else if (towns.Count>0)
                anchor=towns[ForwardTown()].Center;
            if (first && g.Role==Role.AntiArmor)
            {
                float best=Skirmish.ContestRadius*Skirmish.ContestRadius;
                bool held=false;
                int latest=-1;
                Vector2 report=default;
                foreach (var c in desk.Contacts.Values)
                {
                    if (!c.Armored) continue;
                    if (c.At>latest) { latest=c.At; report=c.Position; }
                    foreach (var site in own.Sites)
                    {
                        if (site.Lost) continue;
                        float d=(site.Position-c.Position).sqrMagnitude;
                        if (d<best || d==best && (site.Position.x<anchor.x ||
                            site.Position.x==anchor.x && site.Position.y<anchor.y))
                        { best=d; anchor=site.Position; held=true; }
                    }
                }
                if (latest>=0 && !held)
                    anchor=Vector2.MoveTowards(report,g.Position,g.ATWeapon.Effective);
            }
            if (g.Stats.PilotsDrone)
            {
                var pad=ScoutPost(g,desk,anchor);
                if (Hesitates(g,pad.HasValue && !picture.UnderGuns(g.Position),settled:Notes(g).Post.HasValue) || !pad.HasValue) return true;
                NoteTurn(g);
                anchor=pad.Value;
            }
            var back=Back(anchor,home);
            var point=g.Role switch
            {
                Role.Mortar when towns.Count>0=>Vector2.MoveTowards(anchor,home,g.Stats.RangeFor(g.Equipment).min+Town.SearchRadius+20),
                // Near enough to reach everybody at the enemy's yard and no nearer, so that the crew is in place when an
                // attack sets out. Never in front of the squads.
                Role.Mortar when Vector2.MoveTowards(OpponentYard,g.Position,g.Stats.RangeFor(g.Equipment).max-Skirmish.ContestRadius)
                    is var reach && !Beyond(reach,Frontier)=>reach,
                Role.Mortar=>Secured>0 ? Frontier+back*30+side*6 : home+side*6,
                _ when Profile.Battery(g.Role)=>anchor+back*((g.Stats.MinRange+g.Stats.MaxRange)*.5f),
                Role.Drone=>anchor,
                Role.Scout=>anchor-back*16+side*9,
                Role.Engineer=>anchor+back*6,
                Role.Sniper=>anchor+side*9,
                _=>anchor-side*13
            };
            if (g.Reply==OrderReply.Unreachable && FailedMove(g).HasValue && (post.point-point).sqrMagnitude<9)
                point=anchor-(point-anchor);
            point=own.Size.Clamp(point);
            if (map.Routes.NearestReachable(g.Position,point,g.Stats.Travel,out var open,12)) point=open;
            Notes(g).Post=(point,now+600);
            // Whoever mans an outpost there, or is on the way into it, covers it from inside.
            if (g.Order==Intent.Garrison && g.Target>=0 && g.Target<buildings.Count && (g.EnRoute || g.Held>0) &&
                buildings[g.Target] is { Collapsed:false, Service:{ Lost:false, Plan:{ Ring:true } } } manned &&
                Skirmish.NearPlace(manned.Center,point)) return true;
            // Start walking. After town assignments, a free truck can catch the operators on the way.
            Task(g,new Direction(g.Id,point,g.Role is Role.Sniper or Role.Drone or Role.Scout?"Observe post":Profile.Indirect(g.Role)?"Fire position":"Cover services"),200);
            return true;
        }

        // Compare the same light over both lines. A contact reports a team, never the observer's slot.
        void Illuminate()
        {
            if (now<own.NextFlare || own.Supplies<Skirmish.LightCost || !Skirmish.Illumination.LightHours(map.Layout.Id,now)) return;
            float dark=map.SightShare(now);
            float lit=map.SightShare(now,ParachuteFlare.Candela/Laws.Square(ParachuteFlare.Height*Person.FootScale));
            if (lit<=dark) return;
            foreach (var g in desk.Units)
            {
                if (g.Role!=Role.Line || !g.Ready || !Heard(g) || g.Pending || g.Busy || g.Party>=0 ||
                    g.Garrison>=0 || g.PinnedDown || Riding(g) || PlayerOrder(g)) continue;
                var kit=InfantryKit.For(g.Equipment);
                float gain=0;
                int men=0;
                for (int slot=0;slot<g.Reports.Length;slot++)
                {
                    if (!g.Reports[slot].CanReport) continue;
                    var aid=kit.Night(g.Stats,slot);
                    gain+=Laws.Eye.Reach(lit,aid)-Laws.Eye.Reach(dark,aid);
                    ++men;
                }
                if (gain<=0) continue;
                float best=0;
                Vector2 target=default;
                void Consider(Sighting seen)
                {
                    if ((seen.Position-g.Position).sqrMagnitude>Skirmish.LightRange*Skirmish.LightRange) return;
                    float edge=gain/men-(seen.CoverageIn(lit)-seen.CoverageIn(dark));
                    if (edge<=best) return;
                    best=edge;
                    target=seen.Position;
                }
                foreach (var (seen,current) in activeGuns)
                    if (current && !seen.Airborne && seen.Post<0) Consider(seen);
                if (best==0)
                    for (int i=0;i<towns.Count;i++)
                        if (views[i].Challenged && !views[i].Seen.approach.HasValue)
                            Consider(new Sighting(-1,now,null,towns[i].Center,Vector2.zero,Role.Line));
                if (best<=0) continue;
                Orders.Add(Direction.Illuminate(g.Id,target));
                return;
            }
        }

        // A move cancels the old fire order. Cover the first exposed stretch after
        // choosing the moves, while the orders are still on the radio.
        void CoveringFire()
        {
            if (activeGuns.Count==0 && towns.Count==0) return;
            foreach (var g in desk.Units)
            {
                if (!g.Ready || g.Party>=0 || g.Reserved || g.Busy || Riding(g) ||
                    !Heard(g) || PlayerOrder(g)) continue;
                var goal=Notes(g).Last is { } task && task.tick==now ? task.point : Goal(g);
                if (SameGoal(g.Position,goal)) continue;
                bool underFire=g.RecentFire(now);
                bool vehicle=!g.Stats.Human;
                if (vehicle && !CanScreenRetreat(g)) continue;
                var crossing=Vector2.MoveTowards(g.Position,goal,Skirmish.SmokeRange*.5f);
                Sighting? gun=null;
                var best=(true,int.MaxValue,float.PositiveInfinity,int.MaxValue);
                foreach (var (seen,current) in activeGuns)
                {
                    bool firing=seen.Action==Sighting.Activity.Firing;
                    var delta=seen.Position-g.Position;
                    if (vehicle)
                    {
                        if (!RetreatingFrom(g,goal,seen)) continue;
                    }
                    else if (!current || !firing && !underFire ||
                        g.FireFrom!=0 && (g.FireFrom & 1<<Group.Octant(delta))==0) continue;
                    var rank=(!firing,now-seen.At,delta.sqrMagnitude,seen.Key);
                    if (rank.CompareTo(best)>=0 || !vehicle && !picture.InView(seen.Position,crossing) &&
                        !(underFire && picture.InView(seen.Position,g.Position))) continue;
                    best=rank;
                    gun=seen;
                }
                if (vehicle)
                {
                    if (gun is Sighting threat) ScreenRetreat(g,threat);
                    continue;
                }
                // A reported gun takes priority over screening the next exposed street.
                var towards=gun?.Position ?? CrossingThreat(g,goal,crossing);
                if (!towards.HasValue) continue;
                foreach (ref readonly var p in g.Reports)
                    if (p.CanReport && !p.Pinned && p.Building<0 && p.Kit.Carried==Special.Smoke)
                    {
                        var screen=Vector2.MoveTowards(crossing,towards.Value,Skirmish.SmokeRange*.5f);
                        Orders.Add(Direction.Smoke(g.Id,Vector2.MoveTowards(p.Position,screen,Skirmish.SmokeRange-2)));
                        break;
                    }
                if (gun is Sighting danger && danger.Stats.Human) Suppression(g,danger);
            }
        }

        // A section in position is best. On a lone crossing the men still facing the threat can cover the rest of their
        // squad. A method of its own, so that what it asks with is only made where there is somebody to suppress.
        void Suppression(Group g,Sighting danger)
        {
            int cover=Least<(bool,bool,float)>(desk.Units.Count,i=>
            {
                var other=desk.Units[i];
                if (other.Role is not (Role.Line or Role.Guard) || !CanRelieve(other,now) || Riding(other)) return null;
                bool marching=other.EnRoute || other.Pending || Notes(other).Last is { } sent && sent.tick==now;
                return (other==g,marching,(other.Position-danger.Position).sqrMagnitude);
            },fits:i=>picture.InView(desk.Units[i].Position,danger.Position));
            if (cover>=0) Orders.Add(Direction.Suppress(desk.Units[cover].Id,danger.Position));
        }

        bool CanCross(Group g)
        {
            int fit=0;
            foreach (ref readonly var p in g.Reports)
                if (Town.CanHold(p) && now-p.At<CommandPost.Expiry && ++fit==2) return true;
            return false;
        }

        readonly List<(Vector2 at,bool sheltered)> watchPosts=new();

        // Keep both guards in reach of the pickup, with windows on the truck's approach.
        Structure WatchRoad(Group guard,Town town,Vector2 road,Structure first=null)
        {
            if (guard==null) return null;
            Structure best=null;
            var bestRank=(added:-1,lead:float.NegativeInfinity,proximity:float.NegativeInfinity);
            const float range=Person.RifleRange*Person.RifleRange;
            bool Sees(Structure post,int slot,Vector2 at) => (post.Post(slot)-at).sqrMagnitude<range &&
                Look.Through(map,post,slot,at,1.6f,planning:Planning);
            bool Watches(Structure house,Vector2 stop)
            {
                for (int w=0;w<house.Holders.Length;w++)
                    if (Sees(house,w,stop)) return true;
                return false;
            }
            var path=first!=null ? new List<Vector2>() : null;
            System.Span<(Vector2 point,float drive)> stops=stackalloc (Vector2,float)[Town.BlockCount];
            int count=0;
            if (first!=null)
            {
                var start=map.Apron(1);
                var truck=Profile.Roster[(int)Role.Hauler].VehicleFor(own.Faction);
                for (int i=0;i<Town.BlockCount;i++)
                {
                    if (!PickupStreet(town,i,start,out var stop) || Watches(first,stop)) continue;
                    float drive=map.Routes.Plan(start,stop,Travel.Wheel,path,false,null,hull:truck)
                        ? truck.DriveTime(map.Routes.Ride(start,path,0,truck)) : float.NegativeInfinity;
                    stops[count++]=(stop,drive);
                }
            }
            foreach (var b in views[0].Buildings)
            {
                if (!town.Contains(b.Door) || b.BuiltBy!=0 || !b.Holdable || !Structure.Enterable(b.Model) ||
                    Blocked(guard,b) || Hostile(b)) continue;
                int views=0;
                bool pickup=false,street=false;
                for (int w=0;w<b.Holders.Length;w++)
                {
                    bool inside=Sees(b,w,town.Center),outside=Sees(b,w,road);
                    pickup|=inside;
                    street|=outside;
                    if (inside || outside) ++views;
                }
                // Take open cover if most of the squad would be blind indoors.
                if (!pickup || !street || views*2<guard.Present || intercept is Vector2 target && !Watches(b,target) ||
                    picture.UnderGuns(b.Door) ||
                    CrossesFire(guard.Position,b.Door,out _) || !map.Routes.Reachable(guard.Position,b.Door,Travel.Foot)) continue;
                // The driver can change streets. Cover the most new stops, then break ties by headway.
                int added=0;
                float drive=float.NegativeInfinity;
                for (int i=0;i<count;i++)
                {
                    if (!Watches(b,stops[i].point)) continue;
                    ++added;
                    drive=Mathf.Max(drive,stops[i].drive);
                }
                if (added<bestRank.added || added>0 && !map.Routes.Plan(guard.Position,b.Door,Travel.Foot,path)) continue;
                float lead=drive>0 ? drive-Laws.MarchTime(guard.Stats.Speed,Routes.WalkLength(guard.Position,path),guard.Tired) : float.NegativeInfinity;
                var rank=(added,lead,-(b.Door-guard.Position).sqrMagnitude);
                if (rank.CompareTo(bestRank)<=0) continue;
                bestRank=rank;
                best=b;
            }
            if (best==null) return null;
            QueueTask(guard,new Direction(guard.Id,best.Door,"Watch the road",best.Id),
                response:true,town:0,block:town.BlockAt(best.Door));
            available.Remove(guard);
            return best;
        }

        // How many of these places somebody sees from here, or -1 once they can't reach the number asked for.
        int Overlooked(Vector2 from,IReadOnlyList<Vector2> places,int needed)
        {
            int seen=0;
            for (int i=0;i<places.Count;i++)
            {
                if (seen+places.Count-i<needed) return -1;
                if (picture.InView(from,places[i])) ++seen;
            }
            return seen<needed ? -1 : seen;
        }

        void GuardApproach(Town town,Vector2 from)
        {
            var approach=Vector2.MoveTowards(town.Center,from,Town.SearchRadius);
            if (town.Gate)
            {
                approach=town.BlockCenter(Least<float>(Town.BlockCount,i=>town.IsGoal(i) ? (town.BlockCenter(i)-from).sqrMagnitude : null));
            }
            // Once the enemy is seen taking a street there, whoever watches the way in goes to throw him out.
            for (int i=0;i<Town.BlockCount;i++)
                if (town.IsGoal(i) && town.Gate && views[0].Report.Block(i) is { } street && (picture.Theirs(street.Owner) || picture.Theirs(street.Claimant))) return;
            // Keep the posts through dispatch and arrival. Leave failed moves to the normal relief orders.
            bool covered=false;
            foreach (var g in desk.Units)
            {
                if (!g.Ready || now-g.ReportedAt>=CommandPost.Expiry || Incoming(g) is not { response:true } || FailedMove(g).HasValue ||
                    (g.Order==Intent.Garrison ? StalledEntry(g) :
                     !picture.InView(g.Destination,approach) || !map.RefugeGround(g.Destination,out _,out _,own.Side))) continue;
                available.Remove(g);
                covered=true;
            }
            if (covered || views[0].Posts!=0 || views[0].Seen.approach.HasValue) return;
            Group Spare() => Nearest(available,approach,g=>CanCheckApproach(g) && CanRelieve(g,now) && !Riding(g) && CanTask(g,200,false));
            var guard=Spare();
            if (guard==null) return;

            // A stopping place inside town can be hidden from the road into it.
            if (!town.Gate && WatchRoad(guard,town,approach) is Structure first)
            {
                WatchRoad(Spare(),town,approach,first);
                return;
            }
            var aim=intercept ?? approach;
            map.CoverPlaces(town.Gate ? town.Center : approach,own.Side,aim,Town.SearchRadius,watchPosts);
            Vector2? post=null;
            int widest=0;
            foreach (var (p,_) in watchPosts)
            {
                bool nearer=!post.HasValue || (p-guard.Position).sqrMagnitude<(post.Value-guard.Position).sqrMagnitude;
                if (!town.Gate && !nearer || (town.Gate ? !town.BeyondGate(p) : !picture.InView(p,aim)) || !picture.InView(p,approach)) continue;
                // At the gate the post that overlooks the most of both exits comes first, the way there second.
                int seen=town.Gate ? Overlooked(p,town.Exits,nearer ? widest : widest+1) : 0;
                if (seen<0 || picture.UnderGuns(p) || CrossesFire(guard.Position,p,out _) ||
                    !map.Routes.Reachable(guard.Position,p,Travel.Foot)) continue;
                post=p;
                widest=seen;
            }
            if (post is not Vector2 at) return;
            QueueTask(guard,new Direction(guard.Id,at,"Guard the approach",front:(approach-at).normalized),response:true);
            available.Remove(guard);
        }

        void Army(Sighting? threat,Sighting? airThreat,IReadOnlyList<Town> crossing)
        {
            // The enemy at the end of the road is beaten: whoever is still after him comes back, and the road goes to the next.
            if (!Enemy(rival))
            {
                if (attack.Launched>=0)
                {
                    Recall();
                    Finish(false);
                }
                rival=NextRival();
                LayRoad();
            }
            if (attack.Launched>=0 && (objectiveKey>0 && !desk.KnownBases.ContainsKey(objectiveKey-1) ||
                objectiveKey<0 && !own.Sites[-objectiveKey-1].Lost ||
                objectiveKey==0 && !attack.Stop && desk.KnownBases.Count>0)) Finish(false);

            // A building of its own being overrun counts as a threat even unseen.
            Site pressed = null;
            foreach (var site in own.Sites)
                if (!site.Lost && site.Capture > 0 && (pressed == null || site.Plan.Base)) pressed = site;
            if (own.Sites[0].Lost || own.Sites[0].Capture>0) pressed=own.Sites[0];
            Vector2? danger=pressed?.Position ?? threat?.Position;

            var armourTarget=OnBase ? Quarry() : null;
            if (now==1 && towns.Count==0) RideOut();
            var coming=RollCall(danger,pressed!=null,armourTarget!=null);
            CoverAirspace(airThreat);
            if (towns.Count==0) GuardYard(pressed==own.Sites[0]);
            // Whoever guards the yard can go too, while nobody threatens it.
            var spare=danger.HasValue || guards.Count!=1 ? null : guards[0];
            if (SecureVehicles(spare) is Group taker && taker==spare) guards.Clear();

            if (crossing!=null)
            {
                FightForGate(crossing);
                return;
            }
            if (towns.Count>0)
            {
                if (towns.Count>1) ScoutBlocks();
                TownOrders();
                return;
            }
            RunLifts();
            available.RemoveAll(Riding);
            HoldYard(pressed==own.Sites[0]);
            if (danger is Vector2 at)
            {
                // The guards answer for the yard. A base up front calls on the squads there.
                if (!AtHome(at)) MeetThreat(at,pressed,coming);
                if (pressed!=null && attack.Squads.Count==0)
                {
                    if (attack.Launched>=0) Finish(false);
                    DeployVehicles(at,"Support the defence");
                    return;
                }
            }

            if (pressed==null)
            {
                if (attack.Launched>=0) StaffOutposts();
                RaidOtherBases();
            }
            FollowIn();
            if (attack.Launched>=0 && attack.Squads.Count==0) Finish(!attack.Stop || attack.Committed.Count>0);
            // Routine staffing can wait for a quiet report. A section briefly
            // stationary in a fight is not idle. Urgent recalls and recovery
            // are handled above and player orders never pass through here.
            var line=pressed!=null ? Frontier : MoveUp();
            if (attack.Squads.Count>0) Fight(armourTarget);
            else if (!SetOut())
                // Vehicles wait where the next attack starts. One that stood by the nearest squad stood by the
                // home guard, and the attack left without it. One beyond the last squad covers that one on the way
                // in. On its own way in it finishes its leg first, but never one to a squad that is gone.
                for (int i=0;i<armour.Count;i++)
                {
                    if (LooksAhead(armour[i])) continue;
                    bool beyond=Beyond(armour[i].Position,line);
                    if (beyond && armour[i].EnRoute && Beyond(armour[i].Position,armour[i].Destination)) continue;
                    Support(armour[i],beyond ? line : Frontier,"Support the line",i);
                }
        }

        // The flag is public. A look at one of its blocks is only worth its share of the income.
        float UnseenShare(int i,int block)
        {
            var town=towns[i];
            foreach (var seen in picture.Contacts.Values)
                if (Visual(seen) && town.BlockAt(seen.Position)==block) return 0;
            var report=views[i].Report;
            var last=report.Last(block);
            // Age a street report at the pace of an infantryman until we know who is there.
            var foot=new Sighting(-1,last.At,null,town.BlockCenter(block),default,Role.Line);
            float known=last.State==null ? 0 : Laws.ReportChance(foot,now,Laws.MarkerRadius);
            return known>.5f ? 0 : (1-known)/report.Required(town.Owner);
        }

        bool CanScout(Group g)
        {
            if (g.ActiveOrder || g.Details.Pause!=OrderPause.None || g.Entry.Active || Notes(g).LightDuty || !CanTask(g,200,false) ||
                !CanRelieve(g,now) || Riding(g) || NeedsRest(g)) return false;
            for (int i=0;i<towns.Count;i++)
                if (OnPost(g,towns[i],now)>=0 && (!views[i].Report.SecureFor(own.Alliance) ||
                    views[i].Challenged || views[i].Seen.approach.HasValue)) return false;
            return true;
        }

        bool Visual(in Sighting seen) => !seen.ByEar && desk.IsContact(seen,now);

        // A retained fix is a place to look, never permission to fire.
        Vector2? SearchSector() => SearchSector(out _);

        Vector2? SearchSector(out bool sight)
        {
            sight=false;
            if (towns.Count<2 || !Fought) return null;
            Sighting? clue=null;
            foreach (var seen in picture.Contacts.Values)
            {
                if (seen.Airborne) continue;
                if (Visual(seen))
                {
                    sight=true;
                    return null;
                }
                if (clue==null || seen.At>clue.Value.At || seen.At==clue.Value.At && seen.Key<clue.Value.Key) clue=seen;
            }
            if (clue.HasValue) return clue.Value.Position;
            int front=Least<(bool,float,float)>(towns.Count,i=>
                Quiet(i) && views[i].Empty ? null :
                (!views[i].Challenged,-views[i].Known,(towns[i].Center-home).sqrMagnitude));
            return front<0 ? null : towns[front].Center;
        }

        bool Fought => desk.Units.Exists(g=>g.LastFireReport>=0);

        bool OutnumberedOnFlags()
        {
            // A force that can garrison a majority can win by taking towns. Keep its squads in the plan.
            int squads=desk.Units.FindAll(g=>g.Stats.CanCapture && g.Ready && !g.Safe && g.Party<0 && !NeedsRest(g)).Count;
            foreach (var job in own.Queue) if (!job.Fleet && job.Stats.CanCapture) ++squads;
            if (2*squads>towns.Count) return false;
            int theirs=0;
            foreach (var town in towns)
                if (town.Income!=0 && town.Income!=own.Alliance) ++theirs;
            // Risk a quiet guard only when even taking all the open flags would leave us behind.
            return 2*theirs>towns.Count;
        }

        bool InTown(Vector2 point)
        {
            foreach (var town in towns) if (town.Contains(point)) return true;
            return false;
        }

        bool KeepPatrol(Group g,Vector2? sector)
        {
            if (!g.Stats.CanCapture || !g.Ready || !Heard(g) || Incoming(g) is not { response:true, town:<0 } trip ||
                g.Order!=Intent.Garrison && InTown(trip.point) || StalledEntry(g) || FailedMove(g).HasValue ||
                Engaged(g) || picture.UnderGuns(trip.point)) return false;
            if (sector is Vector2 at && !Look.InReach((trip.point-at).sqrMagnitude,
                Laws.SurveySight(g,g.Order==Intent.Garrison,map,now))) return false;
            if (g.Pending || g.Entry.Active || Advancing(g,-1)) return true;
            if (g.EnRoute || (g.Order==Intent.Garrison ? !AtTarget(g) : !AtOrHeadingTo(g,trip.point))) return false;

            // The arrival report puts them at the lookout. The next roll call carries what they saw there.
            var notes=Notes(g);
            notes.Halted??=g.ReportedAt;
            return g.ReportedAt==notes.Halted;
        }

        void ScoutBlocks()
        {
            var sector=SearchSector(out bool sight);
            if (!sector.HasValue && !sight && Fought) return;
            // A glimpse elsewhere cancels a new search without turning a patrol around mid-march.
            if (desk.Units.Find(g=>KeepPatrol(g,sector)) is Group patrol)
            {
                available.Remove(patrol);
                armour.RemoveAll(g=>Incoming(g) is { response:true,town:<0 } escort &&
                    SameGoal(escort.point,patrol.Destination) && !FailedMove(g).HasValue);
                return;
            }
            if (sight) return;
            if (sector is Vector2 target && desk.Units.Exists(g=>WatchingSector(g,target))) return;
            // A march to an overlooking position already has eyes on the way.
            if (sector is Vector2 looking && desk.Units.Exists(g=>g.Ready && Heard(g) && !g.Stats.PilotsDrone && g.Stats.DirectRange>0 &&
                !Riding(g) && (g.EnRoute || g.Pending) && !FailedMove(g).HasValue &&
                picture.InView(g.Destination,looking,Laws.SurveySight(g,g.Order==Intent.Garrison,map,now)))) return;
            if (available.Exists(Engaged) || !sector.HasValue && !OutnumberedOnFlags()) return;

            int search=sector is Vector2 lead ? Least<float>(towns.Count,i=>(towns[i].Center-lead).sqrMagnitude) : -1;
            // The guard is already watching a secure town with no reported approach.
            if (search>=0 && Quiet(search) && views[search].Report.SecureFor(own.Alliance)) return;
            Group scout=null;
            Direction order=default;
            float best=float.PositiveInfinity;
            foreach (var g in available)
            {
                if (!CanScout(g)) continue;
                if (sector is Vector2 at)
                {
                    if (Incoming(g) is { response:true }) continue;
                    // Leave a quiet flag its last guard, as for a push.
                    if (UnrelievedPost(g,desk,now) is { } guard && !desk.Units.Exists(other=>other!=g &&
                        !other.Pending && !other.EnRoute && other.Stats.CanCapture && CanRelieve(other,now) &&
                        OnPost(other,towns[guard.town],now)>=0)) continue;
                    Consider(towns[search],at,1);
                }
                for (int i=0;i<towns.Count;i++)
                {
                    var town=towns[i];
                    if (search>=0 ? i!=search : town.Income==0 || town.Income==own.Alliance || town.Income!=town.Owner) continue;
                    for (int b=0;b<Town.BlockCount;b++) Consider(town,town.BlockCenter(b),UnseenShare(i,b));
                }

                void Consider(Town town,Vector2 point,float share)
                {
                    if (share==0) return;
                    var room=LookoutHouse(g,town,point);
                    var post=room?.Door ?? (sector==point ? GroundLookout(g,point) : null);
                    if (post is not Vector2 lookout) return;
                    float cost=Walk(g,Departure(g),lookout)/share;
                    if (cost>=best) return;
                    best=cost;
                    scout=g;
                    order=new Direction(g.Id,lookout,"Scout block",room?.Id??-1,front:(point-(room?.Center??lookout)).normalized);
                }
            }
            // A patrol that would arrive after the assault cannot scout its approach.
            if (scout!=null && search>=0)
            {
                float arrival=Walk(scout,Departure(scout),order.Point);
                foreach (var g in desk.Units)
                    if (g.Stats.CanCapture && g.Ready && Heard(g) && Advancing(g,search) &&
                        Walk(g,g.Position,g.Destination)<=arrival) return;
            }
            if (scout!=null && Task(scout,order,200,response:true))
            {
                Notes(scout).Halted=null;
                available.Remove(scout);
                if (search>=0) EscortScout(order.Point,search);
            }
        }

        // Which ground outside the towns looks on the place a patrol is wanted for: 1 does, 2 doesn't. Every free squad asks
        // about the same place and the same few thousand metres, review after review.
        [LanLocal("Follows from the ground")] byte[] overlooks;
        [LanLocal("The place and the ground it is known for")] (Vector2 at,int sight) watched;

        bool Overlooks(Vector2 from,Vector2 at)
        {
            bool Seen() => !InTown(from) && map.ClearView(from,1.6f,at,1.4f,Planning);
            int x=(int)from.x, y=(int)from.y;
            // Only the middle of a metre stands for it.
            if (!from.Equals(new Vector2(x+.5f,y+.5f))) return Seen();
            if (!watched.Equals((at,map.SightRevision)))
            {
                watched=(at,map.SightRevision);
                overlooks??=new byte[map.Size.Width*map.Size.Height];
                System.Array.Clear(overlooks,0,overlooks.Length);
            }
            ref byte known=ref overlooks[y*map.Size.Width+x];
            if (known==0) known=(byte)(Seen() ? 1 : 2);
            return known==1;
        }

        Vector2? GroundLookout(Group g,Vector2 point)
        {
            var from=Departure(g);
            float reach=Mathf.Min(g.Stats.DirectRange,Laws.SurveySight(g,false,map,now));
            float limit=map.SightLimit(now,reach);
            var near=Vector2.MoveTowards(point,from,Mathf.Min(reach,Town.SearchRadius));
            return map.Routes.NearestReachable(from,near,Travel.Foot,out var post,
                // Hardly any way there passes. Whether the place is under fire, from nearly as many people, comes last.
                accept:p=>Look.InReach((p-point).sqrMagnitude,limit) && Overlooks(p,point) && Unseen(from,p) && !picture.UnderGuns(p)) && !AtOrHeadingTo(g,post) ? post : null;
        }

        // The first shelter on our way with a window that can cover the post.
        Structure LookoutHouse(Group g,Town town,Vector2 point)
        {
            var from=Departure(g);
            if (!map.Routes.Nearest(from,Travel.Foot,out var start,4)) return null;
            float reach=Mathf.Min(g.Stats.DirectRange,Laws.SurveySight(g,true,map,now));
            float way=(from-point).sqrMagnitude;
            int best=Least<float>(buildings.Count,i=>i!=g.Garrison && (from-buildings[i].Door).sqrMagnitude is var d && d<way ? d : null,fits:i=>
            {
                var b=buildings[i];
                if ((b.Center-point).sqrMagnitude>reach*reach || b.BuiltBy!=0 ||
                    !b.Holdable || b.Capacity<g.Present || !Structure.Enterable(b.Model) ||
                    town.Contains(b.Door) || town.Contains(b.Center) || Blocked(g,b) ||
                    Hostile(b) || !Unseen(from,b.Door)) return false;
                for (int j=0;j<b.Holders.Length;j++)
                    if (b.Available(j) && Look.InReach((b.Post(j)-point).sqrMagnitude,reach) &&
                        Look.Through(map,b,j,point,Skirmish.ObservationHeight,planning:Planning))
                        return map.Routes.Reachable(start,b.Door,Travel.Foot);
                return false;
            });
            return best<0 ? null : buildings[best];
        }

        // A battle that opens with squads aboard starts at the edge of the town between the two yards. Nobody stands on the
        // road before it yet, so its first stop needs no visit.
        void RideOut()
        {
            if (!desk.Units.Exists(static g=>g.Riding!=null)) return;
            stops[0]=way.At(way.Abeam(middle)-Town.SearchRadius);
            Secured=1;
            foreach (var g in desk.Units) if (MountedArrival(g)) Ride(g,-1,-1);
        }

        bool OnBase => attack.Launched>=0 && objectiveKey!=0 && !attack.Stop;

        bool SentForService(int group)
        {
            foreach (var d in Orders)
                if (d.Group==group && d.Purpose==MovePurpose.Service) return true;
            return false;
        }

        // Who is free for what: squads, vehicles, teams against armour. Whoever can't go on is looked after first.
        // Returns what is on its way to the threatened site already.
        int RollCall(Vector2? danger,bool pressed,bool armoured)
        {
            available.Clear();
            answering.Clear();
            armour.Clear();
            posted.Clear();
            hunters.Clear();
            foreach (var view in views) view.Relief=0;
            int pendingDefenders=0;
            foreach (var g in desk.Units)
            {
                if (g.Party>=0 || !g.Ready || !Heard(g))
                {
                    attack.Squads.Remove(g);
                    continue;
                }
                if (g.Stats.Human && g.Stats.CanCapture && (g.Purpose==MovePurpose.Service && g.ActiveOrder || SentForService(g.Id))) continue;
                // Outside Town Control the escort's first support position is the drop.
                if (towns.Count==0 && g.Issued==0 && g.Riding is { Role:Role.IFV, EnRoute:false } driver &&
                    driver.AllowsDispatch && LiftOf(driver)==null && ReportedTask(driver,out var trip))
                {
                    armour.Remove(driver);
                    Orders.Add(Direction.Unload(driver.Id));
                    QueueTask(g,new Direction(g.Id,trip.point,"Support the advance"));
                }
                // A player may have taken over and handed the side back. An
                // interrupted assignment isn't a loss of the other guard.
                if (g.Reserved || g.Busy || PlayerOrder(g) || Securing(g) || Overrunning(g) || LiftOf(g)!=null)
                {
                    if (attack.Squads.Remove(g) && attack.Stop && !NeedsRest(g)) attack.Committed.Remove(g.Id);
                    continue;
                }
                // A moving escort gets a new point every review. Finish the first trip so the squad can get out.
                if (HasMountedSquad(g) && (towns.Count>0 || g.Disabled || g.EnRoute && ReportedTask(g,out _)))
                {
                    if (g.Disabled && !g.Pending) Orders.Add(Direction.Unload(g.Id));
                    continue;
                }
                if (g.Disabled || g.Stats.FieldRepairs && OnRun(g.Id)) continue;
                if (g.Stats.Helicopter)
                {
                    FlySupport(g);
                    continue;
                }
                if ((g.Armored || g.Vehicle?.OpenGun==true) && (g.Damaged || Repairing(g)) &&
                    WithdrawForRepairs(g,pressed || danger is Vector2 atRisk &&
                        (g.Position-atRisk).sqrMagnitude<70*70 || UnrelievedPost(g,desk,now).HasValue)) continue;
                if (towns.Count==0 && !Closing(g) && DivertMarch(g)) continue;
                if (g.Pending)
                {
                    if (armoured && LauncherReady(g) && Incoming(g).HasValue) hunters.Add(g);
                    if (g.Stats.DirectArmor)
                    {
                        // Keep the same escort slot until the radio replies.
                        // Support already skips issuing a second order.
                        if (!g.EmptyAmmo && !Notes(g).Recovering.HasValue && !Repairing(g) && !OnRun(g.Id)) armour.Add(g);
                        continue;
                    }
                    posted.Add(g.Role);
                    if (g.Purpose==MovePurpose.DefendBase) pendingDefenders+=g.Present;
                    else if (g.Stats.CanCapture && !Notes(g).Recovering.HasValue) answering.Add(g);
                    continue;
                }
                if (g.Role is Role.Hauler or Role.Ambulance) continue;
                if (g.Role==Role.Medic && OnDuty(g)) continue;
                if (AvoidArmour(g) || Recovers(g) || FireSupportTask(g)) continue;
                if (g.Stats.DirectArmor)
                {
                    if (!OnRun(g.Id)) armour.Add(g);
                    continue;
                }
                // A launcher team that is up front goes with every attack on a base. Sent for once the
                // tank was reported, it came when the attack had already been called off.
                if (LauncherReady(g) && (armoured || OnBase &&
                    Vector2.Distance(g.Position,objective)<Vector2.Distance(Frontier,objective)+80)) { hunters.Add(g); continue; }
                if (g.Role==Role.Medic || Cover(g)) continue;
                if (!g.Stats.CanCapture) continue;
                if (towns.Count>0)
                {
                    available.Add(g);
                    continue;
                }
                // Acknowledging a defence order must not free its place while the squad is still marching.
                if (danger is Vector2 target && g.Purpose==MovePurpose.DefendBase && g.EnRoute &&
                    SentTo(g,target) && !FailedMove(g).HasValue)
                {
                    pendingDefenders+=g.Present;
                    continue;
                }
                if (g.Order==Intent.Garrison && g.Target>=0 && g.Target<buildings.Count &&
                    buildings[g.Target].Service is { Lost:false, Plan:{ Ring:true } } && !buildings[g.Target].Collapsed &&
                    (g.EnRoute || g.Held>0) && !FailedMove(g).HasValue && !pressed && MayMan(g,buildings[g.Target])) continue;
                available.Add(g);
            }
            return pendingDefenders;
        }

        // Hurt or out of rounds: on the way to treatment or stores, or waiting for them.
        bool Recovers(Group g)
        {
            // An assault that has gone in succeeds or is called off together.
            // One squad turning back leaves the rest to the same guns.
            bool entering=intercept.HasValue && g.EnRoute && Incoming(g) is { response:true } && !FailedMove(g).HasValue;
            bool casualties=NeedsRest(g) && !(g.Present>1 && (attack.Squads.Contains(g) || entering));
            bool low=g.LowAmmo;
            var notes=Notes(g);
            var driver=notes.Supplier;
            bool delivery=driver!=null && low;
            var relief=(casualties || low) && !notes.Recovering.HasValue ? UnrelievedPost(g,desk,now) : null;
            bool lastGuard=relief.HasValue;
            if (relief is { } reliefPost)
            {
                views[reliefPost.town].Relief|=1<<reliefPost.block;
                // Hurt or low, it still holds its quarter, and an empty quarter goes to the enemy.
                // It stays until another squad stands there. With nothing left to fire it gives a
                // delivery time to arrive, longer under fire, then goes for stores itself.
                if (!g.EmptyAmmo) notes.Unrelieved=now;
                int since=notes.Unrelieved??=now;
                int wait=Town.Grace*Production.TicksPerSecond;
                if (!g.EmptyAmmo || now-since<wait || now-since<2*wait && (delivery || g.PinnedDown || Engaged(g)) ||
                    Stocked(g.Position,g.Stats.RoundCost)) return true;
                delivery=false;
            }
            else if (towns.Count>0 && notes.Unrelieved.HasValue)
            {
                notes.Unrelieved=null;
                delivery=false;
            }
            // It is judged where it stops for help, never in passing. Only a change in strength buys more time there,
            // and when nothing changes any more it is too worn to attack.
            bool helped=!g.EnRoute && Helped(g,Departure(g));
            if (casualties && !low && helped)
            {
                var stay=notes.Recovering ?? (Departure(g),now+Patience);
                if (now<stay.until)
                {
                    attack.Squads.Remove(g);
                    notes.Recovering=stay;
                    return true;
                }
                notes.Recovering=null;
                notes.LightDuty=true;
                casualties=false;
            }
            if (casualties || low && (!delivery || g.EmptyAmmo))
            {
                bool dry=!casualties && !lastGuard && g.Stats.Human && g.EmptyAmmo;
                if (dry && (delivery && (g.PinnedDown || g.Entry.Active || OnDuty(g)) ||
                    g.ReportedSupply.stock>0 && Engaged(g))) return true;
                attack.Squads.Remove(g);
                if (!casualties) attack.Committed.Remove(g.Id);
                // Wait for the driver to stop before choosing a meeting point.
                if (!casualties && delivery)
                {
                    int reach=own.HandoverReach(driver.Stats);
                    bool parked=RunOf(driver)?.TransferAt>=0 && !driver.Pending && !driver.EnRoute;
                    if (!parked || (g.Position-driver.Position).sqrMagnitude<=reach*reach)
                    {
                        if (g.EnRoute && (!parked || (g.Destination-driver.Position).sqrMagnitude>reach*reach))
                            Task(g,new Direction(g.Id,g.Position,"Wait for stores"),100,true);
                        return true;
                    }
                    if (!FailedMove(g).HasValue && ParkBeside(g,driver.Position,out var meet))
                    {
                        Task(g,new Direction(g.Id,meet,"Meet supply truck"),100,true);
                        return true;
                    }
                    if (g.Stats.Human)
                    {
                        // A new contact can close a route the squad has already started.
                        if (g.EnRoute) Task(g,new Direction(g.Id,g.Position,"Wait for stores"),100,true);
                        return true;
                    }
                }
                if (Boxed(g) || RecoveryPoint(g,low,lastGuard) is not Vector2 at) return true;
                if (notes.Recovering is { } agreed && KeepsStop(g,agreed.at,at,false)) at=agreed.at;
                // Hurt or out of rounds, it waits in cover until nobody fires at it, no gun has its door in view and the straight way back is clear.
                if (!AtOrHeadingTo(g,at) && (!CanTask(g,100,false) ||
                    g.Garrison>=0 && (Engaged(g) || picture.UnderGuns(Departure(g))) || !SafeWithdrawal(Departure(g),at))) return true;
                notes.Recovering=(at,now+Patience);
                Task(g,new Direction(g.Id,at,"Recover and resupply"),100);
                return true;
            }
            if (notes.Recovering is { } visit)
            {
                // Fit to fight again, it still waits for whoever is about to join or to get up.
                if (g.EnRoute ? now<visit.until+900 : now<visit.until && helped) return true;
                notes.Recovering=null;
            }
            return false;
        }

        // A transient contact must not suspend the rest of the decision
        // cycle. Keep existing commitments unless a site is being lost.
        void MeetThreat(Vector2 at,Site pressed,int coming)
        {
            float needed=picture.Against(at,Skirmish.ContestRadius,pressed!=null ? 1 : 0)-coming;
            // Reserve a place only for an order we can actually send,
            // or a group already at (or bound for) the requested point.
            bool CanRespond(Group g) => AtOrHeadingTo(g,at) || CanTask(g,120,true);
            // Out of an attack only somebody who gets there before it has fallen. While one of ours is in it, it stands longer.
            float stands=0, reach=pressed?.CaptureReach ?? 0;
            if (pressed!=null)
                stands=desk.Units.Exists(g=>g.Ready && g.Stats.Human && (g.Position-at).sqrMagnitude<reach*reach) ? Stand :
                    (1-pressed.Capture)*Site.CaptureSeconds;
            bool InTime(Group g) => pressed!=null && Laws.MarchTime(g.Stats.Speed,Mathf.Max(0,Vector2.Distance(g.Position,at)-reach),g.Tired)<=stands;
            while (needed>0)
            {
                if (Nearest(available,at,g=>CanRespond(g) && (!attack.Squads.Contains(g) || InTime(g))) is not Group nearest) return;
                if (attack.Squads.Remove(nearest) && attack.Stop) attack.Committed.Remove(nearest.Id);
                available.Remove(nearest);
                Task(nearest,Direction.DefendBase(nearest.Id,at),120,true);
                // A squad already inside has not stopped the capture.
                if (pressed==null || !AtOrHeadingTo(nearest,at) || nearest.EnRoute) needed-=nearest.Present;
            }
        }

        // Everybody else gathers at the last stop for the next attack, in a house if there is one, out of the
        // shelling. Whoever is too worn to go stays where recruits can reach him. Returns how far out the last one is.
        Vector2 MoveUp()
        {
            var line=Frontier;
            foreach (var g in available)
            {
                if (attack.Squads.Contains(g) || Notes(g).LightDuty || Engaged(g) || AtMuster(g)) continue;
                if (Beyond(g.Position,line)) line=g.Position;
                if (Ride(g,-1,-1)) continue;
                Task(g,ToMuster(g),600);
            }
            return line;
        }

        // On foot or off the truck, everybody waits in a house of his own while there is one.
        Direction ToMuster(Group g) => Strongpoint(g,Gathering) is Structure shelter ?
            new Direction(g.Id,shelter.Door,NamedTask("Hold ",shelter.Name),shelter.Id) : new Direction(g.Id,Gathering,"Move up");

        // Which way it is from here to there, or back from the front if it is the same place.
        Vector2 Back(Vector2 from,Vector2 to) => (to-from).sqrMagnitude>1 ? (to-from).normalized : -ahead;

        // While the squads still come up, the gun that is furthest ahead drives on to the next stop and looks who is there, for
        // as long as nobody has been reported anywhere. It stays there, and the attack takes it along.
        bool LooksAhead(Group gun)
        {
            if (!attack.Stop) return false;
            if (gun.Task==LookAhead) return true;
            if (picture.Contacts.Count>0 || armour.Exists(static g=>g.Task==LookAhead) || Nearest(armour,objective)!=gun ||
                !map.Routes.NearestReachable(gun.Position,objective,gun.Stats.Travel,out var at)) return false;
            Task(gun,new Direction(gun.Id,at,LookAhead),0);
            return true;
        }

        const string LookAhead="Look ahead";

        bool Beyond(Vector2 at,Vector2 line) => (at-home).sqrMagnitude>(line-home).sqrMagnitude;

        // Everybody who is free and has come up goes, once there are enough of them.
        bool SetOut()
        {
            if (!Choose() || !Mustered()) return false;
            foreach (var g in available)
                if (!Notes(g).LightDuty && AtMuster(g)) attack.Squads.Add(g);
            StartLeg();
            return true;
        }

        // The attack under way: give it up, go round, take out the tank first, hold the stop, form up or go in.
        [LanLocal("Set by every review from the reported armour.")] Threat quarry;
        // The tank that covers the objective. Nobody plans a hunt round one that drives about, but an attack that is on one
        // stays on it wherever it shifts to there.
        Threat Quarry()
        {
            var t=picture.Threats.Find(t=>t.Key==attack.Quarry && (Skirmish.At(t.At,objective) || picture.Covers(t,objective))) ??
                picture.CoveringArmour(objective,stationary:true);
            attack.Quarry=attack.Launched>=0 && t!=null ? t.Key : -1;
            return t;
        }

        void Fight(Threat armourTarget)
        {
            var (left,near,distance)=Progress();
            // Movement is reported for the whole group, position for its
            // leader. Entering the stop prevents a diversion before anyone settles.
            bool entered=false;
            Group guard=null;
            if (attack.Stop && !attack.Diversion.HasValue)
            {
                bool middle=false;
                foreach (var g in Attackers)
                {
                    // The outer lanes lie outside the stop. With nobody in the middle whoever stands in his holds it from there,
                    // instead of waiting for those it was meant for.
                    bool inside=InsideStop(g.Position);
                    if (!inside && !InLane(g)) continue;
                    entered=true;
                    if (inside ? !Settled(g) : middle) continue;
                    if (guard==null || inside && !middle || !CanCheckApproach(g)) guard=g;
                    middle|=inside;
                }
                if (guard!=null && attack.Arrived<0) attack.Arrived=now;
            }
            if (GivenUp(left,distance)) return;
            if (attack.Rally.HasValue && !attack.Diversion.HasValue && Assemble()) return;
            quarry=armourTarget;
            if (attack.Flanking && !attack.Diversion.HasValue)
            {
                Maneuver();
                return;
            }
            if (attack.Stop && (entered || attack.Arrived>=0))
            {
                // Nobody stands about on a stop with somebody beside it: once two are there and nobody is still walking in they
                // take him on like anybody met on the road. A squad on its own doesn't leave the stop.
                bool pair=attack.Squads.Count>=2;
                if (attack.Diversion.HasValue && !pair) attack.ResumeAt=now;
                if (attack.Arrived>=0 && (attack.Diversion.HasValue ||
                    pair && !attack.Squads.Exists(static g=>g.EnRoute || g.Pending) && ReportedApproach(objective).HasValue) && VisitLocal()) return;
                HoldCheckpoint(guard);
                return;
            }
            if (attack.Arrived<0 && VisitLocal()) return;
            if (!attack.Stop && objectiveKey==0 && attack.Attacking>=0 && distance<CheckpointRadius)
            {
                Finish(false);
                return;
            }
            if (attack.Attacking>=0 || near*3>=attack.Squads.Count*2 || near>0 && now-attack.Launched>1200) GoIn();
            else FormUp();
            Escort();
        }

        // Fresh sections can take a different exposed base while the column fights for its objective.
        void RaidOtherBases()
        {
            if (!OnBase || desk.KnownBases.Count<2) return;
            foreach (var (_,id,defenders) in RaidSites())
            {
                var site=desk.KnownBases[id];
                float raiders=Allied(site.at);
                foreach (var g in desk.Units)
                    if (g.Ready && Heard(g) && !Committed(g.Id) && g.Purpose==MovePurpose.Attack &&
                        Skirmish.At(Goal(g),site.at) && !FailedMove(g).HasValue)
                    {
                        raiders+=Men(g);
                        available.Remove(g);
                    }
                while (raiders<defenders)
                {
                    var section=Nearest(available,site.at,g=>!Committed(g.Id) && !Notes(g).LightDuty && !Tied(g) &&
                        !g.EnRoute && !g.Posted && CanTask(g,200,false) && !FailedMove(g).HasValue &&
                        map.Routes.Reachable(g.Position,site.at,Travel.Foot));
                    if (section==null || Laws.Odds(raiders+Men(section),defenders)<Lost) break;
                    available.Remove(section);
                    if (Task(section,Direction.Attack(section.Id,site.at),200)) raiders+=Men(section);
                }
            }
        }

        // Only reports of secondary bases with no more than the expected guard get first call.
        internal List<(bool later,int id,float defenders)> RaidSites()
        {
            var sites=new List<(bool,int,float)>(desk.KnownBases.Count);
            foreach (var (id,site) in desk.KnownBases)
            {
                if (id+1==objectiveKey || BeyondStop(site.at) || picture.ArmourCovers(site.at)) continue;
                float defenders=picture.Against(site.at,Skirmish.ContestRadius,1);
                sites.Add((Style==Habit.Nadir && (site.main || defenders>Laws.Quarter),id,defenders));
            }
            sites.Sort(); // The same reports can arrive in different orders on different peers.
            return sites;
        }

        // An outpost needs a squad fit for the attack only while the enemy is reported near it. Otherwise whoever is too worn
        // to attack holds it, where recruits can reach him, or nobody does.
        bool MayMan(Group g,Structure post) => Notes(g).LightDuty || Threatened(post);
        bool Threatened(Structure post) => picture.Against(post.Door,Skirmish.ContestRadius,0)>0;

        // A booking or a section on the road reserves the door. Only the roll call says who got inside.
        void StaffOutposts()
        {
            foreach (var site in own.Sites)
            {
                if (site.Lost || !site.Plan.Ring || site.Host is not { Collapsed:false } post ||
                    claimed.ContainsKey(post.Id) || Hostile(post) || picture.UnderGuns(post.Door)) continue;
                var crew=Nearest(available,post.Door,g=>!g.EnRoute && !g.Posted && !Tied(g) && MayMan(g,post) &&
                    CanSpare(g,desk,now,post) && CanTask(g,200,false) && !Blocked(g,post) &&
                    !CrossesFire(g.Position,post.Door,out _) && map.Routes.Reachable(g.Position,post.Door,Travel.Foot));
                if (crew!=null && Task(crew,new Direction(crew.Id,post.Door,NamedTask("Man ",post.Name),post.Id),200))
                    available.Remove(crew);
            }
        }

        // Once the others go in for a base, whoever has come up to the last stop since they left follows them, straight from
        // there. The attack isn't over while he is on his way. To the next stop he follows them at once, so that nobody
        // has the whole way before him when it is taken.
        void FollowIn()
        {
            // Until enough of them are together nobody has set out, and there is nothing to join.
            if (attack.Launched<0 || (attack.Stop ? attack.Arrived>=0 : !OnBase || !attack.GoneIn)) return;
            foreach (var g in available)
            {
                if (attack.Squads.Contains(g) || Notes(g).LightDuty || !AtMuster(g)) continue;
                int after=attack.Squads.FindIndex(other=>other.Id>g.Id);
                attack.Squads.Insert(after<0 ? attack.Squads.Count : after,g);
                attack.Committed.Add(g.Id);
                attack.Axis[g.Id]=attack.Goals[g.Id]=g.Position;
                attack.Arrived=-1;
            }
        }

        // How much is left of the attack, how many have reached their place, and how far the rest still has to go.
        internal (int left,int near,float distance) Progress()
        {
            bool closingPair=attack.Flanking && attack.Phase==2 && !attack.Diversion.HasValue;
            int left=0, near=0;
            float distance=0;
            foreach (var g in attack.Squads)
            {
                left += Strength(g);
                var stage=attack.Axis[g.Id];
                if ((g.Position-stage).sqrMagnitude < 22*22 ||
                    (g.Position-objective).sqrMagnitude<(stage-objective).sqrMagnitude) ++near;
                var next=objective;
                if (attack.Rally.HasValue) next=RallySpot(g);
                else if (!closingPair && attack.Flanking && attack.Goals.TryGetValue(g.Id,out var goal)) next=goal;
                else if (!closingPair && attack.Attacking<0) next=stage;
                distance+=Vector2.Distance(g.Position,next);
            }
            distance=attack.Squads.Count==0 ? float.PositiveInfinity : distance/attack.Squads.Count;
            // Their distance is the average, and it jumps when one of them falls or another joins. That is no step, forward or back.
            if (attack.Squads.Count!=attack.Measured)
            {
                if (attack.BestDistance<float.PositiveInfinity) attack.BestDistance=distance;
                attack.Measured=attack.Squads.Count;
            }
            if (!attack.Diversion.HasValue && distance<attack.BestDistance-5)
            {
                attack.BestDistance=distance;
                attack.ProgressAt=now;
            }
            // Before a tank the squads wait for the guns sent at it. The attack gets on for as long as one of those fires or
            // comes closer to its place, and when the tank has shifted and it is sent to another. A crew that finds its own
            // place for the shot counts as sent there. A launcher team on foot never catches up with a tank that keeps
            // shifting, so without a gun only a team that is closer to a shot than any time before counts.
            bool After(Group g) => OnTank(g) || g.Purpose==MovePurpose.Attack;
            if (attack.Quarry>=0)
            {
                bool guns=armour.Exists(After);
                foreach (var g in guns ? armour.FindAll(After) : hunters)
                {
                    float way=Vector2.Distance(g.Position,g.Destination);
                    bool sent=attack.Drives.TryGetValue(g.Id,out var drive) && (!guns || drive.to==g.Destination), closer=sent && way<drive.left-5;
                    if (g.RecentFire(now) || closer || !sent && way>5) attack.ProgressAt=now;
                    if (!sent || closer) attack.Drives[g.Id]=(g.Destination,way);
                }
            }
            // Once desk place the group on the objective, closing another
            // five metres may be impossible. Bound the contest separately
            // from the march; never waive the strength check. A flank takes
            // the long way round and gets longer to arrive.
            if (objectiveKey!=0 && (attack.Attacking>=0 || closingPair) && attack.Arrived<0 && distance<11)
            {
                attack.Arrived=now;
                attack.Diversion=null;
            }
            return (left,near,distance);
        }

        // More than a minute, and nobody has come any closer.
        bool Stalled() => now-attack.ProgressAt>=1400;

        // Out of time, beaten, or only one of a pair left: everybody comes back together.
        bool GivenUp(int left,float distance)
        {
            // An attack goes on for as long as it gets closer.
            bool late=attack.Arrived<0
                ? !attack.Diversion.HasValue && Stalled()
                : objectiveKey!=0 && (now-attack.Arrived>=2400 || distance>22 && Stalled());
            bool failed=late || now-attack.ProgressAt>=400 && Hopeless(left);
            if (!failed)
            {
                if (!attack.Flanking || attack.Phase>=2 || Committed(attack.Holding) && Committed(attack.Turning)) return false;
                // A reserve can take over a missing role. Never send a lone survivor in.
                if (attack.Squads.Count>=2 || attack.Diversion.HasValue)
                {
                    if (attack.Squads.Count>=2) Pair();
                    else attack.ResumeAt=now;
                    return false;
                }
            }
            Recall();
            Finish(failed);
            return true;
        }

        // From a rally point the slowest group sets off first and the
        // others once their own walk is as long as what it has left, so
        // the enemy meets all of them at once and not one after another.
        void FormUp()
        {
            float longest=0;
            bool engaged=false;
            foreach (var g in attack.Squads)
            {
                longest=Mathf.Max(longest,Walk(g,g.Position,attack.Axis[g.Id]));
                engaged|=g.Contact;
            }
            foreach (var g in Attackers)
            {
                if (attack.Released<0) Task(g,new Direction(g.Id,attack.Axis[g.Id],"Form up"),600);
                else if (engaged || now-attack.Released>=600 || Walk(g,g.Position,attack.Axis[g.Id])>=longest-5)
                {
                    var goal=attack.Axis[g.Id];
                    int waypointFrom=attack.Released;
                    if (attack.PhaseLine.HasValue)
                    {
                        var spot=attack.PhaseLine.Value+Vector2.Perpendicular((attack.PhaseLine.Value-objective).normalized)*Lane(g);
                        int reached=Notes(g).Halted ?? 0;
                        // A group returning from a diversion may already
                        // have crossed the line away from its assigned spot.
                        if (reached==0 && ((g.Position-spot).sqrMagnitude<15*15 ||
                            Vector2.Dot(g.Position-spot,attack.PhaseLine.Value-objective)<=0))
                            Notes(g).Halted=reached=now;
                        if (reached==0) goal=spot;
                        else if (now-reached<300 && !g.Contact) continue;
                        else waypointFrom=reached;
                    }
                    // Keep the normal radio interval on release from a rally
                    // or halt. The longer retry delay belongs to this waypoint
                    // only, not the order that brought the group here.
                    int patience=Notes(g).Last is { } last && last.tick>=waypointFrom ? 600 : 0;
                    Task(g,new Direction(g.Id,goal,"Advance"),patience);
                }
            }
        }

        void GoIn()
        {
            // Reconsider the approach before the same order is eligible for retry.
            const int attackRetry=600;
            if (attack.Attacking<0 || now-attack.Attacking>=attackRetry)
            {
                if (attack.Attacking<0)
                {
                    attack.NewBound(now);
                    attack.AssaultFrom=now;
                }
                attack.Attacking = now;
                // A direct advance goes in by fire and movement: the machine
                // gunners (else the group that led) cover from their position
                // for the first half minute while the rifles assault, then follow.
                int cover=-1;
                if (attack.Kind==Approach.Advance && attack.Released>=0 && attack.Squads.Count>=2 && now-attack.AssaultFrom<400)
                {
                    cover=(attack.Squads.Find(static g=>g.Role==Role.Guard) ?? attack.Squads[0]).Id;
                }
                foreach (var g in attack.Squads)
                {
                    // Each comes in from its own approach, so the company is hit
                    // from more than one side at once.
                    var from=attack.Axis[g.Id];
                    var point=g.Id==cover ? from : attack.Stop ? Station(g) : Breach(g,from,objective);
                    // Held up by wire or tank traps: try the other approach.
                    if (attack.Approaches.Count>1 && g.OrderedAt>=attack.Launched && FailedMove(g) is Vector2 failed &&
                        (g.Purpose==MovePurpose.Attack || failed==from))
                    {
                        attack.Axis[g.Id] = attack.Approaches[(attack.Approaches.IndexOf(from)+1)%attack.Approaches.Count];
                        point = attack.Axis[g.Id];
                    }
                    attack.Sent[g.Id] = point;
                }
                // Back in after the covering half minute, not a full refresh later.
                if (cover>=0) attack.Attacking=now-200;
            }
            foreach (var g in Attackers)
                if (attack.Sent.TryGetValue(g.Id,out var goal))
                    Task(g,Direction.Attack(g.Id,goal),g.Purpose==MovePurpose.Attack?attackRetry:200);
        }

        // ---- Our own yard ----
        // A lost headquarters is a lost battle, his as much as ours, and nobody need have seen his first squad. So one
        // squad of ours is always in. Others are called once more of his men than that are in sight of the yard: from a
        // hundred metres every second one goes in, from three hundred one in a hundred. Once they are taking it, everybody
        // comes who still gets there in time.

        // Ours who can hold it, nearest first: the seconds home from where they are, and by way of where they go next.
        readonly List<(Group g,float now,float then,bool free)> homeward=new();
        // From one review to the next: the first of them keeps the job until he is in.
        readonly List<Group> guards=new();
        // Three in four fights for a yard last longer than this many seconds. Whoever is here by then still joins in.
        const float Stand=140;

        // Names the squads that have to be at home, and takes them out of everything else.
        void GuardYard(bool pressed)
        {
            homeward.Clear();
            float reach=HomeReach(pressed);
            float Home(Vector2 from,Group g) => Laws.MarchTime(g.Stats.Speed,Mathf.Max(0,Vector2.Distance(from,home)-reach),g.Tired);
            float coming=float.PositiveInfinity;
            Group called=null;
            foreach (var g in desk.Units)
            {
                if (!g.Ready || g.Party>=0 || !g.Stats.CanCapture || g.Present==0 || !Heard(g)) continue;
                if (guards.Count>0 && g==guards[0] && !AtHome(g.Position) && Returns(g)) called=g;
                // Before the yard itself is being taken nobody is called out of an attack, or out of a fight elsewhere.
                bool free=g==called || available.Contains(g) && (pressed || !attack.Squads.Contains(g) && (AtHome(g.Position) || !Engaged(g)));
                var next=Bound(g,free);
                float then=Walk(g,g.Position,next)+Home(next,g);
                homeward.Add((g,Home(g.Position,g),then,free));
                if (!free) coming=Mathf.Min(coming,then);
            }
            homeward.Sort(static (a,b) => a.now!=b.now ? a.now.CompareTo(b.now) : a.g.Id.CompareTo(b.g.Id));
            guards.Clear();
            // Whoever is in the yard by then is on his way out, or has too few people left to hold it alone.
            if (called!=null) guards.Add(called);
            // Too worn to attack, it holds the yard.
            foreach (var x in homeward)
                if (x.free && Notes(x.g).LightDuty && AtHome(x.g.Position)) guards.Add(x.g);
            // Else the first who can be in, unless somebody comes home sooner by himself.
            foreach (var x in homeward)
            {
                if (guards.Count>0 || x.now>=coming) break;
                if (x.free) guards.Add(x.g);
            }
            int his=0;
            foreach (var c in picture.Contacts.Values)
                if (c.Stats.CanCapture && (c.Position-home).sqrMagnitude<Laws.Eye.Clear*Laws.Eye.Clear) ++his;
            CallHome(Mathf.Max(his,Profile.Roster[(int)Role.Line].Members),pressed);
            foreach (var g in guards)
            {
                available.Remove(g);
                if (attack.Squads.Remove(g) && attack.Stop) attack.Committed.Remove(g.Id);
            }
        }

        // Still coming for the yard: on the radio, waiting for a barrage on the way, or marching to its defence.
        bool Returns(Group g) => !FailedMove(g).HasValue && (available.Contains(g) || !Notes(g).Recovering.HasValue &&
            (g.Pending || g.Purpose==MovePurpose.DefendBase && g.EnRoute) &&
            Notes(g).Last is { } last && last.serial==g.Issued && (last.waiting || AtHome(last.point)));

        // Where a squad goes from here if nobody keeps it: up to the others, and with them to the next stop.
        Vector2 Bound(Group g,bool free)
        {
            if (attack.Squads.Contains(g)) return objective;
            if (SeatOf(g) is { } lift) return lift.Drop;
            if (!free && g.Pending) return Notes(g).Last is { } last ? last.point : g.Destination;
            if (!free || Notes(g).LightDuty) return g.EnRoute ? g.Destination : g.Position;
            return !AtMuster(g) ? Gathering : Secured<stops.Length ? stops[Secured] : OpponentYard;
        }

        // A squad more stays or comes while it takes more from the chance that so many of his get our yard than it adds to
        // our chance of getting his. That one can wait until ours is safe.
        void CallHome(int his,bool pressed)
        {
            float men=0, force=0;
            foreach (var x in homeward)
            {
                if (x.then<=Stand || guards.Contains(x.g)) men+=x.g.Present;
                if (!Notes(x.g).LightDuty && !guards.Contains(x.g)) force+=Laws.OnTheWay*x.g.Present;
            }
            foreach (var x in homeward)
            {
                if (!x.free || x.now>Stand || guards.Contains(x.g)) continue;
                // Too worn to attack, it is worth nothing over there.
                float goes=Notes(x.g).LightDuty ? 0 : Laws.OnTheWay*x.g.Present;
                // Whoever would still be back in time need not be told yet.
                if (!pressed && (x.then<=Stand || Laws.Odds(Laws.OnTheWay*his,men)-Laws.Odds(Laws.OnTheWay*his,men+x.g.Present)<=
                    Laws.Odds(force,Laws.Quarter)-Laws.Odds(force-goes,Laws.Quarter))) continue;
                guards.Add(x.g);
                men+=x.g.Present;
                force-=goes;
            }
        }

        // Fill the built positions, then the trench. The others stand before the yard side by side. While they
        // are taking it everybody goes into the ring and stays there.
        void HoldYard(bool pressed)
        {
            float reach=HomeReach(pressed);
            for (int i=0;i<guards.Count;i++)
            {
                var g=guards[i];
                bool here=((g.EnRoute ? g.Destination : g.Position)-home).sqrMagnitude<=reach*reach;
                if (pressed) { if (!here) Task(g,Direction.DefendBase(g.Id,home),120,true); }
                else if (!Engaged(g) && CanTask(g,here ? 600 : 100,!here))
                    Defend(g,home+ahead*33+Vector2.Perpendicular(ahead)*((i%2==0 ? -1 : 1)*(i+1)/2*16));
            }
        }

        bool InsideStop(Vector2 p)
        {
            float radius=attack.Arrived<0 ? CheckpointRadius : 22;
            return (p-objective).sqrMagnitude<=radius*radius;
        }

        // The lanes move up by half a gap when a squad drops out. Whoever stands in his by then doesn't walk after it.
        bool InLane(Group g) => !g.EnRoute && (g.Position-Station(g)).sqrMagnitude<=LaneGap*LaneGap;

        bool Settled(Group g) => InsideStop(g.Position) && !g.Reports[g.LeaderSlot].EnRoute &&
            (!g.EnRoute || InsideStop(g.Destination));

        // A roll call can precede the map marker. Wait for confirmation
        // before leaving, but give no movement order from the warning alone.
        bool AwaitingContact(Group g)
        {
            if (!g.Contact) return false;
            bool Local(Sighting? report) => report is Sighting s && s.At<=now &&
                s.CloseTo(objective,now) && desk.IsContact(s,now) &&
                (!desk.Contacts.TryGetValue(s.Key,out var marker) || marker.At<s.At);
            foreach (ref readonly var p in g.Reports)
                if (Local(p.Direct) || Local(p.Shared)) return true;
            return false;
        }

        void HoldCheckpoint(Group guard)
        {
            var approach=guard!=null ? ReportedApproach(objective) : null;
            // Two squads hold a stop, or the last one left. The rest cover them from their own lanes.
            int waiting=Mathf.Min(2,attack.Squads.Count), settled=0, inside=0, first=int.MaxValue, second=int.MaxValue;
            // With more than two squads the outer lanes lie outside the stop. The first to stand in one beside the guard is the
            // second squad of the stop.
            Group beside=null;
            foreach (var g in Attackers)
            {
                bool lane=InLane(g);
                if (g!=guard && !lane && !Settled(g)) continue;
                int since=Notes(g).Halted??=now;
                if (since<first) (first,second)=(since,first);
                else if (since<second) second=since;
                if (lane && g!=guard && guard!=null && (beside==null || since<Notes(beside).Halted)) beside=g;
            }
            bool Placed(Group g) => g==guard || g==beside || Settled(g);
            foreach (var g in Attackers)
            {
                if (Placed(g)) ++settled;
                else if (!g.EnRoute || !InsideStop(g.Destination) || FailedMove(g).HasValue) continue;
                ++inside;
            }
            // The second may still be marching in.
            bool coming=settled<waiting && inside>settled && !Stalled();
            foreach (var g in Attackers)
            {
                if (Placed(g))
                {
                    if (!AwaitingContact(g)) --waiting;
                    if (g!=guard && approach is Vector2 at && !CheckApproach(g,at) &&
                        !g.EnRoute && FailedMove(g).HasValue)
                        CheckApproach(guard,at);
                    continue;
                }
                if (Engaged(g) || OnDuty(g) || inside>=2) continue;
                // An accepted walk may end beside the first section. Keep
                // it intact unless the group actually desk a blockage.
                var point=objective;
                if (g.OrderedAt>=attack.Launched && FailedMove(g) is Vector2 failed && InsideStop(failed))
                {
                    point=Vector2.MoveTowards(objective,attack.Axis[g.Id],CheckpointRadius);
                    if (failed==point) continue;
                }
                else if (g.EnRoute && InsideStop(g.Destination)) continue;
                if (Task(g,new Direction(g.Id,point,"Consolidate"),400)) ++inside;
            }
            // A guard can secure a quiet stop alone. After a minute he doesn't wait for a partner who is blocked or still far
            // behind: the next leg gathers them anyway.
            if (settled<Mathf.Min(2,attack.Squads.Count) && guard!=null && now-attack.Arrived>=1200) --waiting;
            // Give a quiet checkpoint at least 20 seconds to settle once two are in. One sent straight on tires on the next leg,
            // and everybody waits for it there. Whoever walks in after them doesn't start the wait again.
            int last=Mathf.Max(attack.Arrived,second<int.MaxValue ? second : first<int.MaxValue ? first : attack.Arrived);
            if (guard!=null && waiting<=0 && now-last>=400 && !WaitForPost(attack.Arrived+1200-now) &&
                !approach.HasValue && Recent(objective)<=.5f)
            {
                // Only a stop actually held becomes the next leg's starting point.
                stops[Secured]=objective;
                ++Secured;
                stopRetries=0;
                Finish(false);
                SetOut();
                return;
            }
            if (attack.Arrived>=0 && now-attack.Arrived>=3000 && now-last>=400 && !coming)
            {
                // The pair is still forward and together. Change approaches without
                // waiting out a retreat reserved for losses and broken marches.
                Finish(true);
                return;
            }
            Escort();
        }

        void DeployVehicles(Vector2 anchor,string reason)
        {
            for (int i=0;i<armour.Count;++i)
                Support(armour[i],anchor,reason,i);
        }

        // Where a marching group will be by the next review. Orders to its last roll call always arrive behind it.
        internal static Vector2 Abreast(Group g) => g.EnRoute ? Abreast(g,g.Destination) : g.Position;
        static Vector2 Abreast(Group g,Vector2 goal) => Vector2.MoveTowards(g.Position,goal,Reach(g,10));

        // Until it answers, a unit's reports still show the way it was going before. It is bound for where it was last sent.
        Vector2 Joins(Group g) => Unanswered(g) is Vector2 goal ? Abreast(g,goal) : Abreast(g);
        Vector2? Unanswered(Group g) => Notes(g).Last is { } last && last.serial>g.Acknowledged ? last.point : null;

        static bool Trailing(Group vehicle,Vector2 anchor) => (anchor-vehicle.Position).sqrMagnitude>24*24;

        // The fast road runs straight at the enemy yard. Turn off behind the flank
        // before the road takes a late escort closer to the yard than its infantry.
        Vector2 ApproachFlank(Group vehicle,Vector2 post)
        {
            var from=vehicle.Position;
            var back=(home-OpponentYard).normalized;
            var offset=post-OpponentYard;
            var turn=post+back*(offset.magnitude-Vector2.Dot(offset,back));
            return Vector2.Dot(from-turn,back)>0 && Trailing(vehicle,turn) &&
                map.Routes.NearestReachable(from,turn,Travel.Wheel,out var via,12) ? via : post;
        }

        void Support(Group vehicle,Vector2 anchor,string reason,int slot)
        {
            if (!CanTask(vehicle,100,true)) return;
            var back=Back(EnemyYard(anchor),anchor);
            // Beside the squad and a little behind. From straight behind, its gun would point through their backs.
            float lane=(slot%2==0 ? -1 : 1)*(9+slot/2*8);
            bool trailing=Trailing(vehicle,anchor);
            var at=own.Size.Clamp(anchor+back*12+Vector2.Perpendicular(back)*lane);
            if (map.Routes.NearestReachable(vehicle.Position,at,Travel.Wheel,out var road,12)) at=road;
            if (trailing && (Secured==stops.Length-1 && attack.Stop && InsideStop(anchor) ||
                Secured==stops.Length && (anchor-Frontier).sqrMagnitude<=CheckpointRadius*CheckpointRadius))
                at=ApproachFlank(vehicle,at);
            if (picture.Outgunned(vehicle,at)) return;
            if (OnTheWay(vehicle,at)) return;
            bool refresh=trailing && ((Unanswered(vehicle) ?? vehicle.Destination)-at).sqrMagnitude>12*12;
            Task(vehicle,Park(vehicle,at,reason),refresh?100:200,refresh);
        }

        // Told anew every time the squad has gone on a little, he would start his turn afresh each time and never get out of
        // the yard. While his place still lies on the way to the new one, he drives on. Orders reach him 100 ticks apart at the
        // soonest, so he gets the next one while the one after it would still find him rolling.
        bool OnTheWay(Group vehicle,Vector2 at)
        {
            var place=vehicle.Destination;
            return vehicle.EnRoute && Vector2.Distance(vehicle.Position,place)+Vector2.Distance(place,at)-Vector2.Distance(vehicle.Position,at)<12 &&
                DriveTime(vehicle,vehicle.Position,place)>2*100/(float)Production.TicksPerSecond;
        }

        // Armour stands with its front plate towards the enemy's base. Most shots at a parked vehicle come from there.
        Direction Park(Group vehicle,Vector2 at,string reason) =>
            new(vehicle.Id,at,reason,front:vehicle.Armored ? (EnemyYard(at)-at).normalized : default);

        // Repeated reviews of an unchanged posting share the same radio caption.
        readonly Dictionary<(string,string),string> captions=new();
        string NamedTask(string action,string name)
        {
            if (!captions.TryGetValue((action,name),out var label)) captions[(action,name)]=label=action+name;
            return label;
        }

        // A late gun that cannot catch the assault goes up with the nearest reinforcements, but never turns back for any.
        Group Column(Group vehicle,Group lead)
        {
            if (!CanTask(vehicle,100,true) || AtMuster(vehicle) || !Trailing(vehicle,lead.Position)) return lead;
            var nearest=Nearest(available,vehicle.Position,g=>!attack.Squads.Contains(g) && g.EnRoute && !Notes(g).LightDuty &&
                Beyond(g.Destination,g.Position) && !guards.Contains(g) &&
                !(Trailing(vehicle,g.Position) && Beyond(vehicle.Position,g.Position)));
            return nearest!=null && (nearest.Position-vehicle.Position).sqrMagnitude<(lead.Position-vehicle.Position).sqrMagnitude &&
                DriveToAttack(vehicle)>Walk(lead,lead.Position,objective) ? nearest : lead;
        }

        // Seconds a squad walks from there to there, and how far it gets in some.
        static float Walk(Group g,Vector2 from,Vector2 to) => Laws.MarchTime(g.Stats.Speed,Vector2.Distance(from,to),g.Tired);
        static float Reach(Group g,float seconds) => Laws.MarchReach(g.Stats.Speed,seconds,g.Tired);

        // Seconds a drive takes from there to there, bends and halts included, by the roads that are near. It looks for no way,
        // so ask it as often as you like.
        float DriveTime(VehicleSpec vehicle,Vector2 from,Vector2 to) =>
            vehicle.DriveTime(vehicle.Airframe.Radius>0 ? Vector2.Distance(from,to) : map.Routes.Least(from,to,vehicle));
        float DriveTime(Group vehicle,Vector2 from,Vector2 to) => DriveTime(vehicle.Vehicle,from,to);

        readonly List<Vector2> escortRoad=new();
        float DriveToAttack(Group vehicle)
        {
            var from=vehicle.Position;
            return map.Routes.NearestReachable(from,objective,Travel.Wheel,out var end) &&
                map.Routes.YardRoute(from,end,escortRoad,vehicle.Vehicle,out float cost) ? vehicle.Vehicle.DriveTime(cost) : float.PositiveInfinity;
        }

        void Escort()
        {
            Accompany();
            // While the others go on, every gun that can hurt it takes on the tank that covers the objective, each from its own side.
            // They get there together: the nearer one starts later.
            if (quarry!=null)
            {
                float together=Together(armour.FindAll(gun=>!gun.Stats.MountedGun && !gun.EmptyAmmo && !Stranded(gun) && !FailedMove(gun).HasValue),quarry.At,
                    Mathf.Max(1,picture.Threats.FindAll(t=>t.Armour && t.Still && picture.Covers(t,objective)).Count));
                for (int i=armour.Count-1;i>=0;i--)
                {
                    var gun=armour[i];
                    if (gun.Stats.MountedGun || !OnTank(gun) && DriveTime(gun,gun.Position,quarry.At)<together-5) continue;
                    var fire=FiringAngle(gun,quarry,firingLines.Count>0);
                    if (OnTank(gun) && !gun.EnRoute && !gun.Pending && fire==gun.Position && Gone(gun,quarry,10))
                    {
                        quarry=null;
                        break;
                    }
                    if (fire is Vector2 at)
                    {
                        firingLines.Add((at-quarry.At).normalized);
                        // Those who wait for it aren't held up as long as somebody sets out to clear their way.
                        if (Task(gun,new Direction(gun.Id,at,EngageArmour),Shift(gun),true)) attack.ProgressAt=now;
                    }
                    // One that has only just had an order waits for the next. Sent along with a squad meanwhile it would never get there.
                    if (fire.HasValue || !CanTask(gun,Shift(gun),true)) armour.RemoveAt(i);
                }
            }
            if (armour.Count==0) return;
            // Keep the escort for this leg. A new gun back at the depot cannot
            // cover the turn ahead of one already with the assault.
            var post=attack.Flanking ? attack.FlankWay : objective;
            var primary=armour.Find(vehicle=>vehicle.Id==attack.Escort) ?? Nearest(armour,post);
            attack.Escort=primary.Id;
            // Keep the first gun with the wide turn. Otherwise it swaps to a
            // straggler as the lead squad swings away from the column.
            bool turning=attack.Flanking && attack.Phase<2 && !attack.Rally.HasValue && !attack.Diversion.HasValue;
            float Distance(Group g) => turning && g.Id==attack.Turning ? -1 : (g.Position-primary.Position).sqrMagnitude;
            escorted.Clear();
            escorted.AddRange(attack.Squads);
            escorted.Sort((a,b)=>(Distance(a),a.Id).CompareTo((Distance(b),b.Id)));
            var lead=Column(primary,escorted[0]);
            Support(primary,Joins(lead),NamedTask("Support ",lead.Call),0);
            Group second=null;
            int slot=0;
            foreach (var vehicle in armour)
            {
                if (vehicle==primary) continue;
                second??=vehicle;
                ++slot;
                var group=escorted[slot%escorted.Count];
                var first=group==escorted[0] ? primary : second;
                // Hold a spare until the pair leaves the rally, or attacks if
                // advancing directly. Don't split up a column already forming
                // together or call back a vehicle ahead of its group's escort.
                if (slot>=escorted.Count && attack.Kind==Approach.Advance && objectiveKey>0 && Secured==stops.Length &&
                    attack.Committed.Count<=2 && attack.Released<0 && attack.Attacking<0 && (!attack.Rally.HasValue ||
                    Trailing(vehicle,first.Position) &&
                    (vehicle.Position-group.Position).sqrMagnitude>(first.Position-group.Position).sqrMagnitude))
                {
                    Support(vehicle,Frontier,"Support the line",slot);
                    continue;
                }
                group=Column(vehicle,group);
                Support(vehicle,Joins(group),NamedTask("Support ",group.Call),slot);
            }
        }

        // How long the last of these guns drives when they go for so many of his tanks together. One that is so far behind that the
        // tank falls sooner, on average, if they don't wait for it comes after them. That goes for the one in the workshop and the
        // one on order too. Where both come to the same they wait: it costs fewer of them.
        float Together(List<Group> guns,Vector2 at,int tanks)
        {
            if (guns.Count==0) return 0;
            var drives=new List<float>();
            foreach (var gun in guns) drives.Add(OnTank(gun) && !gun.EnRoute ? 0 : DriveTime(gun,gun.Position,at));
            drives.Sort();
            float again=DriveTime(guns[0],home,at), last=0, best=float.PositiveInfinity;
            for (int i=0;i<drives.Count;i++)
            {
                float chance=Laws.Odds(i+1,tanks), falls=(drives[i]+(1-chance)*again)/chance;
                if (falls>best) continue;
                best=falls;
                last=drives[i];
            }
            return last;
        }

        // Whether this vehicle's order is to fight the enemy tank that covers the objective.
        internal bool OnTank(Group g) => g.Task==EngageArmour && attack.Quarry>=0 &&
            picture.Threats.Exists(t=>t.Key==attack.Quarry && t.Tank);

        // Anti-armour teams take on the tank that covers the objective. Where there is none, or no shot at it, they go with
        // the attack, a little behind the group nearest the objective.
        void Accompany()
        {
            firingLines.Clear();
            if (hunters.Count==0) return;
            var lead=Nearest(attack.Squads,objective);
            var back=Back(lead.Position,home);
            foreach (var h in hunters)
            {
                var beside=new Direction(h.Id,lead.Position+back*8,NamedTask("Hunt armour with ",lead.Call));
                if (quarry==null) { Task(h,beside,200); continue; }
                if (!Hunt(h,quarry,out var order))
                {
                    // At a window they wait for it to come round. It never drives far from the yard it defends.
                    if (h.Order==Intent.Garrison && h.Target>=0 && h.Target<buildings.Count && !Blocked(h,buildings[h.Target]) &&
                        (buildings[h.Target].Center-quarry.At).sqrMagnitude<h.ATWeapon.Effective*h.ATWeapon.Effective) continue;
                    // Without a shot at it nobody walks out in front of it either.
                    bool Clear(Vector2 at) => !picture.Covers(quarry,Battlefield.NearestOnLine(quarry.At,h.Position,at));
                    order=Clear(beside.Point) ? beside : new Direction(h.Id,Clear(Frontier) ? Frontier : h.Position,"Wait out of its sight");
                }
                if (order is Direction go) Task(h,go,100,true);
            }
            RecordHunters();
        }

        void RecordHunters()
        {
            if (current>=0) Operations[current].AntiArmor=true;
        }

        bool Engaged(Group group)
        {
            if (group.RecentFire(now)) return true;
            foreach (ref readonly var member in group.Reports)
            {
                if (member.Condition is Condition.Unable or Condition.Dead) continue;
                if (member.UnderFire && Sighting.Recent(member.At,-1,now) ||
                    member.Direct is Sighting seen && desk.IsContact(seen,now) &&
                    seen.CloseTo(member.Position,now)) return true;
            }
            return false;
        }

        bool AtHome(Vector2 point) => Skirmish.At(point,home);

        // While the yard is being taken only those in the ring count.
        float HomeReach(bool pressed) => pressed ? own.Sites[0].GuardReach : Skirmish.ContestRadius;

        bool GuardTrench(Group g,int index=-1,int block=-1,bool nearby=false)
        {
            if (DugPost(index,block) is not Vector2 at || nearby && !NearbyCover(g,at)) return false;
            bool inside=g.TrenchPosts!=null && g.Reply is not (OrderReply.Unreachable or OrderReply.HeldUp);
            // Leave room for the excavator to finish the line and get out. Whoever holds the trench stays when a link to
            // it is planned.
            if (!inside && own.Works.Exists(work=>work.Type==Works.Trench && work.Dug>0 && work.Away(at)<1)) return false;
            // The town's own outpost takes over from the trench.
            if (index>=0 && TownShelter(g,index,postOnly:true,block:block) is Structure post)
            {
                if (g.TrenchPosts==null) return false;
                Task(g,new Direction(g.Id,post.Door,NamedTask("Man ",post.Name),post.Id),300);
                return true;
            }
            if (inside) return true;
            if (desk.Units.Exists(other=>other!=g && other.Ready && other.TrenchPosts!=null && SameGoal(other.Destination,at))) return false;
            QueueTask(g,Direction.Occupy(g.Id,at),town:index,block:block);
            return true;
        }

        void Defend(Group g,Vector2 post)
        {
            // The first with a place for each of them, or else the largest.
            int best=Least<int>(buildings.Count,i=>buildings[i] is var b && b.BuiltBy==own.Side && !b.Collapsed && b.CrewWork &&
                b.Service?.Lost!=true && AtHome(b.Center) ? -Mathf.Min(b.Capacity,g.Present) : null,
                fits:i=>!Blocked(g,buildings[i]) && !Hostile(buildings[i]));
            if (best<0 && GuardTrench(g)) return;
            Task(g,best<0 ? new Direction(g.Id,post,"Hold the line") :
                new Direction(g.Id,buildings[best].Door,NamedTask("Man ",buildings[best].Name),best),600);
        }

        // A departing squad may still report its old post after another squad has claimed it.
        void Claim(Group g,int building) =>
            claimed[building]=claimed.TryGetValue(building,out int owner) && owner!=g.Id ? -1 : g.Id;

        bool Blocked(Group g,Structure b) =>
            claimed.TryGetValue(b.Id,out int owner) && (towns.Count>0 ? owner!=g.Id :
                g.Garrison!=b.Id && !(g.EnRoute && g.Target==b.Id)) ||
            avoidBuildings.TryGetValue(b.Id,out int until) && now<until;

        // Player runs share the ordinary move purpose. Preserve an inherited
        // trip until it finishes or the leader reports a blockage.
        bool PlayerOrder(Group g) => !g.Pending && g.Reply is not (OrderReply.HeldUp or OrderReply.Unreachable) &&
            (g.TrenchPosts!=null && !ReportedTask(g,out _) || g.EnRoute && g.Order==Intent.Move &&
                (g.Purpose==MovePurpose.Direct ||
                 g.Purpose==MovePurpose.Other && g.Acknowledged>0 && !ReportedTask(g,out _)));

        // A handover can replace a dispatch in the same tick. A refusal can
        // acknowledge the new number while leaving the old order in effect.
        bool ReportedTask(Group g,out Errand last)
        {
            var sent=Notes(g).Last;
            last=sent ?? default;
            return sent.HasValue && !g.Pending && g.Reply!=OrderReply.Refused && last.serial==g.Acknowledged && last.tick==g.OrderedAt;
        }

        Vector2? FailedMove(Group g)
        {
            if (g.Order!=Intent.Move || g.Reply is not (OrderReply.Short or OrderReply.HeldUp or OrderReply.Unreachable) ||
                !ReportedTask(g,out var last)) return null;
            // A local pause keeps the march. Its temporary refuge isn't a failed destination.
            if (g.Reply==OrderReply.HeldUp && g.Details.Pause!=OrderPause.None) return null;
            // A short walk can still reach the flag. A follower moving after
            // the leader has stopped doesn't make this an active approach.
            if (g.Reply==OrderReply.Short && g.EnRoute)
            {
                ref readonly var leader=ref g.Reports[g.LeaderSlot];
                if (!leader.HeldUp && (leader.EnRoute || leader.At<g.OrderedAt)) return null;
            }
            // Unreachable moves report the section's position as the destination.
            return last.point;
        }

        bool CanTask(Group g,int patience,bool urgent) =>
            g.AllowsDispatch && (Notes(g).Last is not { } last || now-last.tick>=Mathf.Max(urgent?100:200,patience) ||
                last.waiting && ReportedTask(g,out _));

        static bool SameGoal(Vector2 a,Vector2 b) => (a-b).sqrMagnitude<40;

        // A unit sent where somebody already stands forms up beside them, and that is where it belongs as long as they
        // stay. What it was sent to counts, not where it ends up, or the same order goes out again and again.
        bool AtOrHeadingTo(Group g,Vector2 point) =>
            (g.EnRoute ? SameGoal(g.Destination,point) : (g.Position-point).sqrMagnitude<12) ||
            g.Order==Intent.Move && ReportedTask(g,out var last) && SameGoal(last.point,point) && !FailedMove(g).HasValue &&
            (g.EnRoute || g.Details.Pause!=OrderPause.None || Taken(g,point) ||
                // Into the trench beside it or to a look at them: their own step doesn't ask for the order again.
                g.Reports[g.LeaderSlot].Aside!=OwnStep.None ||
                // The driver can have reached the nearest place his hull fits.
                g.Stats.DirectArmor && SameGoal(g.Position,g.Destination));

        bool Task(Group g, Direction d, int patience, bool urgent=false,bool response=false)
        {
            // A radio retry must not send a squad back into the fire it just withdrew from.
            if (d.Purpose==MovePurpose.Attack && g.Purpose==MovePurpose.Withdraw && g.RecentFire(now)) return false;
            if (!CanTask(g,patience,urgent) || d.Building>=0 &&
                (g.Garrison==d.Building || g.EnRoute && g.Target==d.Building)) return false;
            bool waiting=false;
            if (towns.Count==0 && g.Stats.Human && !Closing(g) && mortarWarnings.Count>0)
            {
                var from=Departure(g);
                if (CrossesFire(from,d.Point,out var danger))
                {
                    var stop=WaitForFire(g,from,danger);
                    if (!g.EnRoute && stop==from) return false;
                    d=new Direction(g.Id,stop,WaitForMortars);
                    waiting=true;
                }
            }
            // Our guns go for his tank first. Nobody it can shoot at unanswered walks into its sight meanwhile: they come as far as
            // the last place it doesn't see.
            if (quarry!=null && g.Stats.Human && attack.Squads.Contains(g) && ShortOfSight(g,quarry,d.Point) is Vector2 hidden)
            {
                // Whoever has run from it has found his place already.
                if (Hides(g)) return false;
                d=new Direction(g.Id,hidden,OutOfSight);
            }
            if (d.Building<0 && AtOrHeadingTo(g,d.Point)) return false;
            QueueTask(g,d,response,waiting:waiting);
            return true;
        }

        internal const string OutOfSight="Wait out of its sight";

        static bool Hides(Group g) => g.Details.Pause is OrderPause.Breaking or OrderPause.Outgunned;

        // Where they wait on the way there, if a tank they can do nothing to sees any of it: as far short of its sight as a squad
        // looks for cover, so that they don't stand in it again as soon as it moves a little. Whoever is closer stays where he is.
        Vector2? ShortOfSight(Group g,Threat tank,Vector2 goal)
        {
            if (tank.Report is not Sighting seen || !Outmatched(g,seen)) return null;
            var from=Departure(g);
            float way=Vector2.Distance(from,goal), hidden=0;
            for (float gone=0;gone<=way;gone+=5)
            {
                if (picture.Covers(tank,Vector2.MoveTowards(from,goal,gone)))
                {
                    var near=hidden<Town.SearchRadius+10 ? from : Vector2.MoveTowards(from,goal,hidden-Town.SearchRadius);
                    // The spot they have stays theirs while it is as good: a new one at every look would walk them to and fro.
                    var had=g.Destination;
                    if (g.Task==OutOfSight && (had-near).sqrMagnitude<Town.SearchRadius*Town.SearchRadius && !picture.Covers(tank,had) && picture.OutOfSight(had)) return had;
                    // Ground they can walk to and nobody sees. With none about, they stay where they are.
                    return Hidden(near,from,Town.SearchRadius,step:6,travel:Travel.Foot,away:near==from ? (from-tank.At).normalized : null) ?? from;
                }
                hidden=gone;
            }
            return null;
        }

        void QueueTask(Group g,Direction d,bool response=false,int town=-1,int block=-1,bool waiting=false)
        {
            int house=d.Kind==Directive.Garrison ? d.Building : -1;
            if (house>=0) Claim(g,house);
            // Once an attack has left its assembly ground, the weapons on its objective are what it is for, on every leg of it.
            if (objectiveKey!=0 && attack.Released>=0 && !attack.Rally.HasValue && attack.Squads.Contains(g)) d.Entry=attack.Diversion ?? objective;
            Orders.Add(d);
            Notes(g).Last=new Errand { tick=now, serial=g.Issued+1, building=house, point=d.Point,
                remaining=(g.Position-d.Point).sqrMagnitude, progressAt=now,
                response=response, town=town, block=block, waiting=waiting };
        }

        // The nearest standing building to a post that no other section has taken
        // and no report places hostile people inside.
        Structure Strongpoint(Group g, Vector2 post)
        {
            // A squad dismounting at a checkpoint fills its outpost before taking a house.
            float near=Skirmish.ContestRadius*Skirmish.ContestRadius;
            int best=Least<float>(buildings.Count,i=>(buildings[i].Center-post).sqrMagnitude is var d && d<near ?
                buildings[i].Ring ? d-near : d : null,fits:i=>
                buildings[i] is var b && (b.BuiltBy==0 || b.BuiltBy==own.Side) && b.Holdable &&
                (Secured>0 || AtHome(b.Door) && AtHome(b.Center)) && (b.Ring ?
                    b.Service is { Lost:false } && !picture.UnderGuns(b.Door) && !CrossesFire(Departure(g),b.Door,out _) &&
                    map.Routes.Reachable(Departure(g),b.Door,Travel.Foot) : Structure.Enterable(b.Model)) &&
                !Blocked(g,b) && !Hostile(b) && !picture.ArmourCovers(b.Door));
            return best<0 ? null : buildings[best];
        }

        // Whether a recent report places hostile people inside a building,
        // worked out once per building per decision: every section's choice
        // asks it of every building, and a fight brings a hundred reports.
        int decision;
        readonly Dictionary<int,(int at,bool inside)> hostile=new();

        bool Hostile(Structure b)
        {
            if (hostile.TryGetValue(b.Id,out var known) && known.at==decision) return known.inside;
            bool inside=false;
            foreach (var report in (towns.Count==0 ? desk.Contacts : picture.Contacts).Values)
                if (now-report.At is >=0 and <450 && b.Contains(report.Position,.5f)) { inside = true; break; }
            hostile[b.Id]=(decision,inside);
            return inside;
        }
    }
}
