using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Directive { Move, Garrison, Build, Line, Recruit, ExpandFleet, Base, Refit }

    // How the resident commander went about an operation: an advance to one
    // of its own checkpoints, or against an enemy objective by a direct
    // advance, fire and flank, a feint, a probe, or a fight met on the way.
    public enum Approach { Stop, Advance, Flank, Feint, Probe, Contest, Wait }

    // One operation as the commander itself saw it: when, how, from which
    // side of the objective, with what, and what its own reports said came of it.
    public struct Operation
    {
        public int Start, End, Key, Groups, Committed, Left;
        public Approach Kind;
        // Axis: where it formed up or opened fire from; Main: where the main
        // effort went in (the flank group's way for fire and flank or a feint).
        public Vector2 Objective, Axis, Main;
        public bool Armour, AntiArmor, Failed;
    }

    public readonly struct Direction
    {
        public readonly Directive Kind;
        internal readonly MovePurpose Purpose;
        public readonly int Group, Building;
        public readonly Vector2 Point;
        public readonly string Reason;
        public readonly Works Type;
        public readonly Role Role;
        public readonly float Yaw;
        public readonly List<Vector2> Path;

        public Direction(int group, Vector2 point, string reason, int building = -1)
            : this(building>=0 ? Directive.Garrison : Directive.Move,default,default,point,0,null,reason)
        {
            Group = group;
            Building = building;
        }

        Direction(int group,Vector2 point,string reason,MovePurpose purpose) : this(group,point,reason)
        {
            Purpose=purpose;
        }

        internal static Direction Attack(int group,Vector2 point) =>
            new Direction(group,point,"Attack",MovePurpose.Attack);
        internal static Direction DefendBase(int group,Vector2 point) =>
            new Direction(group,point,"Defend the base",MovePurpose.DefendBase);

        Direction(Directive kind, Works type, Role role, Vector2 point, float yaw, List<Vector2> path, string reason,
            int building=-1)
        {
            Kind = kind;
            Group = -1;
            Purpose=MovePurpose.Other;
            Building = building;
            Point = point;
            Reason = reason;
            Type = type;
            Role = role;
            Yaw = yaw;
            Path = path;
        }

        static readonly string[] buildNames=new string[Blueprint.Catalog.Length], lineNames=new string[Blueprint.Catalog.Length];

        public static Direction Build(Works type, Vector2 near, float yaw) =>
            new Direction(Directive.Build,type,default,near,yaw,null,
                buildNames[(int)type]??="Build "+Blueprint.Of(type).Name.ToLowerInvariant());
        internal static Direction Refit(Works type,Structure house) =>
            new Direction(Directive.Refit,type,default,house.Center,0,null,Blueprint.Of(type).Name,house.Id);
        public static Direction Line(Works type, List<Vector2> path) =>
            new Direction(Directive.Line,type,default,path[0],0,path,
                lineNames[(int)type]??="Lay "+Blueprint.Of(type).Name.ToLowerInvariant());
        public static Direction Recruit(Role role) => new Direction(Directive.Recruit,default,role,default,0,null,"Recruit");
        public static Direction Fleet() => new Direction(Directive.ExpandFleet,default,Role.Hauler,default,0,null,"Expand convoy");
        public static Direction Base(int index) => new Direction(Directive.Base,default,default,default,0,null,"Select FOB",building:index);
    }

    // The resident force's commander. It plans from its own command post, its own
    // stock, buildings and works, the public map, and the company buildings its
    // people have seen. It never reads the company's units or plans.
    public sealed partial class Commander
    {
        // What to build, in order, where relative to the main FOB (metres toward
        // the middle of the district, metres to the side) and not before when.
        readonly struct Step
        {
            public readonly Works Type;
            public readonly float Ahead, Side, Minutes, Supplies, Span;
            public Step(Works type, float ahead, float side, float minutes, float supplies = 0, float span = 0)
            {
                Type = type;
                Ahead = ahead;
                Side = side;
                Minutes = minutes;
                Supplies = supplies;
                Span = span;
            }
        }

        static Step OpeningTrench => new(Works.Trench,36,0,.7f,0,18);
        // Open ground needs no building programme. Dig for free
        // while the first recruits deploy, then respond to actual shortages.
        static readonly Step[] openProgram = { OpeningTrench };
        static readonly Step[] baseProgram =
        {
            new Step(Works.Outpost,22,4,.5f),
            OpeningTrench,
            new Step(Works.MGNest,33,-4,4),
            new Step(Works.ForwardBase,0,0,7),
            new Step(Works.Clinic,-4,13,8,90),
            new Step(Works.Bunker,35,10,12),
        };
        readonly Step[] program;

        readonly Force own;
        readonly IReadOnlyList<Structure> buildings;
        // Public terrain only: heights, buildings, hedges and what blocks the way.
        readonly Battlefield map;
        readonly Vector2 home, ahead, side;
        readonly float facing;
        readonly Dictionary<int,(int tick,int serial,int building,Vector2 point,bool response,int? regroup,int town,int block,bool waiting)> lastTask=new();
        readonly Dictionary<int,int> claimed=new();
        readonly HashSet<int> assault = new HashSet<int>();
        readonly Dictionary<int,int> recovering=new();
        readonly Dictionary<int,(int hull,float gap,int progress,int retry,int serial)> repairs=new();
        readonly HashSet<int> lightDuty=new();
        enum Service { Freight, Reload, Aid, Recovery, Standby }
        readonly struct Request
        {
            public readonly Service Kind;
            public readonly Vector2 At;
            public readonly int Priority, Team;
            public readonly bool Immobile;
            public Request(Service kind,Vector2 at,int priority,int team=-1,bool immobile=false)
            {
                Kind=kind; At=at; Priority=priority; Team=team; Immobile=immobile;
            }
        }
        // One record per responder. Route trouble belongs to the pairing,
        // not to the request: another vehicle can pick it up immediately.
        sealed class Run
        {
            public Request Job;
            public Vector2 FailedAt;
            public int Retry, Progress, Issued=-1;
            public int TransferAt=-1, Rounds, FailedTeam=-1;
            public float Distance, Gap;
            public bool Active;
            public bool Matches(Request request) => Active && Job.Kind==request.Kind &&
                (request.Team>=0 && request.Team==Job.Team || request.Kind!=Service.Freight && (Job.At-request.At).sqrMagnitude<10*10);
        }
        readonly Dictionary<int,Run> runs=new();
        readonly Dictionary<int,(Vector2 point,int until)> coverage=new();
        readonly HashSet<Role> posted=new();
        readonly List<Request> requests=new();
        static readonly System.Comparison<Request> byPriority=CompareRequests;
        readonly List<Group> responders=new();
        readonly HashSet<int> assigned=new();
        readonly Dictionary<int,Group> supplied=new();
        int nextService, fieldPatients, fieldShortages, nextExpansion;
        bool expandingServices;
        readonly int[] fortifyAfter;
        int fortifying=-1;
        internal Town Fortifying => fortifying<0 ? null : towns[fortifying];
        readonly List<Group> available = new List<Group>(), armour = new List<Group>();
        // Where its own sections were last hurt (a kill zone to keep out of),
        // and how many wounded each section reported before.
        readonly List<(Vector2 at, int tick)> scars = new List<(Vector2,int)>();
        readonly Dictionary<int,int> hurt = new Dictionary<int,int>();
        // Each attacking section's approach: where it forms up, and where it was sent.
        readonly Dictionary<int,Vector2> axis = new Dictionary<int,Vector2>(), sent = new Dictionary<int,Vector2>();
        readonly List<Vector2> approaches = new List<Vector2>(2), patrol = new List<Vector2>();
        // The commander's terrain is immutable. Keep only the most recent
        // objective's nine public-map samples; rescore reports on each visit.
        readonly List<(float angle,float terrain,Vector2 at)> approachesOnMap=new(9);
        Vector2 sampledObjective;
        int step, attempts, launched = -1, attacking = -1, regroupUntil;
        // Each committed group's strength when the leg began. A group gone back
        // to top up its rounds leaves the tally; one gone with its wounded does not.
        readonly Dictionary<int,int> committed = new Dictionary<int,int>();
        bool rebuilding;
        int now, retryConstruction, failedBuilds;
        readonly int[] purchaseAfter=new int[Profile.Roster.Length];
        Site blockedArmourExit;
        int retryArmourExit;
        readonly int[] roster=new int[Profile.Roster.Length];
        readonly Role[] vehicleMix;
        static readonly Works[] rebuildOrder={Works.ForwardBase,Works.Clinic};
        readonly System.Comparison<Group> compareGroups;
        int escort=-1;
        readonly List<Group> escorted=new(4);
        const int MemberLimit=24, ServiceSlotTarget=24;
        internal const int AdvanceTicks=270*Production.TicksPerSecond;
        readonly Dictionary<int,int> avoidBuildings=new();
        // Site indices are stable. Positive keys are reported bases, negative
        // keys our own sites (both one-based); zero is a public map visit.
        readonly List<(int key,int retry)> failures=new(12);
        readonly HashSet<int> lastCommitment=new();
        int objectiveKey, nextVisit, progressAt;
        float bestDistance;
        // Checkpoints are measured from our yard, not from whichever group
        // last reported. A late roll call cannot undo a completed stop.
        readonly Vector2[] stops=new Vector2[3];
        int secured, arrived=-1, buildRetry, stopRetries;
        bool checkpoint, placingPost;
        Vector2 Frontier => secured==0 ? home : stops[secured-1];
        internal int Secured => secured;
        internal bool Committed(int id) => assault.Contains(id);
        // Crew reviews also run between field decisions. An earlier dispatch
        // can already have taken the other section off the flag.
        internal bool CanSpare(Group g,CommandPost reports,int tick,Structure post) =>
            !Committed(g.Id) && (towns.Count==0 ||
                CanRelieve(g,tick) && !g.Contact && !g.RecentFire(tick) &&
                (!avoidBuildings.TryGetValue(post.Id,out int until) || tick>=until) &&
                UnrelievedTown(g,reports,tick,post)<0);
        Works PostType => secured==1 ? Works.Bunker : Works.Outpost;
        const float PairDiversionReach=60;
        const float CheckpointRadius=17;
        Vector2? diversion;
        int resumeAt, nextDiversion;
        readonly HashSet<int> visitedStructures=new();
        int visiting=-1;
        // One group covers the mark. The others take the wide turn and close together.
        int support=-1, flank=-1, phase, phaseAt, swung;
        // The pair was formed against an enemy met on the way, and ends with that fight.
        bool diverted;
        Vector2 mark, firePost, flankWay, flankPost;
        // Points on the outside of the mark that a flank group starting near it
        // walks through on its way round, so the route can't cut across.
        readonly List<Vector2> swing=new List<Vector2>(4);
        // Each group's station on the current turn.
        readonly Dictionary<int,Vector2> goals=new Dictionary<int,Vector2>();
        // For checks, captures and the debrief: the pair under way and its plan.
        internal bool Flanking => flank>=0;
        internal int Holding => support;
        internal int Turning => flank;
        internal int Phase => phase;
        internal Vector2 Mark => mark;
        internal Vector2 FirePost => firePost;
        internal Vector2 FlankWay => flankWay;
        internal Vector2 FlankPost => flankPost;
        const float FireReach=62, WideReach=58, CloseReach=24, TurnArrivalSquared=15*15;
        // An attack on an objective first assembles out of the enemy's reach
        // (`rally`, null once released at `released`). One group may probe ahead while the rest wait (`probing`),
        // or the fire group may be a feint the other waits on (`feintGo`).
        Vector2? rally;
        // A direct advance halts on a line just inside the enemy's sight and
        // outside rifle range before going in: when each group got there.
        Vector2? phaseLine;
        readonly Dictionary<int,int> halted=new();
        Vector2 assembly;
        int released=-1, probing=-1, probeContact=-1, assaultFrom;
        bool feint, feintGo;
        Approach plan;
        // Anti-armour teams going with the attack against reported armour.
        readonly List<Group> hunters=new();
        internal Approach Chosen => plan;
        internal Vector2? Rally => rally;

        // The commander's own record of its operations, newest last: the
        // main one under way (`current`) and a fight met on its way (`met`).
        readonly List<Operation> operations=new(64);
        internal IReadOnlyList<Operation> Operations => operations;
        int current=-1, met=-1;
        CommandPost desk;

        int Open(Approach kind,Vector2 target,Vector2 from)
        {
            if (operations.Count==64)
            {
                operations.RemoveAt(0);
                --current;
                --met;
            }
            var op=new Operation { Start=now, End=-1, Kind=kind, Objective=target, Axis=from, Main=from, Key=objectiveKey, Armour=armour.Count>0 };
            foreach (var g in desk.Units)
            {
                if (!assault.Contains(g.Id)) continue;
                ++op.Groups;
                op.Committed+=Strength(g);
                op.AntiArmor|=LauncherReady(g);
            }
            op.Left=op.Committed;
            operations.Add(op);
            return operations.Count-1;
        }

        void Close(ref int index,bool failed)
        {
            if (index<0) return;
            var op=operations[index];
            op.Left=0;
            foreach (var g in desk.Units)
                if (committed.ContainsKey(g.Id)) op.Left+=Strength(g);
            op.End=now;
            op.Failed=failed;
            operations[index]=op;
            Learn(op);
            index=-1;
        }

        bool Cooling(int key)
        {
            foreach (var failure in failures)
                if (failure.key==key && now<failure.retry) return true;
            return false;
        }

        void Recall(CommandPost reports,int tick)
        {
            // The plan ends on this review. Give a recall the same priority
            // as a new objective so a recent move cannot strand the group.
            var point=secured>0 ? Frontier : home+ahead*30;
            foreach (var g in reports.Units)
                if (assault.Contains(g.Id))
                    Task(g,new Direction(g.Id,Around(g,point),"Fall back"),tick,0,true);
        }

        void Finish(bool failed,bool redirect=false)
        {
            if (failed && checkpoint) ++stopRetries;
            Close(ref met,false);
            Close(ref current,failed);
            checkpoint=false;
            arrived=-1;
            diversion=null;
            diverted=false;
            if (failed && objectiveKey!=0)
            {
                for (int i=failures.Count-1;i>=0;--i)
                    if (failures[i].key==objectiveKey || failures[i].retry+1800<=now) failures.RemoveAt(i);
                if (failures.Count==12) failures.RemoveAt(0);
                failures.Add((objectiveKey,now+1800));
            }
            assault.Clear();
            committed.Clear();
            escort=-1;
            support=flank=-1;
            rally=null;
            probing=probeContact=-1;
            feint=feintGo=false;
            axis.Clear();
            sent.Clear();
            launched=attacking=-1;
            regroupUntil=now+(failed && !redirect ? 900 : 200);
        }

        // A roll call can overtake a map marker. Keep the newest observation
        // even when the next roll call names somebody else.
        const int PressureMemory=600;
        readonly Dictionary<int,Sighting> reportedContacts=new();
        readonly List<int> expiredContacts=new();

        void MergeContact(in Sighting seen)
        {
            if (seen.At<0 || now-seen.At is <0 or >=PressureMemory ||
                reportedContacts.TryGetValue(seen.Key,out var old) && old.At>=seen.At || desk.Surrendered(seen.Key)) return;
            reportedContacts[seen.Key]=seen;
        }

        // Sum integer ticks so arrival order cannot sway ties.
        static int PressureTicks(int age,float distanceSquared) =>
            age is >=0 and <PressureMemory && distanceSquared<30*30 ? PressureMemory-age : 0;

        static float PressureScore(int weight) => weight>=4*PressureMemory ? 64 : weight*(16f/PressureMemory);

        float LocalPressure(CommandPost reports,Vector2 point)
        {
            int weight=0;
            foreach (var c in reports.Contacts.Values)
            {
                weight+=PressureTicks(now-c.At,(c.Position-point).sqrMagnitude);
                if (weight>=4*PressureMemory) break;
            }
            return PressureScore(weight);
        }

        Vector2 NextStop(CommandPost reports)
        {
            var stop=stops[secured];
            if (stopRetries==0) return Uncovered(stop);

            // A contested stop can stay blocked even with a different approach.
            // Allow room for the terrain search beyond a pair's diversion range.
            const float shift=PairDiversionReach+20;
            float offset=stopRetries%2==1 ? shift : -shift;
            for (int i=0;i<2;++i,offset=-offset)
            {
                var point=stop+side*offset;
                var at=own.Size.Clamp(point);
                if (map!=null && !map.Routes.NearestReachable(Frontier,point,Travel.Foot,out at,12)) continue;
                at=Uncovered(at);
                if (Exposure(at)<=0 && Recent(reports,at,now)==0) return at;
            }
            return Uncovered(stop);
        }

        bool Choose(CommandPost reports)
        {
            float best=float.PositiveInfinity;
            objectiveKey=0;
            bool known=reports.KnownBases.Count>0;
            bool needsStop=false;
            // When stock cannot cover a post, favour shorter trips from the yard.
            float shortage=own.OpenCountry ? 0 : 1-Mathf.Clamp01(own.Supplies/Blueprint.Of(PostType).Cost);
            // An objective held by reported armour waits for the means to fight it.
            bool armoured=CanFightArmour(reports);
            void Consider(int key,Vector2 point,float priority)
            {
                if (!armoured && CoveringArmour(point,stationary:true)!=null) priority+=120;
                // After the hard cooldown, let the previous failure lose its
                // influence gradually without blocking a sole remaining choice.
                foreach (var failure in failures)
                {
                    if (failure.key!=key) continue;
                    if (now<failure.retry) return;
                    priority+=24*Mathf.Clamp01(1-(now-failure.retry)/1800f);
                }
                float score=priority+Vector2.Distance(Frontier,point)+shortage*Vector2.Distance(home,point)
                    +Danger(point)*12+LocalPressure(reports,point);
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
                Consider(-1-i,site.Position,i==0 ? -2000 : site.Type==Works.ForwardBase ? -500 : 0);
            }
            foreach (var pair in reports.KnownBases)
            {
                // An outlying base is not permission to jump the whole map.
                if (secured<stops.Length && Vector2.Distance(home,pair.Value)>
                    Mathf.Max(110,Vector2.Distance(home,stops[secured])+20))
                {
                    needsStop=true;
                    continue;
                }
                Consider(pair.Key+1,pair.Value,0);
            }
            // A distant report offers only the next stop, never the final site,
            // and never one its reports put in the enemy's field of fire.
            // Prefer a direct local visit unless it entails a costly detour.
            if (needsStop) Consider(0,NextStop(reports),60+Mathf.Min(3,stopRetries)*12);
            checkpoint=needsStop && objectiveKey==0 && best<float.PositiveInfinity;
            if (checkpoint || objectiveKey!=0) return true;
            if (known) return false;
            objective=patrol[nextVisit];
            nextVisit=(nextVisit+1)%patrol.Count;
            return true;
        }
        public void PurchaseResult(Role role,string error,int tick,Site blockedExit=null)
        {
            if (error!=null) purchaseAfter[(int)role]=tick+300;
            if (blockedExit==null || towns.Count==0 || !Profile.Armored(role)) return;
            // A refund empties the queue, making the same blocked gate look ideal again.
            blockedArmourExit=blockedExit;
            retryArmourExit=tick+2*Production.RefundSeconds*Production.TicksPerSecond;
        }
        Vector2 objective;
        public readonly List<Direction> Orders = new List<Direction>();
        // The approaches chosen for the current attack, for checks and the debrief.
        public IReadOnlyList<Vector2> Approaches => approaches;
        public int Attacks { get; private set; }

        public Commander(Force own, Vector2[] posts, IReadOnlyList<Structure> buildings = null, Battlefield map = null,
            int seed = 0, IReadOnlyList<Town> towns = null)
            : this(own,posts,buildings,seed,towns,map?.Survey()) {}

        // Both planners run sequentially on one starting survey. Each owns
        // its decisions, intelligence and seed. Movement uses the live field.
        internal Commander Opponent(Force force) => new(force,map.Layout.relays,buildings,0,towns,map);

#if UNITY_EDITOR
        internal Battlefield PlanningMap => map;
#endif

        Commander(Force own,Vector2[] posts,IReadOnlyList<Structure> buildings,int seed,
            IReadOnlyList<Town> towns,Battlefield survey)
        {
            this.own = own;
            vehicleMix=new[]{own.LightTransport,Role.IFV,Role.Tank};
            this.towns=towns ?? System.Array.Empty<Town>();
            program=own.OpenCountry ? openProgram : this.towns.Count==0 ? baseProgram : townProgram;
            townPosts=new int[this.towns.Count];
            townSupport=new int[this.towns.Count];
            townPressure=new float[this.towns.Count];
            townGuards=new Group[this.towns.Count];
            townEntries=new (Group,int,Vector2)[this.towns.Count];
            townBuildings=new List<Structure>[this.towns.Count];
            for (int i=0;i<townBuildings.Length;i++) townBuildings[i]=new List<Structure>();
            townBlocks=new int[this.towns.Count];
            streets=new Town.Observation[this.towns.Count];
            awaitingRelief=new int[this.towns.Count];
            townReports=new (Vector2?,Structure,int,bool)[this.towns.Count];
            fortifyAfter=new int[this.towns.Count];
            luck=((uint)seed*2654435761u)^0x9e3779b9u;
            if (luck==0) luck=1;
            compareGroups=CompareGroups;
            this.buildings = buildings ?? System.Array.Empty<Structure>();
            map=survey;
            home = own.Yard;
            ahead = (own.Size.Center-home).normalized;
            side = Vector2.Perpendicular(ahead);
            // Service entrances face forward along the model's -z axis.
            facing = Mathf.Atan2(-ahead.x,-ahead.y)*Mathf.Rad2Deg;
            // A scout's round: the relays, then the ground either side of the
            // company's main FOB where it would put a forward base, then back
            // through the middle of the district.
            foreach (var post in posts) patrol.Add(post);
            if (posts.Length>1 && (posts[0]-home).sqrMagnitude>(posts[posts.Length-1]-home).sqrMagnitude)
                patrol.Reverse();
            var company = own.Size.Mirror(home);
            for (int i=0;i<stops.Length;++i)
            {
                var point=Vector2.Lerp(home,company,.29f+i*.22f);
                if (i==1 && posts.Length>1 && (posts[1]-point).sqrMagnitude<24*24) point=posts[1];
                if (this.map!=null && this.map.Routes.NearestReachable(home,point,Travel.Foot,out var open,12)) point=open;
                stops[i]=point;
            }
            patrol.Add(company+(home-company).normalized*70+side*45);
            patrol.Add(company+(home-company).normalized*70);
            patrol.Add(company+(home-company).normalized*70-side*45);
            patrol.Add((home+company)*.5f);
        }

        // Feedback from its own staff: the last placement went through, found no
        // room (three times and it moves on), or waits for the next truck.
        public void Placed(bool success, bool shortOfStock = false)
        {
            if (expandingServices)
            {
                expandingServices=false;
                nextExpansion=now+(success?1200:400);
                return;
            }
            if (fortifying>=0)
            {
                fortifyAfter[fortifying]=now+(success ? 400 : 1200);
                fortifying=-1;
                return;
            }
            if (placingPost)
            {
                placingPost=false;
                buildRetry=now+(success?600:200);
                return;
            }
            if (rebuilding)
            {
                rebuilding=false;
                if (success) failedBuilds=0;
                else retryConstruction=now+Mathf.Min(1200,200*++failedBuilds);
                return;
            }
            if (shortOfStock) return;
            if (success || ++attempts >= 3)
            {
                ++step;
                attempts = 0;
            }
        }

        public void Think(CommandPost reports, int tick, bool planEconomy=true, bool reviewField=true,
            IReadOnlyList<Town> crossing=null)
        {
            now=tick;
            desk=reports;
            ++decision;
            Orders.Clear();
            claimed.Clear();
            rebuilding=placingPost=expandingServices=false;
            fortifying=-1;
            bool review=planEconomy || tick>=nextService;
            if (review)
            {
                requests.Clear();
                responders.Clear();
                fieldPatients=fieldShortages=0;
            }
            if (planEconomy) System.Array.Clear(roster,0,roster.Length);
            mortarWarnings.Clear();
            warningsAt=tick;
            expiredContacts.Clear();
            foreach (var seen in reportedContacts.Values)
                if (now-seen.At>=PressureMemory || reports.Surrendered(seen.Key)) expiredContacts.Add(seen.Key);
            foreach (int key in expiredContacts) reportedContacts.Remove(key);
            foreach (var seen in reports.Contacts.Values) MergeContact(seen);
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
                        if (!p.CanReport) continue;
                        if (p.Direct is Sighting direct) MergeContact(direct);
                        if (p.Shared is Sighting shared) MergeContact(shared);
                    }
                }
                // A failed entry clears the accepted building. Match the reply
                // to our dispatch before another group is offered the same door.
                if (!g.Pending && g.Order==Intent.Garrison && tick-g.ReportedAt<CommandPost.Expiry &&
                    (g.Reply==OrderReply.Unreachable || towns.Count>0 &&
                        (g.Reply==OrderReply.Refused && g.Target<0 || StalledEntry(g))) &&
                    lastTask.TryGetValue(g.Id,out var sentOrder) && sentOrder.building>=0 &&
                    sentOrder.serial==g.Acknowledged && sentOrder.tick==g.OrderedAt &&
                    (!avoidBuildings.TryGetValue(sentOrder.building,out int until) || until<=sentOrder.tick))
                    avoidBuildings[sentOrder.building]=Mathf.Max(g.OrderedAt+1200,tick+300);
                if (g.ReportedAt>=0)
                {
                    int losses=g.Wounded+g.Dead;
                    hurt.TryGetValue(g.Id,out int before);
                    if (losses!=before)
                    {
                        if (losses>before) scars.Add((g.Position,tick));
                        else if (recovering.ContainsKey(g.Id)) recovering[g.Id]=tick+300;
                        if (losses>before || losses*2<g.Reports.Length) lightDuty.Remove(g.Id);
                        hurt[g.Id]=losses;
                    }
                }
                if (!review || g.Party>=0 || g.Safe || g.Stats==Profile.Runner) continue;
                // A lone survivor can no longer take a block.
                if (planEconomy && (g.ReportedAt<0 || g.Dead<g.Reports.Length &&
                    (towns.Count>0 ? !g.Stats.CanCapture || g.Reports.Length-g.Dead>=2 : !lightDuty.Contains(g.Id))))
                {
                    var role=g.Role==Role.AntiArmor && g.ReportedAt>=0 && !g.ArmedLauncher ? Role.Line : g.Role;
                    if (role==g.Role || g.Ready) ++roster[(int)role];
                }
                if (g.Ready && !g.Busy && g.ReportedAt>=0 && tick-g.ReportedAt<CommandPost.Expiry &&
                    (g.Role is Role.Hauler or Role.Ambulance or Role.Medic ||
                     g.Stats.ArmoredSupply && g.Id!=escort && !Repairing(g)))
                    responders.Add(g);
                if (g.ReportedAt<0 || tick-g.ReportedAt>=240) continue;
                if (g.Stats.Human) Needs(g,ref casualties);
                if (g.Ready && g.Stats.PersonalStores>0) SupplyNeeds(g,ref shortages);
            }
            // Reports append in tick order. Keep the newest 24 within three minutes.
            int drop=Mathf.Max(0,scars.Count-24);
            while (drop<scars.Count && tick-scars[drop].tick>3600) ++drop;
            if (drop>0) scars.RemoveRange(0,drop);

            Sighting? threat=null;
            int sawArmor=0;
            foreach (var c in reportedContacts.Values)
            {
                int age=tick-c.At;
                bool heavy=c.Stats.DirectArmor;
                if (heavy || c.Shape==Role.Guard) Note(c.Key,c.Position,c.At,c.Stats);
                if (heavy) ++sawArmor;
                if (age>=300 || threat is Sighting t && (c.At<t.At || c.At==t.At && c.Key>=t.Key)) continue;
                foreach (var site in own.Sites)
                {
                    float reach=site.Type==Works.ForwardBase?70:40;
                    if (site.Lost || (c.Position-site.Position).sqrMagnitude>=reach*reach) continue;
                    threat=c;
                    break;
                }
            }
            Remember(reports);
            if (towns.Count>0) ReadTownReports();
            if (planEconomy) Economy(tick,casualties,shortages,Mathf.Max(sawArmor,ArmourReported));
            if (!reviewField) return;
            if (review)
            {
                nextService=tick+40;
                supplied.Clear();
                if (responders.Count>0) Services();
            }
            Army(reports,tick,threat,crossing);
        }

        bool HasStores(Site site,int minimum=1) =>
            site.Node && (site==own.Sites[0] ? site.Ammo : site.Reported)>=minimum;

        bool Covered(Vector2 point,bool freight,int minimum=1)
        {
            foreach (var site in own.Sites)
            {
                if (site.Lost || site.Capture>0) continue;
                if (freight ? !HasStores(site,minimum) : !site.Plan.ProvidesCare) continue;
                float radius=freight?own.ResupplyReach:own.CareReach(site);
                if ((site.Position-point).sqrMagnitude<radius*radius) return true;
            }
            return false;
        }

        void Needs(Group g,ref int casualties)
        {
            // One pickup per team. Prefer living patients, then the oldest
            // roster slot. Already served rooms do not summon an ambulance.
            int priority=0;
            bool immobile=false;
            Vector2 at=default;
            foreach (ref readonly var p in g.Reports)
            {
                if (p.Condition is Condition.Fit or Condition.Exhausted || p.Recovered || p.Duty==Duty.Evacuated) continue;
                ++casualties;
                if (p.Building>=0) continue;
                int rank=p.Condition==Condition.Unable?100:p.Condition==Condition.Injured?90:50;
                if (rank<=priority || rank>50 && Covered(p.Position,false)) continue;
                priority=rank;
                immobile=p.Condition==Condition.Unable;
                at=p.Position;
            }
            // A casualty lying in ground reported armour covers waits.
            if (priority>0 && !ArmourCovers(at))
            {
                if (priority>50) ++fieldPatients;
                requests.Add(new Request(priority>50?Service.Aid:Service.Recovery,at,priority,g.Id,immobile));
            }
        }

        void SupplyNeeds(Group g,ref int shortages)
        {
            // Cargo is for other groups. Only infantry also request a shared reserve.
            bool low=g.LowAmmo;
            if (!low && (!g.Stats.Human || g.ReportedReserve*2>=g.Stats.StockLimit(g.Reports.Length))) return;
            if (Covered(g.Position,true,g.Stats.RoundCost)) return;
            if (low) ++shortages;
            ++fieldShortages;
            if (recovering.ContainsKey(g.Id) || !g.Stats.Human && Repairing(g)) return;
            bool lastGuard=low && UnrelievedTown(g,desk,now)>=0;
            // Once relief reaches the flag the old guard collects stores on its way back.
            if (low && !lastGuard && reliefSince.ContainsKey(g.Id)) return;
            // Before a driver is chosen, use the yard's wheel network.
            var at=Skirmish.Contested(desk,g,now) ?
                Skirmish.Standoff(own,desk,map,now,g.Position,home,home) : g.Position;
            int priority=g.EmptyAmmo ? 95 : low ? 85 : 55;
            requests.Add(new Request(Service.Freight,at,lastGuard ? priority+5 : priority,g.Id));
        }

        static bool OnDuty(Group g)
        {
            foreach (ref readonly var p in g.Reports)
                if (p.Duty is Duty.Carrying or Duty.Assisting) return true;
            return false;
        }

        void Services()
        {
            assigned.Clear();
            foreach (var g in responders)
            {
                if (!runs.TryGetValue(g.Id,out var run)) runs[g.Id]=run=new Run();
                if (!g.AllowsDispatch || PlayerOrder(g) || g.LowAmmo || recovering.ContainsKey(g.Id) ||
                    g.Role==Role.Medic && (OnDuty(g) || NeedsRest(g)))
                {
                    assigned.Add(g.Id);
                    if (!g.Pending) run.Active=false;
                    else if (run.Active && run.Job.Kind==Service.Freight) supplied[run.Job.Team]=g;
                    continue;
                }
                if (run.Active)
                {
                    float distance=Vector2.Distance(g.Position,run.Job.At);
                    if (distance<run.Distance-4 || distance<=10) { run.Progress=now; run.Distance=distance; }
                    bool stalled=distance>10 && (now-run.Progress>=900 || run.Issued>=0 && g.OrderedAt==run.Issued &&
                        g.ReportedAt>=g.OrderedAt && FailedMove(g).HasValue);
                    if (run.Job.Kind==Service.Freight && distance<=10 && !g.EnRoute &&
                        desk.Units[run.Job.Team] is Group target && (!target.Stats.Human || target.EmptyAmmo))
                    {
                        // Arrival buys time to meet. Only closing the gap or receiving rounds buys more.
                        float gap=Vector2.Distance(target.Position,g.Position);
                        int rounds=target.ReportedAmmo.stock;
                        if (run.TransferAt<0 || gap<run.Gap-4 || rounds>run.Rounds)
                        {
                            run.TransferAt=now;
                            run.Gap=gap;
                            run.Rounds=rounds;
                        }
                        stalled=now-run.TransferAt>=900;
                    }
                    else run.TransferAt=-1;
                    if (stalled)
                    {
                        run.FailedAt=run.Job.At;
                        run.FailedTeam=run.Job.Kind==Service.Freight ? run.Job.Team : -1;
                        run.Retry=now+1000;
                        run.Active=false;
                    }
                }
                // Finish an accepted delivery, but don't strand a damaged carrier
                // waiting for cargo at a post whose remaining stores are reserved.
                if (g.Stats.ArmoredSupply && RepairDue(g))
                {
                    if (run.Active && run.Job.Kind==Service.Freight && g.Reports[0].Reserve>=30) continue;
                    run.Active=false;
                    assigned.Add(g.Id);
                    continue;
                }
                if (g.Stats.Cargo==0 || g.Reports[0].Reserve>=(run.Active && run.Job.Kind==Service.Reload ?
                    g.Stats.Cargo*3/4 : 30)) continue;
                assigned.Add(g.Id);
                Site source=null;
                float best=float.PositiveInfinity;
                foreach (var s in own.Sites)
                {
                    if (s.Lost || s.Capture>0 || !HasStores(s) ||
                        run.Retry>now && (s.Position-run.FailedAt).sqrMagnitude<20*20) continue;
                    float d=(g.Position-s.Position).sqrMagnitude;
                    if (d<best) { source=s; best=d; }
                }
                if (source==null) { run.Active=false; continue; }
                var dir=best>1?(g.Position-source.Position).normalized:ahead;
                Serve(g,run,new Request(Service.Reload,source.Position+dir*(source.Plan.Yard+4),120));
            }
            if (requests.Count>1) requests.Sort(byPriority);
            foreach (var request in requests)
            {
                Group chosen=null;
                float best=float.PositiveInfinity;
                foreach (var g in responders)
                {
                    var run=runs[g.Id];
                    if (assigned.Contains(g.Id))
                    {
                        if (run.Matches(request))
                        {
                            if (request.Kind==Service.Freight) supplied[request.Team]=g;
                            chosen=null;
                            break;
                        }
                        continue;
                    }
                    bool fits=request.Kind switch
                    {
                        Service.Freight=>g.Stats.Cargo>0,
                        Service.Recovery=>g.Role==Role.Medic,
                        _=>g.Role is Role.Ambulance or Role.Medic
                    };
                    if (!fits || g.Id==request.Team || run.Retry>now && (request.Kind==Service.Freight &&
                        run.FailedTeam==request.Team || (run.FailedAt-request.At).sqrMagnitude<16*16)) continue;
                    bool same=run.Matches(request);
                    if (!same && (lastTask.TryGetValue(g.Id,out var last) && now-last.tick<200 ||
                        g.Stats.ArmoredSupply && RepairDue(g))) continue;
                    float score=Vector2.Distance(g.Position,request.At)-(same?40:0)-(g.Role==Role.Ambulance?15:0)
                        +(g.Stats.DirectArmor?30:0);
                    if (score>=best) continue;
                    best=score;
                    chosen=g;
                }
                if (chosen==null) continue;
                assigned.Add(chosen.Id);
                Serve(chosen,runs[chosen.Id],request);
                if (request.Kind==Service.Freight) supplied[request.Team]=chosen;
            }
            foreach (var g in responders)
            {
                if (assigned.Contains(g.Id)) continue;
                var run=runs[g.Id];
                if (secured==0 || Profile.Armored(g.Role)) { run.Active=false; continue; }
                var at=Frontier-ahead*12+side*(g.Role==Role.Hauler?8:g.Role==Role.Medic?-8:0);
                if (run.Retry<=now || (at-run.FailedAt).sqrMagnitude>=16*16)
                    Serve(g,run,new Request(Service.Standby,at,0));
            }
        }

        static int CompareRequests(Request a,Request b)
        {
            int order=b.Priority.CompareTo(a.Priority);
            if (order==0) order=a.Team.CompareTo(b.Team);
            if (order==0) order=a.At.x.CompareTo(b.At.x);
            return order!=0?order:a.At.y.CompareTo(b.At.y);
        }

        void Serve(Group g,Run run,Request request)
        {
            var recipient=request.Kind==Service.Freight ? desk.Units[request.Team] : null;
            bool standoff=recipient!=null && request.At!=recipient.Position;
            // Hold the truck while the recipient closes. If the threat clears first, drive to the waiting infantry.
            if (recipient!=null && run.Active && run.TransferAt>=0 && run.Job.Team==request.Team &&
                recipient.EmptyAmmo && (!recipient.Stats.Human || standoff || recipient.EnRoute) &&
                !Skirmish.Contested(desk,g,now)) return;
            if (standoff && map!=null && !map.Routes.Reachable(g.Position,request.At,Travel.Wheel))
            {
                var at=Skirmish.Standoff(own,desk,map,now,recipient.Position,g.Position,home);
                request=new Request(Service.Freight,at,request.Priority,request.Team);
            }
            bool same=run.Matches(request);
            if (!same)
            {
                run.TransferAt=-1;
                run.Progress=now;
                run.Distance=Vector2.Distance(g.Position,request.At);
                run.Issued=-1;
            }
            run.Job=request;
            run.Active=true;
            if (!g.EnRoute && (g.Position-request.At).sqrMagnitude<=9*9) return;
            if (same && run.Issued>=0 && !g.EnRoute && now-run.Issued<600 &&
                (g.Destination-request.At).sqrMagnitude<12*12) return;
            bool park=request.Immobile && g.Role==Role.Ambulance ||
                recipient!=null && !standoff && !recipient.Stats.Human;
            float gap=(g.Destination-request.At).sqrMagnitude;
            if (same && g.EnRoute && gap<10*10 && (!park || gap>=6*6)) return;
            var goal=request.At;
            // Keep the recipient as the progress reference, but park clear
            // of the patient or vehicle and inside service range.
            if (park) ParkBeside(g,request.At,out goal);
            string reason=request.Kind switch
            {
                Service.Freight=>"Deliver stores",
                Service.Reload=>"Collect stores",
                Service.Standby=>"Staff service point",
                _=>g.Role==Role.Medic?"Recover casualties":"Provide field care"
            };
            if (Task(g,new Direction(g.Id,Around(g,goal),reason),now,200))
            {
                run.Issued=now;
                run.TransferAt=-1;
            }
        }

        bool ParkBeside(Group g,Vector2 point,out Vector2 goal)
        {
            var from=g.Stats.Human ? Departure(g) : g.Position;
            var approach=(from-point).normalized;
            if (approach==Vector2.zero) approach=ahead;
            goal=point+approach*8;
            for (int i=0;i<4;i++,approach=Vector2.Perpendicular(approach))
            {
                var at=point+approach*8;
                if (map!=null && (!map.Routes.NearestReachable(from,at,g.Stats.Travel,out at,2) ||
                    (at-point).sqrMagnitude is <36 or >=100)) continue;
                if (g.Stats.Human && (map!=null && !map.Routes.OpenSegment(from,at,Travel.Foot) ||
                    !SafeWithdrawal(from,at))) continue;
                goal=at;
                return true;
            }
            return false;
        }

        // Allow a retreat out of contact, but never through a reported fight, even after a failed delivery.
        bool SafeWithdrawal(Vector2 from,Vector2 to)
        {
            if (CrossesFire(from,to,out _,nearest:false)) return false;
            foreach (var threat in threats)
            {
                var pass=Battlefield.NearestOnLine(threat.At,from,to);
                if (Covers(threat,to) || pass!=from && Covers(threat,pass)) return false;
            }
            foreach (var seen in reportedContacts.Values)
            {
                if (now-seen.At>=Skirmish.ContactWindow) continue;
                var closest=Battlefield.NearestOnLine(seen.Position,from,to);
                if (closest==from) closest=to;
                if ((closest-seen.Position).sqrMagnitude<Skirmish.ContestRadius*Skirmish.ContestRadius) return false;
            }
            return true;
        }

        float Danger(Vector2 p,bool againstArmour=false)
        {
            float danger = Exposure(p,againstArmour);
            foreach (var scar in scars)
                if ((scar.at-p).sqrMagnitude < 18*18) danger += 1;
            return danger;
        }

        bool Ready(Works type)
        {
            foreach (var s in own.Sites)
                if (s.Type==type && !s.Lost && (type!=Works.ForwardBase || s!=own.Sites[0])) return true;
            return false;
        }

        bool CheckpointReady()
        {
            if (own.OpenCountry) return true;
            for (int i=0;i<buildings.Count;i++)
            {
                var b=buildings[i];
                if (b.BuiltBy==own.Side && !b.Collapsed &&
                    (PostType==Works.Outpost ? b.Service is { Type: Works.Outpost, Lost: false } : b.Model=="Bunker") &&
                    (b.Center-objective).sqrMagnitude<25*25) return true;
            }
            return false;
        }

        // One queue per FOB. Prefer a short trip to the current front, but
        // send the next order elsewhere if that queue is backed up or threatened.
        int ReinforcementBase(Site avoid=null)
        {
            int choice=-1;
            float best=float.PositiveInfinity;
            var target=towns.Count>0 ? (home+own.Size.Mirror(home))*.5f : Frontier;
            for (int i=0;i<own.Sites.Count;i++)
            {
                var site=own.Sites[i];
                if (site.Lost || site.Type!=Works.ForwardBase || avoid!=null && (site==avoid || site.Capture>0)) continue;
                int waiting=own.QueueDepth(site);
                if (waiting>=Production.QueueLimit) continue;
                float cost=Vector2.Distance(target,site.Position)+waiting*60+(site.Capture>0 ? 1000 : 0);
                if (cost>=best) continue;
                best=cost;
                choice=i;
            }
            return choice;
        }

        // A completed outpost retains coverage after the marching
        // sections have moved on. Keep the new FOB within trench-link reach.
        Vector2 ForwardSite()
        {
            var point=Frontier;
            float best=0;
            foreach (var site in own.Sites)
            {
                if (site.Lost || site.Capture>0 || site.Type!=Works.Outpost) continue;
                float distance=(site.Position-home).sqrMagnitude;
                if (distance<50*50 || distance<=best) continue;
                point=site.Position;
                best=distance;
            }
            return point-ahead*18;
        }

        bool NextBuild(float minutes,out Step next,out Vector2 at,out int flag)
        {
            flag=-1;
            at=own.Sites[0].Lost ? own.Depot.Position : home;
            next=default;
            // Town works can be lost after the programme moves on. Only a
            // completed site advances these steps, never a booking.
            for (int i=program==townProgram ? 0 : step;i<program.Length;i++)
            {
                next=program[i];
                bool local=program==townProgram && next.Type is (Works.ForwardBase or Works.Outpost);
                if (i<step && !local) continue;
                if ((local || next.Type==Works.Clinic) && Ready(next.Type) ||
                    !local && next.Type==Works.ForwardBase && own.Bases>1)
                {
                    if (i==step) ++step;
                    continue;
                }
                if (minutes<next.Minutes) return false;
                if (local)
                {
                    foreach (var work in own.Works) if (work.Type==next.Type) return false;
                    flag=TownSite(next.Type,out at);
                    if (flag<0) return false;
                }
                else if (next.Type==Works.ForwardBase)
                {
                    if (secured==0) return false;
                    at=ForwardSite();
                }
                at+=ahead*next.Ahead+side*next.Side;
                return true;
            }
            return false;
        }

        // Only act on a recent report from our garrison. Reserve the next
        // combat purchase before spending on a repair or a local service.
        bool Refit(Role? reserve,int casualties,bool full)
        {
            if (own.Works.Count!=0 || now<nextExpansion) return false;
            float cash=own.Supplies-(reserve is Role role ? own.UnitCost(role) : 0);
            int staff=own.Personnel-(reserve is Role need ? Profile.Roster[(int)need].Personnel : 0);
            foreach (var g in desk.Units)
            {
                if (!g.Ready || g.Garrison<0 || g.Garrison>=buildings.Count || g.Entry.Active ||
                    g.ReportedAt<0 || now-g.ReportedAt>=CommandPost.Expiry || Engaged(g,now)) continue;
                var house=buildings[g.Garrison];
                if (house.Collapsed || house.BuiltBy!=0 && house.BuiltBy!=own.Side || ArmourCovers(house.Door)) continue;
                Works type;
                if (house.Stage>0) type=Works.Fortify;
                else if (house.CanAdapt && house.Service==null && staff>0)
                {
                    if (casualties>0 && !Ready(Works.Clinic)) type=Works.Clinic;
                    else if (full && own.Slots<ServiceSlotTarget) type=Works.Bunkhouse;
                    else if (fieldShortages>0 && !Ready(Works.Depot)) type=Works.Depot;
                    else if (!Ready(Works.Relay) && !AtHome(house.Center)) type=Works.Relay;
                    else continue;
                }
                else continue;
                var plan=Blueprint.Of(type);
                if (cash<(plan.Adaptable ? plan.ConversionCost : plan.Cost) ||
                    FailedSite(type) is Vector2 failed && (house.Center-failed).sqrMagnitude<1) continue;
                expandingServices=true;
                Orders.Add(Direction.Refit(type,house));
                return true;
            }
            return false;
        }

        Direction BuildOrder(Works type,Vector2 at)
        {
            // Only directional guns fire along +z, opposite the service entrance.
            float yaw=facing;
            if (type is Works.MGNest or Works.Bunker)
            {
                var toward=map?.Outward(own.Side,at) ?? own.Size.Mirror(home)-at;
                if (toward.sqrMagnitude<1) toward=ahead;
                yaw=Mathf.Atan2(toward.x,toward.y)*Mathf.Rad2Deg;
                // Keep the firing arc toward the enemy when a nearby ring can support this gun.
                float setback=Blueprint.Of(type).Depth*.5f+TrenchHub.Apron;
                float best=setback*setback;
                foreach (var site in own.Sites)
                {
                    if (site.Lost || site.Type!=Works.Outpost || site.Host==null || site.Host.Collapsed) continue;
                    var hub=new TrenchHub(site.Plan,site.Position,site.Yaw,own.Side);
                    for (int i=0;i<hub.Faces;i++)
                    {
                        var facingOut=hub.Normal(i);
                        if (Vector2.Dot(facingOut,toward.normalized)<.9f) continue;
                        var spot=hub.Port(i)+facingOut*setback;
                        float gap=(spot-at).sqrMagnitude;
                        if (gap>=best) continue;
                        best=gap;
                        yaw=Mathf.Atan2(facingOut.x,facingOut.y)*Mathf.Rad2Deg;
                    }
                }
            }
            else if (fortifying>=0 && type==Works.Outpost) yaw+=180;
            return Direction.Build(type,at,yaw);
        }

        // Prefer a smaller crew that can leave its house without putting
        // riflemen outdoors. Among equal crews fortify the most exposed flag.
        bool TownWorks(Role? reserve)
        {
            int cost=Blueprint.Of(Works.MGNest).Cost;
            if (own.Works.Count!=0 || own.Supplies<cost+(reserve is Role role ? own.UnitCost(role) : 0)) return false;
            var enemy=own.Size.Mirror(home);
            int choice=-1,block=-1;
            var best=(int.MaxValue,float.PositiveInfinity);
            for (int i=0;i<towns.Count;i++)
            {
                var town=towns[i];
                if (now<fortifyAfter[i] || !town.SecureFor(own.Side) || townReports[i].approach.HasValue ||
                    townPressure[i]>0 || ArmourCovers(town.Center) || Fortified(i)) continue;
                float exposure=(town.Center-enemy).sqrMagnitude;
                foreach (var g in desk.Units)
                {
                    var rank=(g.Present,exposure);
                    // A full squad already in a house won't trade it for a three-person pit.
                    if (rank.CompareTo(best)>=0 || !g.Stats.CanCapture || g.Garrison>=0 && g.Present>3 ||
                        g.Pending || !CanRelieve(g,now) ||
                        NeedsRest(g) || g.Posted && !ReportedTask(g,out _)) continue;
                    int post=OnPost(g,town,now);
                    if (post<0) continue;
                    best=rank;
                    choice=i;
                    block=post;
                }
            }
            if (choice<0) return false;
            var center=towns[choice].BlockCenter(block);
            var toward=(enemy-center).sqrMagnitude>1 ? (enemy-center).normalized : ahead;
            fortifying=choice;
            Orders.Add(BuildOrder(Works.MGNest,center+toward*7));
            return true;
        }

        bool Fortified(int index)
        {
            foreach (var b in townBuildings[index])
                if (b.BuiltBy==own.Side && b.CrewWork && TownPost(towns[index],b)) return true;
            return false;
        }

        // Optional services use surplus after the opening, a new stop, and
        // replacement buildings. Never count a queued building as operational.
        bool ExpandServices(float minutes,bool full,bool hasArmour)
        {
            if (now<nextExpansion || own.Works.Count!=0) return false;
            Works type;
            var anchor=home;
            if (full && own.Slots<ServiceSlotTarget) type=Works.Bunkhouse;
            else if (minutes<6 || secured==0 || !hasArmour) return false;
            else if (fieldShortages>=2 && !Ready(Works.Depot) && !own.Sites[0].Lost)
            {
                type=Works.Depot;
                anchor=Frontier-ahead*12;
            }
            else return false;
            var plan=Blueprint.Of(type);
            if (own.Supplies<plan.Cost+(full?0:own.UnitCost(Role.Line)) ||
                own.Personnel<plan.Staff+(full?0:DeliverySchedule.Recruits)) return false;
            expandingServices=true;
            Orders.Add(Direction.Build(type,anchor+side*18,facing));
            return true;
        }

        void Economy(int tick,int casualties,int shortages,int sawArmor)
        {
            float minutes = tick*Skirmish.Step/60;
            bool expanding=false;
            foreach (var job in own.Queue)
                if (job.Fleet) expanding=true; else ++roster[(int)job.Role];
            int line=roster[(int)Role.Line], guard=roster[(int)Role.Guard];
            int medic=roster[(int)Role.Medic], atTeams=roster[(int)Role.AntiArmor];
            bool full=own.Count+own.Reserved>=own.Slots;
            int depot=ReinforcementBase();
            bool canOrder=!full && depot>=0;
            bool hasArmour=false;
            foreach (var role in vehicleMix) if (roster[(int)role]>0) { hasArmour=true; break; }
            // Save across deliveries. If the main yard is lost, use the remaining stock.
            bool Eligible(Role role) => own.Offers(role) && tick>=purchaseAfter[(int)role] &&
                (!own.Sites[0].Lost || own.Personnel>=Profile.Roster[(int)role].Personnel && own.Supplies>=own.UnitCost(role));
            void Recruit(Role role)
            {
                if (depot!=own.DeploymentBase) Orders.Add(Direction.Base(depot));
                Orders.Add(Direction.Recruit(role));
            }
            if (full && depot>=0 && roster[(int)Role.Mole]==0 && own.Serials[(int)Role.Mole]>0)
            {
                var machine=Profile.Roster[(int)Role.Mole];
                if (Eligible(Role.Mole) && OrderCheck.Cost(own,machine.Cost,machine.Personnel).Success)
                    Recruit(Role.Mole);
                return;
            }
            // Field the faction's light transport before saving for heavier armour.
            Role? vehicle=null;
            if (towns.Count==0 && canOrder && line>=2 && guard>0)
            {
                foreach (var role in vehicleMix)
                {
                    if (roster[(int)role]!=0 || !Eligible(role)) continue;
                    vehicle=role;
                    break;
                }
            }
            // Reserve the full price and crew for the first missing role.
            Role? reserve=null;
            void Need(Role role,int count=1)
            {
                if (reserve.HasValue || roster[(int)role]>=count || !Eligible(role)) return;
                reserve=role;
            }
            void NeedBattery()
            {
                if (reserve.HasValue) return;
                bool barrage=reportedContacts.Count>=6 && roster[(int)Role.Hauler]>0;
                Role? pick=null;
                foreach (var battery in Profile.Batteries)
                {
                    var role=battery.Family;
                    if (!own.Offers(role)) continue;
                    if (roster[(int)role]>0) return;
                    if (role!=Role.Katyusha || barrage) pick=role;
                }
                if (pick.HasValue) Need(pick.Value);
            }
            bool lateSupport=vehicle!=own.LightTransport && minutes>=8;
            void FieldSupport()
            {
                if (fieldShortages>0) Need(Role.Hauler);
                if (fieldPatients>0 && medic>0) Need(Role.Ambulance);
            }
            void Specialists()
            {
                Need(Role.Scout);
                Need(Role.Engineer);
            }
            bool townMatch=towns.Count>0;
            int posts=line+guard+atTeams+roster[(int)Role.Sniper];
            int required=0;
            // A second guard already committed at a home flag is not a spare for the front.
            for (int i=0;i<towns.Count;i++)
                required+=Mathf.Max(PostsNeeded(i),Mathf.Min(Town.FrontBlocks,townPosts[i]));
            if (canOrder)
            {
                // Once a launcher has deployed, back it with armour. Repeatedly
                // replacing the team on the same exposed approach spends the tank budget.
                if (townMatch && reportedVehicle is { Still:true } && own.Serials[(int)Role.AntiArmor]>0)
                    Need(Role.Tank);
                if (sawArmor>0) Need(Role.AntiArmor);
                if (own.Serials[(int)Role.Mole]>0) Need(Role.Mole);
                // The first truck staffs a full squad. Preserve the next loads
                // for three pairs of sections on a five-town map before buying vehicles.
                Need(Role.Line,2);
                if (townMatch) Need(Role.AntiArmor);
                Need(Role.Guard);
                if (townMatch)
                {
                    // On a quiet front a light team can leave a delivery earlier.
                    if (reportedContacts.Count==0 && posts<towns.Count) Need(Role.AntiArmor,2);
                    if (posts<=towns.Count) Need(Role.Line,line+1);
                    // Rush the roof gun against infantry. It cannot stop armour.
                    if (sawArmor==0 && reportedContacts.Count>0) Need(own.LightTransport);
                    if (fieldPatients>0) Need(Role.Medic);
                    if (sawArmor>0) Need(Role.Tank);
                    FieldSupport();
                    if (posts<required)
                    {
                        // Let the slower gunners start their march before the last
                        // rifle squads. Save specialists until the flags are staffed.
                        Need(Role.Guard,2);
                        Need(Role.AntiArmor,towns.Count-2);
                        Need(Role.Line,towns.Count);
                    }
                    Need(own.LightTransport);
                    if (reportedContacts.Count>=3 && posts>=required && lateSupport)
                        NeedBattery();
                    Need(Role.IFV);
                    Need(Role.Mortar);
                    Need(Role.Drone);
                    Need(Role.Sniper);
                    Need(Role.Tank);
                    Specialists();
                }
                else if (hasArmour)
                {
                    if (fieldPatients>0) Need(Role.Medic);
                    FieldSupport();
                    if (secured>0) Need(Role.Line,3);
                    if (!vehicle.HasValue && lateSupport && reportedContacts.Count>=3 && secured>0)
                        NeedBattery();
                    if (!vehicle.HasValue)
                    {
                        Need(Role.Mortar);
                        Specialists();
                    }
                    if (!vehicle.HasValue && lateSupport && secured>=1)
                    {
                        Need(Role.Hauler);
                        if (secured>=2 && minutes>=10 && medic>0) Need(Role.Ambulance);
                        Need(Role.Drone);
                        Need(Role.Sniper);
                    }
                }
            }
            reserve??=vehicle;
            bool saveForUnit=reserve.HasValue;
            bool needsPost=checkpoint && arrived>=0 && !CheckpointReady();
            if (needsPost)
                foreach (var w in own.Works)
                    if (w.Type==PostType && (w.Start-objective).sqrMagnitude<25*25) { needsPost=false; break; }
            bool holdForBase=townMatch && !Ready(Works.ForwardBase) && reportedContacts.Count==0;
            // Fill open posts before spending a patrol's supplies on extra beds.
            bool needSlots=full || townMatch && posts>=required && own.Count+own.Reserved+Town.FrontBlocks>=own.Slots;
            bool room=own.Works.Count<2, retry=tick>=retryConstruction && room && (!own.OpenCountry || !saveForUnit);
            bool due=NextBuild(minutes,out var next,out var at,out int flag);
            int budget=due ? Mathf.Max(Skirmish.Price(next.Type,next.Span*1.3f),Mathf.CeilToInt(next.Supplies)) : 0;
            // Keep digging and building defences with surplus stores while recruits arrive.
            bool build=due && room && !needsPost && (reserve is not Role unit || next.Type==Works.Trench ||
                next.Type==Works.ForwardBase && sawArmor==0 ||
                Blueprint.Of(next.Type).Staff==0 && own.Supplies>=budget+own.UnitCost(unit));
            // A quiet flag can wait for a gun pit. One more convoy can cost
            // a whole capture when the last patrol still has to cross the map.
            bool canFortify=townMatch && !build && tick>=retryConstruction &&
                (reportedContacts.Count>0 || !canOrder || required-posts<=Town.FrontBlocks);
            bool defendFirst=canFortify && !needSlots && casualties==0 && Ready(Works.ForwardBase);
            if (needsPost && tick>=buildRetry && room && own.Supplies>=Blueprint.Of(PostType).Cost)
            {
                placingPost=true;
                Orders.Add(BuildOrder(PostType,objective+side*7));
            }
            // Secure a forward town before sending its excavator back for an optional refit.
            else if (defendFirst && TownWorks(reserve)) { }
            // One early bunkhouse makes room while the excavator moves forward.
            else if (room && !build && !needsPost && (!holdForBase || casualties>0 || needSlots && !Ready(Works.Bunkhouse)) &&
                Refit(reserve,casualties,needSlots)) { }
            else if (retry && casualties>=3 && own.Works.Count==0 && !Ready(Works.Clinic) && own.Supplies>=Blueprint.Of(Works.Clinic).Cost &&
                own.Personnel>=Blueprint.Of(Works.Clinic).Staff+(own.OpenCountry ? Profile.Roster[(int)Role.Line].Personnel : 0))
            {
                rebuilding=true;
                Orders.Add(Direction.Build(Works.Clinic,home+side*16,facing));
            }
            else if (retry && !own.OpenCountry && Rebuild()) { }
            else if (retry && !needsPost && (!holdForBase || !Ready(Works.Bunkhouse)) &&
                (full && (!due || own.SiteSlots(next.Type)<own.SiteSlots(Works.Bunkhouse)) || !saveForUnit && !due) &&
                ExpandServices(minutes,full,hasArmour)) { }
            // A gun pit costs no recruits. Keep the next unit's full price
            // aside even when its personnel are still on the next truck.
            else if (canFortify && !defendFirst && TownWorks(reserve)) { }
            else if (build && own.Supplies>=budget && own.Personnel>=Blueprint.Of(next.Type).Staff)
            {
                fortifying=flag;
                if (Blueprint.Of(next.Type).Line)
                    Orders.Add(Direction.Line(next.Type,new List<Vector2>{ at-side*next.Span*.5f, at+side*next.Span*.5f }));
                else Orders.Add(BuildOrder(next.Type,at));
            }
            // Reserve staff and supplies for this tick's build first. Compare
            // affordable offers only, counting queued as well as active units.
            int cash=(int)own.Supplies, staff=own.Personnel;
            foreach (var order in Orders)
            {
                var plan=Blueprint.Of(order.Type);
                bool converting=order.Kind==Directive.Refit && plan.Adaptable;
                cash-=converting ? plan.ConversionCost : Skirmish.Price(order.Type,plan.Line ? Vector2.Distance(order.Path[0],order.Path[1])*1.3f : 0);
                staff-=converting ? 1 : plan.Staff;
            }
            if (needsPost && !placingPost) cash-=Blueprint.Of(PostType).Cost;
            else if (build && (townMatch || line>=2) && Orders.Count==0)
            {
                cash-=budget;
                staff-=Blueprint.Of(next.Type).Staff;
            }
            if (!saveForUnit && !expanding && casualties<2 && shortages==0 &&
                own.QueueDepth(own.Sites[0])<Production.QueueLimit &&
                tick>=purchaseAfter[(int)Role.Hauler] && !own.Sites[0].Lost && !own.Inbound.FleetFull &&
                minutes>=5*own.Inbound.Fleet && staff>=Production.ConvoyStaff+Profile.Roster[(int)Role.Line].Personnel &&
                cash>=Skirmish.TruckPrice(own)+own.UnitCost(Role.Line))
            {
                Orders.Add(Direction.Fleet());
                return;
            }
            if (!canOrder) return;
            Role? recruit = null;
            int best=0;
            void Offer(Role role,int score)
            {
                if (score<=best || !Eligible(role)) return;
                if (own.UnitCost(role)>cash || Profile.Roster[(int)role].Personnel>staff) return;
                best=score;
                recruit=role;
            }
            if (casualties>=2 && medic<1) Offer(Role.Medic,135);
            if (fieldPatients>=3 && medic==1) Offer(Role.Medic,128);
            if (reserve!=Role.Tank && atTeams<Mathf.Min(2,(sawArmor+1)/2)) Offer(Role.AntiArmor,townMatch?145:125-18*atTeams);
            if (reserve.HasValue)
            {
                Offer(reserve.Value,121);
                if (!recruit.HasValue) return;
            }
            if (shortages>0 && roster[(int)Role.Hauler]==0) Offer(Role.Hauler,100);
            if (guard==1 && minutes>=8 && (!townMatch || posts<=towns.Count)) Offer(Role.Guard,78);
            if (line>=2 && medic==0 && (casualties>0 || hasArmour)) Offer(Role.Medic,68+Mathf.Min(30,casualties*4));
            if (recruit.HasValue)
            {
                if (Profile.Armored(recruit.Value) && now<retryArmourExit && own.Sites[depot]==blockedArmourExit)
                {
                    int alternate=ReinforcementBase(blockedArmourExit);
                    if (alternate>=0) depot=alternate;
                }
                Recruit(recruit.Value);
            }
        }

        static int Strength(Group g)
        {
            int points=0;
            foreach (ref readonly var p in g.Reports)
                points+=p.Condition switch { Condition.Fit=>2,Condition.Injured or Condition.Exhausted=>1,_=>0 };
            return points;
        }

        bool NeedsRest(Group g) => g.Stats.Human && (g.Wounded+g.Dead)*2>=g.Reports.Length &&
            !lightDuty.Contains(g.Id);

        bool SafeService(Site site) => site.Side==own.Side && Skirmish.ServiceOpen(site) &&
            !Skirmish.Contested(desk,site.Position,now);

        bool LocalService(Group g,bool repair)
        {
            if (!repair && (g.Dead==0 || own.Personnel<=0 || own.Supplies<g.Stats.ReplacementCost)) return false;
            var origin=Departure(g);
            foreach (var site in own.Sites)
                if (Skirmish.CanService(site.Type,repair) && (site.Type!=Works.Outpost || HasStores(site)) &&
                    (origin-site.Position).sqrMagnitude<=own.ResupplyReach*own.ResupplyReach && SafeService(site))
                    return true;
            foreach (var truck in desk.Units)
                if (Skirmish.CanService(truck.Role,repair) && truck.Ready && !truck.ActiveOrder &&
                    truck.Supply==null && truck.ReportedAt>=0 && now-truck.ReportedAt<CommandPost.Expiry &&
                    (origin-truck.Position).sqrMagnitude<=own.TruckReach*own.TruckReach && truck.ReportedReserve>0 &&
                    !Skirmish.Contested(desk,truck,now)) return true;
            return false;
        }

        bool AwaitingCare(Group g)
        {
            foreach (ref readonly var p in g.Reports)
            {
                if (p.Duty==Duty.Evacuated || p.CarePartner!=null) return true;
                if (p.Condition is Condition.Unable or Condition.Injured && Covered(p.Position,false)) return true;
                if (p.Recovered && own.Personnel>0 && own.Supplies>=g.Stats.ReplacementCost) return true;
            }
            return false;
        }

        Vector2? RecoveryPoint(Group g,bool stock,bool lastGuard,bool repair=false)
        {
            if (repair && LocalService(g,true)) return g.Position;
            Vector2 start=default;
            bool checkRoute=map!=null && (repair || lastGuard || stock && (!g.Stats.Human || g.EmptyAmmo));
            var mode=g.Stats.Human ? Travel.Foot : Travel.Wheel;
            if (checkRoute && !map.Routes.Nearest(Departure(g),mode,out start,4)) return null;
            Vector2? chosen=null;
            float nearest=float.MaxValue;
            foreach (var site in own.Sites)
            {
                bool clinic=site.Type==Works.Clinic;
                if (repair)
                {
                    if (!Skirmish.CanService(site.Type,true) || !SafeService(site)) continue;
                }
                else if (site.Lost || site.Capture>0 ||
                    (stock ? !HasStores(site,g.Stats.RoundCost) : site.Type!=Works.ForwardBase && !clinic)) continue;
                float score=(site.Position-g.Position).sqrMagnitude*(clinic?.6f:1);
                if (score>=nearest && !(g.Dead>0 && site.Type==Works.ForwardBase)) continue;
                int reach=stock || repair ? own.ResupplyReach : own.CareReach(site);
                // Let a parked vehicle stay put and keep a valid approach as it turns.
                Vector2 at;
                if (repair && (g.EnRoute || g.Pending) && (g.Destination-site.Position).sqrMagnitude<reach*reach) at=g.Destination;
                else at=ApproachSite(site);
                if (checkRoute)
                {
                    if (!map.Routes.NearestReachable(start,at,mode,out at,5) ||
                        (at-site.Position).sqrMagnitude>=reach*reach) continue;
                }
                if (repair && !SafeWithdrawal(g.Position,at)) continue;
                if (g.Dead>0 && site.Type==Works.ForwardBase) return at;
                nearest=score;
                chosen=at;
            }
            if (chosen.HasValue || repair || lastGuard || checkRoute) return chosen;
            return ApproachSite(own.Depot);

            Vector2 ApproachSite(Site site)
            {
                var direction=(g.Position-site.Position).normalized;
                return site.Position+(direction==Vector2.zero ? ahead : direction)*(site.Plan.Yard+3);
            }
        }

        bool Repairing(Group g) => repairs.TryGetValue(g.Id,out var visit) && visit.retry==0;

        bool RepairDue(Group g)
        {
            if (!g.Damaged || g.OnMission) return false;
            int full=Profile.Durability(g.Role), hull=g.Hull;
            if (full<=1 || hull<=0) return false;
            bool active=repairs.TryGetValue(g.Id,out var visit) && visit.retry==0;
            if (now<visit.retry || !active && hull*2>full) return false;
            // Repairs draw from company supplies, not the site's ammunition.
            return own.Supplies>=g.Stats.RepairCost;
        }

        bool WithdrawForRepairs(Group g,bool defence)
        {
            bool active=repairs.TryGetValue(g.Id,out var visit) && visit.retry==0;
            bool ours=active && visit.serial==g.Issued && (g.Pending || g.EnRoute) && IncomingMove(g).ours;
            if (g.Pending && !ours || g.OnMission || runs.TryGetValue(g.Id,out var run) && run.Active) return false;
            bool withdraw=!defence && (active || !supplied.ContainsKey(g.Id)) && RepairDue(g);
            if (!active && !withdraw) return false;
            if (withdraw && RecoveryPoint(g,false,false,repair:true) is Vector2 at)
            {
                int hull=g.Hull;
                float gap=Vector2.Distance(g.Position,at);
                if (!active || hull>visit.hull || gap<visit.gap-4 || gap==0 && visit.gap>0)
                    visit=(hull,gap,now,0,active ? visit.serial : -1);
                if (now-visit.progress<(gap>0 ? 900 : 300))
                {
                    // Only redirect a pending move if this desk sent it for repairs.
                    if (ours && g.Destination!=at)
                    {
                        QueueTask(g,new Direction(g.Id,at,"Return for repairs"),now);
                        visit.serial=g.Issued+1;
                    }
                    else if (!ours && (gap>0 || g.EnRoute) &&
                        Task(g,new Direction(g.Id,at,"Return for repairs"),now,100,true)) visit.serial=g.Issued+1;
                    repairs[g.Id]=visit;
                    coverage.Remove(g.Id);
                    return true;
                }
            }

            // Don't let a stalled visit bench the crew or send it straight back.
            if (g.Damaged) repairs[g.Id]=(0,0,0,now+900,-1);
            else repairs.Remove(g.Id);
            if (!ours) return false;
            QueueTask(g,new Direction(g.Id,g.Position,"Hold for orders"),now,waiting:true);
            return true;
        }

        bool Rebuild()
        {
            foreach (var type in rebuildOrder)
            {
                if (type==Works.ForwardBase && program==townProgram) continue;
                bool lost=false, standing=false;
                for (int i = 1; i < own.Sites.Count; ++i)
                {
                    var site = own.Sites[i];
                    if (site.Type != type) continue;
                    if (site.Lost) lost = true; else standing = true;
                }
                if (!lost || standing) continue;
                bool planned = false;
                foreach (var w in own.Works) planned |= w.Type == type;
                var plan = Blueprint.Of(type);
                if (planned || own.Supplies < plan.Cost || own.Personnel < plan.Staff) continue;
                var at=type==Works.ForwardBase ? ForwardSite() : own.Depot.Position-ahead*10-side*14;
                Orders.Add(Direction.Build(type,at,facing));
                rebuilding = true;
                return true;
            }
            return false;
        }

        // Candidate places to form up round an objective, on its own side, each
        // scored by how much of the final approach is hidden from the objective
        // (behind buildings, rises, hedges and trees) and how far it keeps from
        // recent kill zones. The best, and for a pincer the best at least 50
        // degrees round from it.
        void Plan(Vector2 target)
        {
            approaches.Clear();
            var back = (home-target).sqrMagnitude > 1 ? (home-target).normalized : -ahead;
            if (map == null)
            {
                approaches.Add(target+back*40);
                return;
            }
            float best = float.MinValue, second = float.MinValue;
            Vector2 first = default, other = default;
            float firstAngle = 0;
            if (sampledObjective!=target || approachesOnMap.Count==0) SampleApproaches(target,back);
            System.Span<float> scores=stackalloc float[9];
            for (int i=0;i<approachesOnMap.Count;i++)
            {
                var c=approachesOnMap[i];
                float score=c.terrain-Danger(c.at)*25-Danger(Vector2.Lerp(target,c.at,.5f))*25+
                    25*Record(target,Approach.Advance,Sector(target,c.at));
                scores[i]=score;
                if (score>best) { best=score; first=c.at; firstAngle=c.angle; }
            }
            for (int i=0;i<approachesOnMap.Count;i++)
            {
                var c=approachesOnMap[i];
                if (Mathf.Abs(c.angle-firstAngle)>=50 && scores[i]>second) { second=scores[i]; other=c.at; }
            }
            approaches.Add(approachesOnMap.Count>0 ? first : target+back*40);
            if (second>float.MinValue && second>best-40) approaches.Add(other);
        }

        void SampleApproaches(Vector2 target,Vector2 back)
        {
            sampledObjective=target;
            approachesOnMap.Clear();
            map.Routes.Nearest(home,Travel.Foot,out var start,8);
            for (float angle = -80; angle <= 80; angle += 20)
            {
                var dir=Turn(back,angle);
                if (!map.Routes.Nearest(target+dir*40,Travel.Foot,out var at,6) || !map.Routes.Reachable(at,start,Travel.Foot)) continue;
                float cover = 0;
                for (int k = 1; k <= 8; ++k)
                {
                    // Sample cover across the exposed approach, including the stretch before the final assault.
                    var q=own.Size.Clamp(target+dir*Mathf.Lerp(8,Person.RifleRange,k/8f));
                    if (!map.ClearView(target,1.6f,q,1.4f)) cover += 1;
                    if (map.Sheltered(q)) cover += .5f;
                }
                approachesOnMap.Add((angle,cover*10-Mathf.Abs(angle)*.06f,at));
            }
        }

        static Vector2 Turn(Vector2 v,float degrees)
        {
            float r=degrees*Mathf.Deg2Rad;
            return v*Mathf.Cos(r)+Vector2.Perpendicular(v)*Mathf.Sin(r);
        }

        // Open ground for people on foot near a point, reachable from `start`.
        bool Ground(Vector2 point,Vector2 start,out Vector2 at) =>
            map.Routes.Nearest(own.Size.Clamp(point),Travel.Foot,out at,6) && map.Routes.Reachable(at,start,Travel.Foot);

        // The fire position: in sight of the target's near edge and within a
        // rifle's reach of it, on the side we come from (`from`), by cover and
        // clear of recent kill zones and reported enemies; or, for a fight met on
        // the way, where the nearer group already is (`hold`). Then the flank,
        // 75 to 110 degrees round from it: the pair of wide and close points whose
        // way in is most hidden from the target. Planned on the starting
        // terrain, like every route.
        // Sight samples per metre when planning: a post or a flank is chosen
        // on approximate cover; a hundred long sight lines at full density cost
        // the commander 2.7 ms in one decision.
        const float Planning = .5f;

        float FlankCover(Vector2 threat,Vector2 at,Structure house=null,int window=-1,bool armour=false)
        {
            bool visible=house!=null
                ? Look.Through(map,house,window,at,Skirmish.BodyHeight(map,at,true,Stance.Stand),planning:Planning)
                : map==null || map.ClearView(threat,armour ? 2.24f : 1.6f,at,1.4f,Planning);
            return (visible ? 0 : 2)+(map!=null && map.Sheltered(at) ? 1 : 0);
        }

        bool PlanFlank(CommandPost reports,Vector2 target,Vector2 from,Vector2? hold=null)
        {
            if (map==null) return false;
            map.Routes.Nearest(from,Travel.Foot,out var start,8);
            var back=(from-target).sqrMagnitude>1 ? (from-target).normalized : -ahead;
            float best=float.MinValue;
            if (hold.HasValue && map.Routes.Nearest(hold.Value,Travel.Foot,out var here,4)) { firePost=here; best=0; }
            else
                for (float angle=-60;angle<=60;angle+=15)
                {
                    var bearing=Turn(back,angle);
                    for (float reach=FireReach;reach>=FireReach-14;reach-=14)
                    {
                        if (!Ground(target+bearing*reach,start,out var at)) continue;
                        // Use the same remembered map sectors as the other plans.
                        // Otherwise retries can pick the last failed route again.
                        float score=(map.AtEdge(at) ? 12 : 0)-Danger(at)*25-Recent(reports,at,now)*20-
                            Mathf.Abs(angle)*.08f+25*Record(target,Approach.Flank,Sector(target,at));
                        // The sight line only filters: skip it for a post that can't win.
                        if (score<=best) continue;
                        // Planning on the starting terrain: a sample every two metres.
                        if (!map.ClearView(at,1.5f,target+(at-target).normalized*7,1.2f,Planning)) continue;
                        best=score; firePost=at;
                    }
                }
            if (best==float.MinValue) return false;
            best=float.MinValue;
            var line=(firePost-target).normalized;
            // Keep the way round outside the target's close ring: the wide point
            // is a little over halfway round, and no straight leg from the fire
            // position to it may pass nearer the target than the fire position is.
            float clear=Mathf.Min(35,.8f*Vector2.Distance(firePost,target));
            for (int hand=1;hand>=-1;hand-=2)
            for (float angle=75;angle<=110;angle+=7)
            {
                var dir=Turn(line,hand*angle);
                if (!Ground(target+Turn(line,hand*angle*.7f)*WideReach,start,out var wide) ||
                    !Ground(target+dir*CloseReach,start,out var close) ||
                    Battlefield.DistanceToLine(target,firePost,wide)<clear) continue;
                float rest=-(Danger(wide)+Danger(close))*25-
                    (Recent(reports,wide,now)+Recent(reports,close,now))*15-Mathf.Abs(angle-90)*.12f;
                // Four samples score at most 3 hidden each: skip the sight lines
                // for a way round that can't beat the best even fully hidden.
                if (120+rest<=best) continue;
                float hidden=0;
                for (int k=1;k<=4;++k)
                {
                    var q=Vector2.Lerp(close,wide,k/4f);
                    hidden+=FlankCover(target+dir*6,q);
                }
                float score=hidden*10+rest;
                if (score>best) { best=score; flankWay=wide; flankPost=close; }
            }
            if (best==float.MinValue) return false;
            mark=target;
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
            if (arrived>=0 && objectiveKey!=0 && assault.Count>1 && target==objective)
            {
                int moving=flank;
                if (moving<0)
                    foreach (int id in assault) moving=Mathf.Max(id,moving);
                int visits=(now-arrived)/CaptureInterval;
                int turns=(visits+(g.Id==moving ? 1 : 0))/2;
                for (int i=0;i<turns;i++) approach=Vector2.Perpendicular(approach);
            }
            // The main yard has a solid central footprint. Send each team
            // to reachable ground on the side it was actually assigned.
            bool yard=objectiveKey==1 && target==objective;
            float radius=yard ? Blueprint.Of(Works.ForwardBase).Yard : 5;
            var point=target+approach*radius+Vector2.Perpendicular(approach)*((g.Id%3)-1)*4;
            return yard && map!=null && map.Routes.NearestReachable(g.Position,point,Travel.Foot,out var open,3) ? open : point;
        }

        // A reserve waiting out a barrage still owes its turn, even if the lead has arrived.
        bool TurnReached(CommandPost reports,int tick)
        {
            var turn=phase==0 ? swung<swing.Count ? swing[swung] : flankWay : flankPost;
            bool together=true;
            foreach (int id in assault)
            {
                if (id==support) continue;
                var g=reports.Units[id];
                if (!goals.TryGetValue(id,out var at)) goals[id]=at=FlankStation(g,turn);
                if ((g.Position-at).sqrMagnitude<TurnArrivalSquared) continue;
                together=false;
                if (mortarWarnings.Count>0 && CrossesFire(Departure(g),at,out _,nearest:false)) phaseAt=tick;
            }
            return together || tick-phaseAt>(phase==0 ? 1600 : 1000);
        }

        void Maneuver(CommandPost reports,int tick)
        {
            var holder=reports.Units[support];
            // A feint's main group holds until the fire group has drawn the
            // enemy's attention: in contact, or settled at its post a while.
            if (feint && !feintGo)
            {
                feintGo=holder.Contact || (holder.Position-firePost).sqrMagnitude<TurnArrivalSquared && tick-phaseAt>=400 || tick-phaseAt>=1600;
                if (!feintGo)
                {
                    // Keep the order alive without restarting the wait for its partner.
                    progressAt=tick;
                    foreach (var g in available)
                        if (g.Id==support) Task(g,new Direction(g.Id,firePost,"Feint"),tick,0,true);
                    Escort(reports,tick);
                    return;
                }
                phaseAt=tick;
            }
            while (phase<2 && TurnReached(reports,tick))
            {
                if (phase==0 && swung<swing.Count) ++swung;
                else ++phase;
                if (phase<2) goals.Clear();
                phaseAt=progressAt=tick;
                bestDistance=float.PositiveInfinity;
            }
            // A fire group trading shots short of its post stays where it is,
            // if its rifles reach the mark from there.
            if (phase==0 && holder.Contact && (holder.Position-mark).sqrMagnitude<(FireReach+8)*(FireReach+8) &&
                (holder.Position-firePost).sqrMagnitude>8*8)
                firePost=holder.Position;
            // A feint's fire group keeps firing from its post; it never goes in.
            bool closing=phase==2 && tick-phaseAt>=300 && !feint;
            goals[support]=closing ? Breach(holder,firePost,mark) : firePost;
            foreach (var g in available)
            {
                if (!assault.Contains(g.Id)) continue;
                if (g.Id!=support)
                {
                    var at=goals[g.Id];
                    Task(g,phase==2 ? Direction.Attack(g.Id,Breach(g,at,mark)) : new Direction(g.Id,at,"Flank"),tick,0,true);
                }
                // Settled near its post, the fire group is left to find its own cover.
                else if (closing || g.EnRoute || (g.Position-firePost).sqrMagnitude>=TurnArrivalSquared)
                    Task(g,closing ? Direction.Attack(g.Id,goals[support]) : new Direction(g.Id,goals[support],feint ? "Feint" : "Support by fire"),tick,0,true);
            }
            Escort(reports,tick);
        }

        // Keep the outside and inside files on their own side of the lead at each turn.
        Vector2 FlankStation(Group g,Vector2 turn)
        {
            if (g.Id==flank) return turn;
            int rank=0;
            foreach (int id in assault)
                if (id!=support && id!=flank && id<g.Id) ++rank;
            float angle=(rank==0 ? 1 : -1)*(phase==0 ? 12 : 30);
            var point=mark+Turn(turn-mark,angle);
            return map.Routes.NearestReachable(turn,point,Travel.Foot,out var open,5) ? open : turn;
        }

        // Prefer a machine gun for support and the nearest remaining group for the wide turn.
        void Pair(CommandPost reports)
        {
            Group holder=null, lead=null;
            foreach (var g in reports.Units)
            {
                if (!assault.Contains(g.Id)) continue;
                bool gun=holder?.Role==Role.Guard;
                if (gun && g.Role!=Role.Guard) continue;
                if (holder==null || !gun && g.Role==Role.Guard ||
                    (g.Position-firePost).sqrMagnitude<(holder.Position-firePost).sqrMagnitude) holder=g;
            }
            foreach (var g in reports.Units)
                if (g!=holder && assault.Contains(g.Id) &&
                    (lead==null || (g.Position-flankWay).sqrMagnitude<(lead.Position-flankWay).sqrMagnitude)) lead=g;
            Debug.Assert(holder!=null && lead!=null && holder!=lead);
            support=holder.Id;
            flank=lead.Id;
            feintGo=false;
            phase=0;
            phaseAt=now;
            Swing(lead.Position);
        }

        // From a start near the mark round to the wide point, in steps of at
        // most 35 degrees on the outside. A start far off needs none.
        void Swing(Vector2 start)
        {
            goals.Clear();
            swing.Clear();
            swung=0;
            var from=start-mark;
            float radius=Mathf.Max(WideReach,from.magnitude);
            if (map==null || from.magnitude>WideReach*1.6f) return;
            float first=Mathf.Atan2(from.y,from.x)*Mathf.Rad2Deg;
            float sweep=Mathf.DeltaAngle(first,Mathf.Atan2(flankWay.y-mark.y,flankWay.x-mark.x)*Mathf.Rad2Deg);
            int steps=Mathf.CeilToInt(Mathf.Abs(sweep)/35);
            for (int k=1;k<steps;++k)
            {
                float angle=(first+sweep*k/steps)*Mathf.Deg2Rad;
                var point=mark+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                if (map.Routes.Nearest(own.Size.Clamp(point),Travel.Foot,out var open,8)) swing.Add(open);
            }
        }

        static bool Nearby(int age,float distanceSquared) =>
            age is >=0 and <Skirmish.ContactWindow && distanceSquared<30*30;

        static int Recent(CommandPost reports,Vector2 center,int tick)
        {
            int n=0;
            foreach (var contact in reports.Contacts.Values)
                if (Nearby(tick-contact.At,(contact.Position-center).sqrMagnitude)) ++n;
            return n;
        }

        Vector2? ReportedApproach(Vector2 center,int town=-1)
        {
            Sighting? nearest=null;
            float best=float.PositiveInfinity;
            int weight=0;
            if (town>=0) townApproaches.Clear();
            foreach (var contact in (town<0 ? desk.Contacts : reportedContacts).Values)
            {
                int age=now-contact.At;
                float d=(contact.Position-center).sqrMagnitude;
                float gap=town>=0 && towns[town].Contains(contact.Position) ? 0 : d;
                if (town>=0) weight+=PressureTicks(age,gap);
                // A fresh observation on the approach can be farther out than
                // the reports that keep the flag contested after contact fades.
                if (age<0 || !contact.Stats.Human ||
                    !Nearby(age,gap) && !(contact.CloseTo(center) && desk.IsContact(contact,now)) ||
                    ArmourCovers(contact.Position)) continue;
                if (town>=0) townApproaches.Add(contact);
                if (d>best || d==best && nearest is Sighting other && contact.Key>=other.Key) continue;
                nearest=contact;
                best=d;
            }
            if (town>=0) townPressure[town]=PressureScore(weight);
            if (nearest is not Sighting seen) return null;
            return town>=0 ? TownApproach(towns[town],seen.Position) : Vector2.MoveTowards(center,seen.Position,CheckpointRadius);
        }

        bool CanCheckApproach(Group g) =>
            !g.EnRoute && !g.Posted && !g.LowAmmo && !lightDuty.Contains(g.Id) &&
            (g.Role is Role.Line or Role.Guard) && !Engaged(g,now) && !OnDuty(g);

        bool SentTo(Group g,Vector2 point) => g.Order==Intent.Move && ReportedTask(g,out var last) &&
            (towns.Count==0 || last.response) && SameGoal(last.point,point);

        bool CheckApproach(Group g,Vector2 point)
        {
            if (!CanCheckApproach(g)) return false;
            if (AtOrHeadingTo(g,point)) return true;
            // A section shifted beside another has covered the approach. A
            // failed entry leaves it open for a different section.
            if (SentTo(g,point)) return !FailedMove(g).HasValue;
            return Task(g,new Direction(g.Id,point,"Contest nearby ground"),now,200,response:true);
        }

        // Pin a nearby report for a short visit. Do not chase every position
        // update, or repeatedly visit an empty building on the same route.
        bool VisitLocal(CommandPost reports)
        {
            if (diversion.HasValue && now>=resumeAt)
            {
                if (visiting>=0) visitedStructures.Add(visiting);
                Close(ref met,false);
                diversion=null;
                if (diverted) support=flank=-1;
                diverted=false;
                nextDiversion=now+400;
                // Pause the travel clock only for the scheduled visit.
                // Repeated reports must not reset the entire leg's progress.
                progressAt+=800;
            }
            if (!diversion.HasValue && now>=nextDiversion)
            {
                // A pair takes on what it meets within rifle range by fire and
                // flank; a group alone only closes on what is near. Neither
                // turns aside for the company's main FOB and whoever is at it:
                // that is an attack of its own, planned as one.
                float reach=assault.Count>=2 && map!=null ? PairDiversionReach : 42, nearest=reach*reach;
                bool main=reports.KnownBases.TryGetValue(0,out var headquarters);
                // Infantry without anti-armour or a tank leave reported armour,
                // and the ground it was reported to cover, alone.
                bool armoured=CanFightArmour(reports);
                foreach (var g in reports.Units)
                {
                    if (!assault.Contains(g.Id)) continue;
                    void Consider(Vector2 point,int building)
                    {
                        float d=(point-g.Position).sqrMagnitude;
                        if (d>=nearest || (point-objective).sqrMagnitude<14*14 ||
                            main && (point-headquarters).sqrMagnitude<30*30 ||
                            Vector2.Dot(point-g.Position,(objective-g.Position).normalized)<-10 ||
                            !armoured && ArmourCovers(point)) return;
                        nearest=d;
                        visiting=building;
                        diversion=point;
                    }
                    foreach (var c in reports.Contacts.Values)
                        if (now-c.At<300 && (armoured || !Profile.Armored(c.Shape)))
                            Consider(c.Position,-1);
                    foreach (var site in reports.KnownBases)
                        if (site.Key!=0 && !Cooling(site.Key+1)) Consider(site.Value,-1);
                    for (int i=0;i<buildings.Count;i++)
                    {
                        var b=buildings[i];
                        if (b.Collapsed || (g.Position-b.Center).sqrMagnitude>=reach*reach || visitedStructures.Contains(b.Id) ||
                            (b.BuiltBy==0 || b.BuiltBy==own.Side || b.Model=="Outpost") && reports.OccupiedAt(b.Center)<0) continue;
                        if (map==null || map.ClearView(g.Position,g.Stats.Eye,b.Center,3.5f,null,b))
                            Consider(b.Door,b.Id);
                    }
                }
                if (diversion.HasValue)
                {
                    resumeAt=now+800;
                    // A pair takes on what it met by fire and flank: the group
                    // nearer it holds where it is and fires, the other goes round.
                    Group near=null;
                    var centre=Vector2.zero;
                    foreach (var g in reports.Units)
                    {
                        if (!assault.Contains(g.Id)) continue;
                        centre+=g.Position/assault.Count;
                        if (near==null || (g.Position-diversion.Value).sqrMagnitude<(near.Position-diversion.Value).sqrMagnitude) near=g;
                    }
                    // Fire and flank against a machine gun, or where going
                    // straight in failed nearby; otherwise mostly straight in.
                    bool round=assault.Count>=2 && (GunNear(diversion.Value) || Record(diversion.Value,Approach.Contest)<0 || Luck(1)<.35f);
                    if (round && PlanFlank(reports,diversion.Value,centre,near.Position))
                    {
                        Pair(reports);
                        diverted=true;
                        resumeAt=now+3000;
                    }
                    Close(ref met,false);
                    met=Open(diverted ? Approach.Flank : Approach.Contest,diversion.Value,centre);
                }
            }
            if (!diversion.HasValue) return false;
            if (flank>=0)
            {
                Maneuver(reports,now);
                // Over once both have gone in.
                if (phase==2 && now-phaseAt>=600) resumeAt=Mathf.Min(resumeAt,now);
                return true;
            }
            foreach (var g in available)
                if (assault.Contains(g.Id)) Task(g,new Direction(g.Id,diversion.Value,"Contest nearby ground"),now,200);
            Escort(reports,now);
            return true;
        }

        void StartLeg(CommandPost reports)
        {
            bool fromCheckpoint=plan==Approach.Stop;
            // A new leg starts clean: no pair, and no fight met on the last one.
            support=flank=-1;
            diversion=null;
            diverted=false;
            rally=null;
            phaseLine=null;
            halted.Clear();
            released=probing=probeContact=-1;
            feint=feintGo=false;
            // An enemy base or a site of ours to retake: the staff weigh the
            // approaches (see Decide). Checkpoints and patrol visits advance.
            plan=!checkpoint && objectiveKey!=0 ? Decide(reports,objective) : checkpoint ? Approach.Stop : Approach.Advance;
            if (plan==Approach.Wait)
            {
                // Not with these odds: keep the groups back for reinforcements
                // and look again in half a minute.
                int index=Open(Approach.Wait,objective,home);
                Close(ref index,false);
                Finish(false);
                regroupUntil=now+600;
                return;
            }
            if (plan==Approach.Flank && !PlanFlank(reports,objective,home)) plan=Approach.Advance;
            if (plan==Approach.Feint && !PlanFeint(objective)) plan=Approach.Advance;
            if (plan is Approach.Flank or Approach.Feint)
            {
                feint=plan==Approach.Feint;
                Pair(reports);
                approaches.Clear();
                approaches.Add(firePost);
                approaches.Add(flankWay);
            }
            else if (!checkpoint) Plan(objective);
            else
            {
                approaches.Clear();
                var stage=Vector2.MoveTowards(Frontier,objective,Mathf.Min(48,Vector2.Distance(Frontier,objective)*.55f));
                for (int i=0;i<2;++i)
                {
                    var at=stage+side*(i==0?-5:5);
                    if (map!=null && map.Routes.NearestReachable(Frontier,at,Travel.Foot,out var open,12)) at=open;
                    approaches.Add(at);
                }
            }
            // Against an enemy objective the groups first assemble out of its
            // reach on the side they will come from, where its observers can
            // see them gather; the smaller group probes when that is the plan.
            bool screened=false;
            if (objectiveKey!=0 && !checkpoint)
            {
                rally=RallyFor(flank>=0 ? firePost : approaches[0]);
                // All the usual assembly ground can be under a parked gun.
                // Give the staff a chance to send its counter before any advance.
                screened=map!=null && !rally.HasValue && CoveringArmour(objective,stationary:true)!=null;
                if (screened) { assembly=Frontier; released=now; }
            }
            axis.Clear();
            sent.Clear();
            committed.Clear();
            Group smallest=null;
            foreach (var g in reports.Units)
            {
                if (!assault.Contains(g.Id)) continue;
                committed[g.Id]=Strength(g);
                if (smallest==null || Strength(g)<Strength(smallest)) smallest=g;
                if (flank>=0)
                {
                    axis[g.Id]=g.Id==support ? firePost : FlankStation(g,flankWay);
                    continue;
                }
                var stage=approaches[axis.Count%approaches.Count];
                if (approaches.Count==1 && axis.Count>0)
                    stage+=Vector2.Perpendicular((stage-objective).normalized)*10;
                // A section still out by the old stop can approach the
                // replacement directly, without first marching back to base.
                if (checkpoint && (g.Position-objective).sqrMagnitude<(stage-objective).sqrMagnitude)
                    stage=g.Position;
                axis[g.Id]=stage;
                if (!rally.HasValue && !screened) Task(g,new Direction(g.Id,Around(g,stage),"Form up"),now,0);
            }
            if (plan==Approach.Probe)
            {
                if (smallest!=null && assault.Count>1) probing=smallest.Id;
                else plan=Approach.Advance;
            }
            launched=progressAt=now;
            bestDistance=float.PositiveInfinity;
            arrived=attacking=-1;
            // Keep the same vehicle through the checkpoints. Reconsider
            // the assignment once when the column reaches its last stop.
            if (fromCheckpoint && !checkpoint)
                foreach (var vehicle in armour)
                    if (vehicle.Role==Role.Tank) { escort=vehicle.Id; break; }
            ++Attacks;
            Close(ref met,false);
            Close(ref current,false);
            current=Open(plan,objective,flank>=0 ? firePost : approaches[0]);
            {
                var op=operations[current];
                op.Main=flank>=0 ? flankWay : approaches[0];
                operations[current]=op;
            }
            if (screened) return;
            if (rally.HasValue) Assemble(reports,now);
            else if (flank>=0) Maneuver(reports,now);
            else Escort(reports,now);
        }

        // Where an attack assembles: on the line from the objective out
        // through the way it will come in. Leave enough room for the section
        // to form up beyond rifle fire, even before defenders are reported.
        Vector2? RallyFor(Vector2 toward)
        {
            if (map==null) return null;
            var u=(toward-objective).sqrMagnitude>1 ? (toward-objective).normalized : (home-objective).normalized;
            float reach=Mathf.Min(Person.RifleRange+35,Vector2.Distance(home,objective)*.6f);
            if (reach<70) return null;
            map.Routes.Nearest(home,Travel.Foot,out var start,8);
            // Nearest the line first; then further out or a little round,
            // never where its reports place the enemy's guns or armour in range.
            foreach (float turn in turns)
            {
                var bearing=Turn(u,turn);
                foreach (float step in steps)
                    if (Ground(objective+bearing*(reach+step),start,out var at) && Exposure(at)<=0)
                    {
                        assembly=at;
                        return at;
                    }
            }
            return null;
        }

        static readonly float[] turns={0,25,-25}, steps={0,-15,-30,20,40};

        Vector2 RallySpot(Group g)
        {
            var across=Vector2.Perpendicular((assembly-objective).normalized);
            if (assault.Count<=2) return assembly+across*((g.Id%3)-1)*6;
            int rank=0;
            foreach (int id in assault) if (id<g.Id) ++rank;
            return assembly+across*(rank-(assault.Count-1)*.5f)*6;
        }

        // One group goes forward to find what holds the objective while the
        // rest wait at the rally point. Once it has drawn fire for ten
        // seconds, been hurt, or reached its point and found nothing, both
        // pull back and the staff plan the attack on what it found.
        bool Probe(CommandPost reports,int tick)
        {
            var lead=reports.Units[probing];
            bool lost=!assault.Contains(probing);
            if (!lost && lead.Contact && probeContact<0) probeContact=tick;
            committed.TryGetValue(probing,out int was);
            bool hurt=!lost && Strength(lead)<=was-2;
            bool there=!lost && (lead.Position-axis[probing]).sqrMagnitude<12*12;
            if (lost || hurt || probeContact>=0 && tick-probeContact>=200 || there && tick-released>=600 || tick-released>=2400)
            {
                // The same groups go on with the attack the probe's reports
                // now inform, from wherever it is best to come in.
                if (assault.Count==0) return false;
                StartLeg(reports);
                return true;
            }
            foreach (var g in available)
            {
                if (!assault.Contains(g.Id)) continue;
                if (g.Id==probing)
                {
                    // The lead can move as soon as everyone has assembled.
                    // Only a repeat of the probe needs the retry delay.
                    int patience=lastTask.TryGetValue(g.Id,out var last) && last.tick>=released ? 600 : 0;
                    Task(g,new Direction(g.Id,Around(g,axis[g.Id]),"Probe"),tick,patience);
                }
                else Task(g,new Direction(g.Id,RallySpot(g),"Wait for the probe"),tick,600);
            }
            Escort(reports,tick);
            return true;
        }

        // Release the groups on arrival, or after two minutes with whoever came.
        bool Assemble(CommandPost reports,int tick)
        {
            // A group that has already passed its rally on this same advance
            // (for example, on a probe) should not march back to join it.
            bool AtRally(Group g)
            {
                var spot=RallySpot(g);
                return plan==Approach.Advance
                    ? Battlefield.DistanceToLine(g.Position,spot,axis[g.Id])<20
                    : (g.Position-spot).sqrMagnitude<20*20;
            }
            bool together=true;
            foreach (var g in reports.Units)
                if (assault.Contains(g.Id) && !AtRally(g)) together=false;
            // Arrival of the last group releases the order, including after a diversion.
            if (together || tick-launched>=2400)
            {
                rally=null;
                released=launched=progressAt=tick;
                bestDistance=float.PositiveInfinity;
                var u=(assembly-objective).normalized;
                phaseLine=null;
                const float regroup=Person.RifleRange+12;
                if (plan==Approach.Advance && Vector2.Distance(assembly,objective)>=regroup+8 && map!=null)
                {
                    map.Routes.Nearest(home,Travel.Foot,out var start,8);
                    if (Ground(objective+u*regroup,start,out var line))
                    {
                        phaseLine=line;
                        // If a group already reported from the far side, the
                        // intermediate stop has served its purpose.
                        foreach (var g in reports.Units)
                            if (assault.Contains(g.Id) && Vector2.Dot(g.Position-line,u)<=0)
                            { phaseLine=null; break; }
                    }
                }
                if (flank>=0)
                {
                    phase=0;
                    phaseAt=tick;
                    Swing(reports.Units[flank].Position);
                }
                return false;
            }
            foreach (var g in available)
                if (assault.Contains(g.Id) && !AtRally(g))
                    Task(g,new Direction(g.Id,Around(g,RallySpot(g)),"Form up"),tick,600);
            Escort(reports,tick);
            return true;
        }

        // A feint: one group shows itself on the obvious way in and opens
        // fire; the other waits until it has the enemy's attention, then
        // comes in from another approach at least 50 degrees round.
        bool PlanFeint(Vector2 target)
        {
            if (map==null || approachesOnMap.Count==0) return false;
            map.Routes.Nearest(home,Travel.Foot,out var start,8);
            int front=0, main=-1;
            // SampleApproaches stores surviving bearings in ascending order.
            while (front+1<approachesOnMap.Count &&
                Mathf.Abs(approachesOnMap[front+1].angle)<Mathf.Abs(approachesOnMap[front].angle)) ++front;
            float best=float.MinValue;
            for (int i=0;i<approachesOnMap.Count;i++)
            {
                var c=approachesOnMap[i];
                if (Mathf.Abs(c.angle-approachesOnMap[front].angle)<50) continue;
                float score=c.terrain-Danger(c.at)*25+25*Record(target,Approach.Feint,Sector(target,c.at));
                if (score>best) { best=score; main=i; }
            }
            if (main<0) return false;
            var shown=(approachesOnMap[front].at-target).normalized;
            var dir=(approachesOnMap[main].at-target).normalized;
            if (!Ground(target+shown*FireReach,start,out firePost) || !Ground(target+dir*WideReach,start,out flankWay) ||
                !Ground(target+dir*CloseReach,start,out flankPost)) return false;
            mark=target;
            return true;
        }

        // Rested groups first, then reported strength, with stable IDs for ties.
        int CompareGroups(Group a,Group b)
        {
            // A change of approach favours the sections already up the road.
            if (checkpoint && stopRetries>0)
            {
                int distance=(a.Position-objective).sqrMagnitude.CompareTo((b.Position-objective).sqrMagnitude);
                if (distance!=0) return distance;
            }
            int recent=lastCommitment.Contains(a.Id).CompareTo(lastCommitment.Contains(b.Id));
            if (recent!=0) return recent;
            int score=Strength(b).CompareTo(Strength(a));
            return score!=0?score:a.Id.CompareTo(b.Id);
        }

        // Keep a support posting across several reports before reconsidering.
        bool Cover(Group g,CommandPost reports)
        {
            // Keep stationary support off the flag rotation. Entering a
            // building or marching to the next flag cancels their work.
            bool fieldTeam=g.Role is Role.Engineer or Role.Scout;
            if (fieldTeam && g.Posted) return true;
            if (!fieldTeam && g.Role!=Role.Drone && !Profile.Indirect(g.Role) &&
                (towns.Count>0 || g.Role!=Role.Sniper && !LauncherReady(g))) return false;
            // Taking stations at the tube also reads as travel. Leave the
            // crew's orders alone while its delivery is on the way.
            if (g.OnMission || Profile.Indirect(g.Role) && supplied.ContainsKey(g.Id)) return true;
            bool first=posted.Add(g.Role);
            if (coverage.TryGetValue(g.Id,out var post) && now<post.until) return true;
            var anchor=first && secured>0 ? Frontier : own.Depot.Position;
            if (g.Role==Role.Engineer && own.Works.Count>0)
                anchor=own.Works[0].Focus;
            else if (towns.Count>0)
                anchor=towns[TownChoice(g,true)].Center;
            if (first && g.Role==Role.AntiArmor)
            {
                float best=65*65;
                int latest=-1;
                Vector2 report=default;
                foreach (var c in reports.Contacts.Values)
                {
                    if (now-c.At>=300 || !Profile.Armored(c.Shape)) continue;
                    if (c.At>latest) { latest=c.At; report=c.Position; }
                    foreach (var site in own.Sites)
                    {
                        if (site.Lost) continue;
                        float d=(site.Position-c.Position).sqrMagnitude;
                        if (d<best || d==best && (site.Position.x<anchor.x ||
                            site.Position.x==anchor.x && site.Position.y<anchor.y))
                        { best=d; anchor=site.Position; }
                    }
                }
                if (latest>=0 && best==65*65)
                    anchor=Vector2.MoveTowards(report,g.Position,Person.AntiArmorEffective);
            }
            var back=(home-anchor).sqrMagnitude>1 ? (home-anchor).normalized : -ahead;
            var point=g.Role switch
            {
                Role.Mortar=>towns.Count>0 ? Vector2.MoveTowards(anchor,home,Skirmish.MortarMinimum+Town.SearchRadius+20)
                    : secured>0 ? Frontier+back*30+side*6 : home+side*6,
                _ when Profile.Battery(g.Role)=>anchor+back*((g.Stats.MinRange+g.Stats.MaxRange)*.5f),
                Role.Drone=>anchor+back*16,
                Role.Scout=>anchor-back*16+side*9,
                Role.Engineer=>anchor+back*6,
                Role.Sniper=>anchor+side*9,
                _=>anchor-side*13
            };
            if (g.Reply==OrderReply.Unreachable && FailedMove(g).HasValue && (post.point-point).sqrMagnitude<9)
                point=anchor-(point-anchor);
            point=own.Size.Clamp(point);
            if (map!=null && map.Routes.NearestReachable(g.Position,point,g.Stats.Travel,out var open,12)) point=open;
            coverage[g.Id]=(point,now+600);
            Task(g,new Direction(g.Id,Around(g,point),g.Role is Role.Sniper or Role.Drone or Role.Scout?"Observe post":Profile.Indirect(g.Role)?"Fire position":"Cover services"),now,200);
            return true;
        }

        void FightForGate(IReadOnlyList<Town> route)
        {
            var gate=route[route.Count-1];
            // Respond to a publicly claimed route. Without one the central road is shortest.
            var town=route[1];
            int block=own.Side==1 ? 3 : 1;
            for (int i=0;i<route.Count-1;i++)
            {
                var known=route[i].Reported(desk,now);
                int seen=-1;
                for (int j=0;j<Town.BlockCount;j++)
                    if (known.Block(j) is { Scoring:1 } or { Claimant:1 }) { seen=j; break; }
                if (seen<0 && !route[i].RouteHeld) continue;
                town=route[i];
                if (seen>=0) block=seen;
                break;
            }
            var post=town.BlockCenter(block);
            // Include orders on the radio so the next section does not abandon the gate.
            Group anchor=null;
            float nearest=float.PositiveInfinity;
            int squads=0;
            foreach (var g in desk.Units)
            {
                if (!g.Stats.CanCapture || g.Present<2 || g.Safe || g.Party>=0 || g.Reserved ||
                    g.Busy || now-g.ReportedAt>=CommandPost.Expiry || PlayerOrder(g)) continue;
                ++squads;
                float d=((g.EnRoute || g.Pending ? g.Destination : g.Position)-post).sqrMagnitude;
                if (d>=nearest) continue;
                nearest=d;
                anchor=g;
            }
            if (own.Side!=1 && squads<2) anchor=null;
            int destination=1;
            foreach (var g in available)
            {
                if (g==anchor)
                {
                    Task(g,new Direction(g.Id,post,own.Side==1 ? "Secure the route" : "Cut the route"),now,200);
                    continue;
                }
                var at=gate.BlockCenter(destination);
                destination=3-destination;
                if (gate.BeyondGate(g.EnRoute ? g.Destination : g.Position)) continue;
                Task(g,new Direction(g.Id,at,(own.Side==1 ? "Cross " : "Hold ")+gate.Name),now,200);
            }
            DeployVehicles(now,gate.Center,"Cover "+gate.Name);
        }

        void Army(CommandPost reports,int tick,Sighting? threat,IReadOnlyList<Town> crossing)
        {
            if (launched>=0 && (objectiveKey>0 && !reports.KnownBases.ContainsKey(objectiveKey-1) ||
                objectiveKey<0 && !own.Sites[-objectiveKey-1].Lost ||
                objectiveKey==0 && !checkpoint && reports.KnownBases.Count>0)) Finish(false);

            available.Clear();
            armour.Clear();
            posted.Clear();
            hunters.Clear();
            if (towns.Count>0) System.Array.Clear(awaitingRelief,0,awaitingRelief.Length);
            var armourTarget=launched>=0 && objectiveKey!=0 && !checkpoint && map!=null ?
                CoveringArmour(objective,stationary:true) : null;
            // A building of its own being overrun counts as a threat even unseen.
            Site pressed = null;
            bool lost=false;
            foreach (var site in own.Sites)
            {
                if (site.Lost) lost=true;
                else if (site.Capture > 0 && (pressed == null || site.Type == Works.ForwardBase)) pressed = site;
            }
            if (own.Sites[0].Lost || own.Sites[0].Capture>0) pressed=own.Sites[0];
            Vector2? danger=pressed?.Position ?? threat?.Position;

            Group defender = null, holder = null;
            int pendingDefenders=0, pendingMembers=0;
            foreach (var g in reports.Units)
            {
                if (g.Party>=0 || !g.Ready || g.ReportedAt<0 || tick-g.ReportedAt>=CommandPost.Expiry)
                {
                    assault.Remove(g.Id);
                    continue;
                }
                // A player may have taken over and handed the side back. An
                // interrupted assignment isn't a loss of the other guard.
                if (g.Reserved || g.Busy || PlayerOrder(g))
                {
                    if (assault.Remove(g.Id) && checkpoint && !NeedsRest(g)) committed.Remove(g.Id);
                    continue;
                }
                if (Profile.Armored(g.Role) && (g.Damaged || Repairing(g)) &&
                    WithdrawForRepairs(g,pressed!=null || danger is Vector2 atRisk &&
                        (g.Position-atRisk).sqrMagnitude<70*70 || UnrelievedTown(g,reports,tick)>=0)) continue;
                if (towns.Count==0 && DivertMarch(g)) continue;
                if (g.Pending)
                {
                    if (armourTarget!=null && LauncherReady(g) && IncomingMove(g).ours) hunters.Add(g);
                    if (g.Stats.DirectArmor)
                    {
                        // Keep the same escort slot until the radio replies.
                        // Support already skips issuing a second order.
                        if (!g.EmptyAmmo && !recovering.ContainsKey(g.Id) && !Repairing(g) &&
                            (!runs.TryGetValue(g.Id,out var job) || !job.Active)) armour.Add(g);
                        continue;
                    }
                    posted.Add(g.Role);
                    if (g.Purpose==MovePurpose.DefendBase) { ++pendingDefenders; pendingMembers+=g.Present; }
                    continue;
                }
                if (g.Role is Role.Hauler or Role.Ambulance) continue;
                if (g.Role==Role.Medic && OnDuty(g)) continue;
                bool casualties=NeedsRest(g);
                bool low=g.LowAmmo;
                bool delivery=supplied.TryGetValue(g.Id,out var driver) && low;
                int reliefPost=(casualties || low) && !recovering.ContainsKey(g.Id) ? UnrelievedTown(g,reports,tick) : -1;
                bool lastGuard=reliefPost>=0;
                if (lastGuard)
                {
                    awaitingRelief[reliefPost]|=1<<OnPost(g,towns[reliefPost],tick);
                    // A truck sent to stand off may never get into transfer range.
                    // Give relief a grace period, extended under fire or during delivery.
                    if (!reliefSince.TryGetValue(g.Id,out int since)) reliefSince[g.Id]=since=tick;
                    int wait=Town.Grace*Production.TicksPerSecond;
                    if (tick-since<wait || tick-since<2*wait && (delivery || g.PinnedDown || Engaged(g,tick)) ||
                        low && Covered(g.Position,true,g.Stats.RoundCost)) continue;
                    delivery=false;
                }
                else if (towns.Count>0 && reliefSince.Remove(g.Id)) delivery=false;
                // Give each replacement a muster and a roll call. Only a change
                // in strength buys more time at the yard.
                if (casualties && !low)
                {
                    bool resting=recovering.TryGetValue(g.Id,out int due);
                    bool muster=(resting || !g.EnRoute) && LocalService(g,false);
                    if (resting && (muster || Covered(g.Position,false)))
                    {
                        if (tick<due && (muster || AwaitingCare(g))) continue;
                        recovering.Remove(g.Id);
                        lightDuty.Add(g.Id);
                        casualties=false;
                    }
                    else if (muster)
                    {
                        assault.Remove(g.Id);
                        recovering[g.Id]=tick+300;
                        continue;
                    }
                }
                if (casualties || low && (!delivery || g.EmptyAmmo))
                {
                    bool dry=!casualties && !lastGuard && g.Stats.Human && g.EmptyAmmo;
                    if (dry && (delivery && (g.PinnedDown || g.Entry.Active || OnDuty(g)) ||
                        g.ReportedSupply.stock>0 && Engaged(g,tick))) continue;
                    assault.Remove(g.Id);
                    if (!casualties) committed.Remove(g.Id);
                    // Wait for the driver to stop before choosing a meeting point.
                    if (!casualties && delivery)
                    {
                        int reach=driver.Stats.ArmoredSupply ? own.ArmorSupplyReach : own.TruckReach;
                        bool parked=runs[driver.Id].TransferAt>=0 && !driver.Pending && !driver.EnRoute;
                        if (!parked || (g.Position-driver.Position).sqrMagnitude<=reach*reach)
                        {
                            if (g.EnRoute && (!parked || (g.Destination-driver.Position).sqrMagnitude>reach*reach))
                                Task(g,new Direction(g.Id,g.Position,"Wait for stores"),tick,100,true);
                            continue;
                        }
                        if (!FailedMove(g).HasValue && ParkBeside(g,driver.Position,out var meet))
                        {
                            Task(g,new Direction(g.Id,meet,"Meet supply truck"),tick,100,true);
                            continue;
                        }
                        if (g.Stats.Human)
                        {
                            // A new contact can close a route the squad has already started.
                            if (g.EnRoute) Task(g,new Direction(g.Id,g.Position,"Wait for stores"),tick,100,true);
                            continue;
                        }
                    }
                    if (RecoveryPoint(g,low,lastGuard) is not Vector2 at) continue;
                    var goal=Around(g,at);
                    if (dry && !SafeWithdrawal(Departure(g),goal)) continue;
                    bool returning=recovering.ContainsKey(g.Id);
                    recovering[g.Id]=tick+300;
                    Task(g,new Direction(g.Id,goal,"Recover and resupply"),tick,returning?300:100);
                    continue;
                }
                if (recovering.TryGetValue(g.Id,out int until))
                {
                    if (tick<until || g.EnRoute && tick<until+900) continue;
                    recovering.Remove(g.Id);
                }
                if (g.Stats.DirectArmor)
                {
                    if (!runs.TryGetValue(g.Id,out var run) || !run.Active) armour.Add(g);
                    continue;
                }
                if (armourTarget!=null && LauncherReady(g)) { hunters.Add(g); continue; }
                if (g.Role==Role.Medic || Cover(g,reports)) continue;
                if (!g.Stats.CanCapture) continue;
                if (towns.Count>0 || crossing!=null)
                {
                    available.Add(g);
                    continue;
                }
                // Acknowledging a defence order must not free its place while the squad is still marching.
                if (danger is Vector2 target && g.Purpose==MovePurpose.DefendBase && g.EnRoute &&
                    SentTo(g,target) && !FailedMove(g).HasValue)
                {
                    ++pendingDefenders;
                    pendingMembers+=g.Present;
                    continue;
                }
                if (defender == null && !assault.Contains(g.Id)) { defender = g; continue; }
                if (holder == null && !assault.Contains(g.Id)) { holder = g; continue; }
                available.Add(g);
            }

            if (crossing!=null)
            {
                FightForGate(crossing);
                return;
            }
            if (towns.Count>0)
            {
                TownOrders(reports);
                return;
            }
            // Depleted sections take the posts at home; full ones go forward.
            for (int i=0;i<available.Count;i++)
            {
                var g=available[i];
                if (!lightDuty.Contains(g.Id) || assault.Contains(g.Id)) continue;
                if (defender!=null && !lightDuty.Contains(defender.Id)) { available[i]=defender; defender=g; }
                else if (holder!=null && !lightDuty.Contains(holder.Id)) { available[i]=holder; holder=g; }
            }

            // A transient contact must not suspend the rest of the decision
            // cycle. Keep existing commitments unless a site is being lost.
            if (danger.HasValue)
            {
                var at=danger.Value;
                int quota=(pressed!=null || Recent(reports,at,tick)>4 ? 2 : 1)-pendingDefenders;
                int budget=MemberLimit-pendingMembers;
                // Reserve a place only for an order we can actually send,
                // or a group already at (or bound for) the requested point.
                bool CanRespond(Group g) => g!=null && g.Present<=budget &&
                    (AtOrHeadingTo(g,at) || CanTask(g,tick,120,true));
                void Assign(ref Group group)
                {
                    if (quota<=0 || !CanRespond(group)) return;
                    Task(group,Direction.DefendBase(group.Id,at),tick,120,true);
                    budget-=group.Present;
                    group=null;
                    --quota;
                }
                Assign(ref defender);
                Assign(ref holder);
                while (quota>0)
                {
                    Group nearest=null;
                    foreach (var g in available)
                        if (CanRespond(g) && (!assault.Contains(g.Id) || pressed!=null) && (nearest==null ||
                            (g.Position-at).sqrMagnitude<(nearest.Position-at).sqrMagnitude)) nearest=g;
                    if (nearest==null) break;
                    if (assault.Remove(nearest.Id) && checkpoint) committed.Remove(nearest.Id);
                    available.Remove(nearest);
                    Assign(ref nearest);
                }
                if (pressed!=null && assault.Count==0)
                {
                    if (launched>=0) Finish(false);
                    DeployVehicles(tick,at,"Support the defence");
                    return;
                }
            }

            if (launched>=0 && assault.Count==0) Finish(!checkpoint || committed.Count>0);
            float minutes = tick*Skirmish.Step/60;
            bool canStart=assault.Count==0 && tick>=regroupUntil;
            const float pairAt=5,commitAt=12;
            // A ready escort lets the first pair leave early while a third squad guards home.
            bool readyPair=own.OpenCountry || minutes>pairAt || lost ||
                armour.Count>0 && defender!=null && available.Count>0;
            if (canStart && holder!=null && !danger.HasValue && readyPair)
            {
                // Open districts can send the first pair from a quiet base
                // without waiting for a clinic.
                bool supported=own.OpenCountry || Ready(Works.Clinic);
                if (stopRetries==0 && (supported || minutes>commitAt) && available.Count==0 && defender!=null && reports.KnownBases.Count>0)
                {
                    available.Add(defender);
                    defender=null;
                }
                if (available.Count==1)
                {
                    available.Add(holder);
                    holder=null;
                }
                else if (secured==stops.Length && failures.Count>0 && defender!=null &&
                    AtHome(defender.Position) && !lightDuty.Contains(holder.Id))
                {
                    // On a second assault, relieve a forward guard instead of waiting for a pair from the rear.
                    for (int i=0;i<available.Count;i++)
                        if ((available[i].Position-Frontier).sqrMagnitude>(holder.Position-Frontier).sqrMagnitude)
                            (holder,available[i])=(available[i],holder);
                }
                else if (available.Count>=2 && holder.Role==Role.Line && !available.Exists(g=>g.Role==Role.Line))
                {
                    // Keep one of the smaller groups on the post instead.
                    // Keep the strongest rested group available to move.
                    available.Sort(compareGroups);
                    int last=available.Count-1;
                    var swap=available[last];
                    available[last]=holder;
                    holder=swap;
                }
            }
            // A failed checkpoint can leave the first section far from home.
            // Keep a squad that is actually at the yard before sending the next pair.
            if (canStart && stopRetries>0 && (defender==null || !AtHome(defender.Position)))
            {
                if (holder!=null && AtHome(holder.Position)) (holder,defender)=(defender,holder);
                else for (int i=0;i<available.Count;i++)
                {
                    var g=available[i];
                    if (!AtHome(g.Position)) continue;
                    if (defender!=null) available[i]=defender;
                    else available.RemoveAt(i);
                    defender=g;
                    break;
                }
            }
            // On the first checkpoint retry, keep a local reserve at the crossroads
            // instead of recalling a forward squad to swap places with it.
            if (canStart && stopRetries>0 && secured==0 && holder!=null && !AtHome(holder.Position) && !lightDuty.Contains(holder.Id))
                for (int i=0;i<available.Count;i++)
                    if (AtHome(available[i].Position))
                    {
                        (holder,available[i])=(available[i],holder);
                        break;
                    }
            // Routine staffing can wait for a quiet report. A section briefly
            // stationary in a fight is not idle. Urgent recalls and recovery
            // are handled above and player orders never pass through here.
            if (defender != null && !Engaged(defender,tick)) Defend(defender,tick,reports);
            if (holder != null && !Engaged(holder,tick))
            {
                var post = secured>0 ? Frontier : home+ahead*36;
                if (Strongpoint(holder,post,reports,tick) is Structure hold)
                    Task(holder,new Direction(holder.Id,hold.Door,NamedTask("Hold ",hold.Name),hold.Id),tick,400);
                else Task(holder,new Direction(holder.Id,Around(holder,post),"Hold the crossroads"),tick,400);
            }
            if (canStart &&
                (available.Count>=3 || available.Count>=2 && readyPair) && Choose(reports))
            {
                int members=0;
                available.Sort(compareGroups);
                lastCommitment.Clear();
                // After a failed visit to this base, let spare groups join the
                // retry only once the route is secured and home has a guard.
                // Keep the same personnel budget and the usual opening pair.
                int limit=2;
                if (objectiveKey>0 && secured==stops.Length && !danger.HasValue &&
                    defender!=null && AtHome(defender.Position))
                    foreach (var failure in failures)
                        if (failure.key==objectiveKey) { limit=4; break; }

                // Prefer a mix of roles before taking a second rifle squad.
                for (int pass=0;pass<2 && assault.Count<limit;++pass)
                foreach (var g in available)
                {
                    if (assault.Count==limit) break;
                    if (assault.Contains(g.Id) || members+g.Present>MemberLimit) continue;
                    if (pass==0 && (lightDuty.Contains(g.Id) || assault.Count>0 && g.Role==available[0].Role &&
                        !(checkpoint && stopRetries>0))) continue;
                    assault.Add(g.Id);
                    members+=g.Present;
                    lastCommitment.Add(g.Id);
                }
                StartLeg(reports);
                return;
            }
            if (assault.Count == 0)
            {
                // A handover at a post used to send the whole fleet across
                // the map and straight back. Keep each vehicle with a nearby
                // group between assignments, using the latest reports.
                for (int i=0;i<armour.Count;i++)
                {
                    var vehicle=armour[i];
                    Group closest=null;
                    float distanceSquared=float.PositiveInfinity;
                    foreach (var group in reports.Units)
                    {
                        if (!group.Ready || group.Party>=0 || !group.Stats.Human ||
                            group.Role==Role.Medic || group.ReportedAt<0 ||
                            tick-group.ReportedAt>=CommandPost.Expiry || recovering.ContainsKey(group.Id)) continue;
                        float d=(vehicle.Position-group.Position).sqrMagnitude;
                        if (d>=distanceSquared) continue;
                        closest=group;
                        distanceSquared=d;
                    }
                    Support(vehicle,closest?.Position ?? Frontier,"Support the line",i,tick);
                }
                return;
            }
            bool closingPair=flank>=0 && phase==2 && !diversion.HasValue;
            int left = 0, near = 0, approaching = 0;
            float distance=0;
            foreach (var g in reports.Units)
            {
                if (!assault.Contains(g.Id)) continue;
                left += Strength(g);
                var stage=axis[g.Id];
                if ((g.Position-stage).sqrMagnitude < 22*22 ||
                    (g.Position-objective).sqrMagnitude<(stage-objective).sqrMagnitude) ++near;
                // A feint keeps support at its post throughout. Count that
                // group's strength but don't wait for it at the destination.
                if (closingPair && feint && g.Id==support && !rally.HasValue) continue;
                ++approaching;
                var next=objective;
                if (rally.HasValue) next=RallySpot(g);
                else if (!closingPair && flank>=0 && goals.TryGetValue(g.Id,out var goal)) next=goal;
                else if (!closingPair && attacking<0) next=stage;
                distance+=Vector2.Distance(g.Position,next);
            }
            distance=approaching==0 ? float.PositiveInfinity : distance/approaching;
            if (!diversion.HasValue && distance<bestDistance-5)
            {
                bestDistance=distance;
                progressAt=tick;
            }
            int strength=0;
            foreach (int points in committed.Values) strength+=points;
            // Once reports place the group on the objective, closing another
            // five metres may be impossible. Bound the contest separately
            // from the march; never waive the strength check. A flank takes
            // the long way round and gets longer to arrive.
            if (objectiveKey!=0 && (attacking>=0 || closingPair) && arrived<0 && distance<11)
            {
                arrived=tick;
                diversion=null;
            }
            // Movement is reported for the whole group, position for its
            // leader. Entering the stop prevents a diversion before anyone settles.
            bool entered=false;
            Group guard=null;
            if (checkpoint && !diversion.HasValue)
            {
                foreach (var g in available)
                {
                    if (!assault.Contains(g.Id) || !InsideStop(g.Position)) continue;
                    entered=true;
                    if (!Settled(g)) continue;
                    if (guard==null || !CanCheckApproach(g)) guard=g;
                }
                if (guard!=null && arrived<0) arrived=tick;
            }
            bool timedOut=arrived<0
                ? tick-launched>(flank>=0 ? 7200 : AdvanceTicks) || (!diversion.HasValue && tick-progressAt>=1400)
                : objectiveKey!=0 && (tick-arrived>=2400 || distance>22 && tick-progressAt>=1400);
            if (left*10 < strength*6 || timedOut)
            {
                Recall(reports,tick);
                Finish(true);
                return;
            }
            if (flank>=0 && phase<2 && !(assault.Contains(support) && assault.Contains(flank)))
            {
                // A reserve can take over a missing role. Never send a lone survivor in.
                if (assault.Count>=2) Pair(reports);
                else if (diversion.HasValue) resumeAt=now;
                else
                {
                    Recall(reports,tick);
                    Finish(false);
                    return;
                }
            }
            if (rally.HasValue && !diversion.HasValue && Assemble(reports,tick)) return;
            if (armourTarget!=null && attacking<0 && !diversion.HasValue && arrived<0)
            {
                if (released<0) { assembly=Frontier; released=tick; }
                ArmourFirst(reports,armourTarget,tick);
                return;
            }
            if (probing>=0 && Probe(reports,tick)) return;
            if (flank>=0 && !diversion.HasValue)
            {
                Maneuver(reports,tick);
                return;
            }
            if (checkpoint && (entered || arrived>=0))
            {
                HoldCheckpoint(guard,reports,tick);
                return;
            }
            if (arrived<0 && VisitLocal(reports)) return;
            if (!checkpoint && objectiveKey==0 && attacking>=0 && distance<CheckpointRadius)
            {
                Finish(false);
                return;
            }
            bool go = attacking >= 0 || near*3 >= assault.Count*2 || (near>0 && tick-launched > 1200);
            if (!go)
            {
                // From a rally point the first group goes forward and the
                // second follows a quarter of a minute later, round any
                // reported weapon the way crosses.
                int lead=int.MaxValue;
                foreach (int id in assault) lead=Mathf.Min(lead,id);
                foreach (var g in available)
                {
                    if (!assault.Contains(g.Id)) continue;
                    if (released<0) Task(g,new Direction(g.Id,axis[g.Id],"Form up"),tick,600);
                    else if (g.Id==lead || tick-released>=300 || reports.Units[lead].Contact)
                    {
                        var goal=axis[g.Id];
                        int waypointFrom=released;
                        if (phaseLine.HasValue)
                        {
                            var spot=phaseLine.Value+Vector2.Perpendicular((phaseLine.Value-objective).normalized)*((g.Id%3)-1)*8;
                            halted.TryGetValue(g.Id,out int reached);
                            // A group returning from a diversion may already
                            // have crossed the line away from its assigned spot.
                            if (reached==0 && ((g.Position-spot).sqrMagnitude<15*15 ||
                                Vector2.Dot(g.Position-spot,phaseLine.Value-objective)<=0))
                                halted[g.Id]=reached=tick;
                            if (reached==0) goal=spot;
                            else if (tick-reached<300 && !g.Contact) continue;
                            else waypointFrom=reached;
                        }
                        // Keep the normal radio interval on release from a rally
                        // or halt. The longer retry delay belongs to this waypoint
                        // only, not the order that brought the group here.
                        int patience=lastTask.TryGetValue(g.Id,out var last) && last.tick>=waypointFrom ? 600 : 0;
                        Task(g,new Direction(g.Id,Around(g,goal),"Advance"),tick,patience);
                    }
                }
                Escort(reports,tick);
                return;
            }
            // Reconsider the approach before the same order is eligible for retry.
            const int attackRetry=600;
            if (attacking<0 || tick-attacking>=attackRetry)
            {
                if (attacking<0)
                {
                    progressAt=tick;
                    bestDistance=float.PositiveInfinity;
                    assaultFrom=tick;
                }
                attacking = tick;
                // A direct advance goes in by fire and movement: the machine
                // gunners (else the group that led) cover from their position
                // for the first half minute while the rifles assault, then follow.
                int cover=-1;
                if (plan==Approach.Advance && released>=0 && assault.Count>=2 && tick-assaultFrom<400)
                {
                    cover=int.MaxValue;
                    foreach (int id in assault) cover=Mathf.Min(cover,id);
                    foreach (var g in reports.Units)
                        if (assault.Contains(g.Id) && g.Role==Role.Guard) { cover=g.Id; break; }
                }
                foreach (var g in reports.Units)
                {
                    if (!assault.Contains(g.Id)) continue;
                    // Each comes in from its own approach, so the company is hit
                    // from more than one side at once.
                    var from=axis[g.Id];
                    var point=g.Id==cover ? from : Breach(g,from,objective);
                    // Held up by wire or tank traps: try the other approach.
                    if (approaches.Count>1 && g.OrderedAt>=launched && FailedMove(g) is Vector2 failed &&
                        (g.Purpose==MovePurpose.Attack || failed==from))
                    {
                        axis[g.Id] = approaches[(approaches.IndexOf(from)+1)%approaches.Count];
                        point = axis[g.Id];
                    }
                    sent[g.Id] = point;
                }
                // Back in after the covering half minute, not a full refresh later.
                if (cover>=0) attacking=tick-200;
            }
            foreach (var g in available)
                if (assault.Contains(g.Id) && sent.TryGetValue(g.Id,out var goal))
                    Task(g,Direction.Attack(g.Id,goal),tick,g.Purpose==MovePurpose.Attack?attackRetry:200);
            Escort(reports,tick);
        }

        bool InsideStop(Vector2 p)
        {
            float radius=arrived<0 ? CheckpointRadius : 22;
            return (p-objective).sqrMagnitude<=radius*radius;
        }

        bool Settled(Group g) => InsideStop(g.Position) && !g.Reports[g.LeaderSlot].EnRoute &&
            (!g.EnRoute || InsideStop(g.Destination));

        // A roll call can precede the map marker. Wait for confirmation
        // before leaving, but give no movement order from the warning alone.
        bool AwaitingContact(Group g)
        {
            if (!g.Contact) return false;
            bool Local(Sighting? report) => report is Sighting s && s.At<=now &&
                s.CloseTo(objective) && desk.IsContact(s,now) &&
                (!desk.Contacts.TryGetValue(s.Key,out var marker) || marker.At<s.At);
            foreach (ref readonly var p in g.Reports)
                if (Local(p.Direct) || Local(p.Shared)) return true;
            return false;
        }

        void HoldCheckpoint(Group guard,CommandPost reports,int tick)
        {
            if (arrived>=0 && tick-arrived>=3000)
            {
                // The pair is still forward and together. Change approaches without
                // waiting out a retreat reserved for losses and broken marches.
                Finish(true,redirect:guard!=null);
                return;
            }
            var approach=guard!=null ? ReportedApproach(objective) : null;
            bool regroup=false;
            int waiting=assault.Count;
            foreach (var g in available)
            {
                if (!assault.Contains(g.Id)) continue;
                if (Settled(g))
                {
                    if (!AwaitingContact(g)) --waiting;
                    if (g!=guard && approach is Vector2 at && !CheckApproach(g,at) &&
                        !g.EnRoute && FailedMove(g).HasValue)
                        CheckApproach(guard,at);
                    continue;
                }
                if (Engaged(g,tick) || OnDuty(g)) continue;
                // An accepted walk may end beside the first section. Keep
                // it intact unless the group actually reports a blockage.
                var point=objective;
                if (g.OrderedAt>=launched && FailedMove(g) is Vector2 failed && InsideStop(failed))
                {
                    point=Vector2.MoveTowards(objective,axis[g.Id],CheckpointRadius);
                    if (failed==point)
                    {
                        // A guard can secure a quiet stop alone. Pick a new
                        // pair rather than carry a blocked partner into the next leg.
                        if (arrived>=0 && tick-arrived>=1200) { --waiting; regroup=true; }
                        continue;
                    }
                }
                else if (g.EnRoute && InsideStop(g.Destination)) continue;
                Task(g,new Direction(g.Id,point,"Consolidate"),tick,400);
            }
            // Give a quiet checkpoint at least 20 seconds to settle.
            // A blocked fortification must not hold the advance indefinitely.
            if (guard!=null && waiting==0 && tick-arrived>=400 &&
                (CheckpointReady() || tick-arrived>=1200) && !approach.HasValue && Recent(reports,objective,tick)==0)
            {
                // Only a stop actually held becomes the next leg's starting point.
                stops[secured]=objective;
                ++secured;
                stopRetries=0;
                if (!regroup && Choose(reports)) StartLeg(reports);
                else Finish(false);
                return;
            }
            Escort(reports,tick);
        }

        void DeployVehicles(int tick,Vector2 anchor,string reason)
        {
            for (int i=0;i<armour.Count;++i)
                Support(armour[i],anchor,reason,i,tick);
        }

        static bool Trailing(Group vehicle,Vector2 anchor) => (anchor-vehicle.Position).sqrMagnitude>24*24;

        void Support(Group vehicle,Vector2 anchor,string reason,int slot,int tick)
        {
            if (!CanTask(vehicle,tick,100,true)) return;
            var back=(home-anchor).sqrMagnitude>1 ? (home-anchor).normalized : -ahead;
            float lane=(slot%2==0 ? -1 : 1)*((slot+1)/2)*8;
            bool trailing=Trailing(vehicle,anchor);
            var at=own.Size.Clamp(anchor+back*(trailing ? 8 : 12)+Vector2.Perpendicular(back)*lane);
            if (map!=null && map.Routes.NearestReachable(vehicle.Position,at,Travel.Wheel,out var road,12)) at=road;
            if (vehicle.Stats.MountedGun && ArmourCovers(at)) return;
            bool refresh=trailing && (vehicle.Destination-at).sqrMagnitude>12*12;
            Task(vehicle,new Direction(vehicle.Id,at,reason),tick,refresh?100:200,refresh);
        }

        // Repeated reviews of an unchanged posting share the same radio caption.
        readonly Dictionary<(string,string),string> captions=new();
        string NamedTask(string action,string name)
        {
            if (!captions.TryGetValue((action,name),out var label)) captions[(action,name)]=label=action+name;
            return label;
        }

        void Escort(CommandPost reports, int tick)
        {
            Accompany(reports,tick);
            if (armour.Count==0) return;
            Group primary=null;
            foreach (var vehicle in armour)
            {
                if (vehicle.Id==escort) { primary=vehicle; break; }
                if (primary==null && vehicle.Role==Role.Tank && (secured<stops.Length || Attacks%2==0)) primary=vehicle;
            }
            primary??=armour[Mathf.Max(0,Attacks-1)%armour.Count];
            escort=primary.Id;
            // Vehicles take the committed groups in turn, nearest to the
            // primary first, so no group gets a second vehicle while another
            // has none.
            escorted.Clear();
            foreach (var g in reports.Units)
            {
                if (!assault.Contains(g.Id)) continue;
                float d=(g.Position-primary.Position).sqrMagnitude;
                int at=escorted.Count;
                while (at>0 && d<(escorted[at-1].Position-primary.Position).sqrMagnitude) --at;
                escorted.Insert(at,g);
            }
            if (escorted.Count==0) return;
            Support(primary,escorted[0].Position,NamedTask("Support ",escorted[0].Call),0,tick);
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
                if (slot>=escorted.Count && plan==Approach.Advance && objectiveKey>0 && secured==stops.Length &&
                    lastCommitment.Count<=2 && released<0 && attacking<0 && (!rally.HasValue ||
                    Trailing(vehicle,first.Position) &&
                    (vehicle.Position-group.Position).sqrMagnitude>(first.Position-group.Position).sqrMagnitude))
                {
                    Support(vehicle,Frontier,"Support the line",slot,tick);
                    continue;
                }
                Support(vehicle,group.Position,NamedTask("Support ",group.Call),slot,tick);
            }
        }

        // Against reported armour, anti-armour teams go with the attack, a
        // little behind the group nearest the objective.
        void Accompany(CommandPost reports,int tick)
        {
            if (hunters.Count==0) return;
            Group lead=null;
            foreach (var g in reports.Units)
                if (assault.Contains(g.Id) && (lead==null || (g.Position-objective).sqrMagnitude<(lead.Position-objective).sqrMagnitude)) lead=g;
            if (lead==null) return;
            var back=(home-lead.Position).sqrMagnitude>1 ? (home-lead.Position).normalized : -ahead;
            foreach (var h in hunters)
                Task(h,new Direction(h.Id,lead.Position+back*8,NamedTask("Hunt armour with ",lead.Call)),tick,200);
            RecordHunters();
        }

        void RecordHunters()
        {
            if (current>=0)
            {
                var op=operations[current];
                op.AntiArmor=true;
                operations[current]=op;
            }
        }

        bool Engaged(Group group,int tick)
        {
            if (group.RecentFire(tick)) return true;
            foreach (ref readonly var member in group.Reports)
            {
                if (member.Condition is Condition.Unable or Condition.Dead) continue;
                if (member.UnderFire && Sighting.Recent(member.At,-1,tick) ||
                    member.Direct is Sighting seen && desk.IsContact(seen,tick) &&
                    seen.CloseTo(member.Position)) return true;
            }
            return false;
        }

        bool AtHome(Vector2 point) => (point-home).sqrMagnitude<=60*60;

        // The first section holds an outpost, bunker or gun pit near the FOB,
        // falling back to the trench line in front of it.
        void Defend(Group g, int tick,CommandPost reports)
        {
            Structure best=null;
            for (int i=0;i<buildings.Count;i++)
            {
                var b=buildings[i];
                if (b.BuiltBy!=own.Side || b.Collapsed || Blocked(g,b) || Hostile(b,reports,tick)) continue;
                if (!b.CrewWork || b.Service?.Lost==true) continue;
                if (!AtHome(b.Center)) continue;
                if (best==null || Mathf.Min(b.Capacity,g.Present)>Mathf.Min(best.Capacity,g.Present)) best=b;
            }
            if (best!=null)
            {
                Task(g,new Direction(g.Id,best.Door,NamedTask("Man ",best.Name),best.Id),tick,600);
                return;
            }
            Task(g,new Direction(g.Id,home+ahead*33,"Hold the line"),tick,600);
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
            (g.TrenchPosts!=null || g.EnRoute && g.Order==Intent.Move &&
                (g.Purpose==MovePurpose.Direct ||
                 g.Purpose==MovePurpose.Other && g.Acknowledged>0 && !ReportedTask(g,out _)));

        // A handover can replace a dispatch in the same tick. A refusal can
        // acknowledge the new number while leaving the old order in effect.
        bool ReportedTask(Group g,out (int tick,int serial,int building,Vector2 point,bool response,int? regroup,int town,int block,bool waiting) last) =>
            lastTask.TryGetValue(g.Id,out last) && !g.Pending && g.Reply!=OrderReply.Refused &&
            last.serial==g.Acknowledged && last.tick==g.OrderedAt;

        Vector2? FailedMove(Group g)
        {
            if (g.Order!=Intent.Move || g.Reply is not (OrderReply.Short or OrderReply.HeldUp or OrderReply.Unreachable) ||
                !ReportedTask(g,out var last)) return null;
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

        bool CanTask(Group g,int tick,int patience,bool urgent) =>
            g.AllowsDispatch && (!lastTask.TryGetValue(g.Id,out var last) || tick-last.tick>=Mathf.Max(urgent?100:200,patience) ||
                last.waiting && ReportedTask(g,out _));

        static bool SameGoal(Vector2 a,Vector2 b) => (a-b).sqrMagnitude<40;

        static bool AtOrHeadingTo(Group g,Vector2 point) => g.EnRoute
            ? SameGoal(g.Destination,point) : (g.Position-point).sqrMagnitude<12;

        bool Task(Group g, Direction d, int tick, int patience, bool urgent=false,bool response=false)
        {
            if (!CanTask(g,tick,patience,urgent) || d.Building>=0 &&
                (g.Garrison==d.Building || g.EnRoute && g.Target==d.Building)) return false;
            bool waiting=false;
            if (towns.Count==0 && g.Stats.Human && FireReported())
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
            if (d.Building<0 && AtOrHeadingTo(g,d.Point)) return false;
            QueueTask(g,d,tick,response,waiting:waiting);
            return true;
        }

        void QueueTask(Group g,Direction d,int tick,bool response=false,int? regroup=null,int town=-1,int block=-1,bool waiting=false)
        {
            if (d.Building>=0) Claim(g,d.Building);
            Orders.Add(d);
            lastTask[g.Id]=(tick,g.Issued+1,d.Building,d.Point,response,regroup,town,block,waiting);
        }

        // The nearest standing building to a post that no other section has taken
        // and no report places hostile people inside.
        Structure Strongpoint(Group g, Vector2 post, CommandPost reports, int tick)
        {
            Structure best = null;
            float nearest = 46*46;
            for (int i=0;i<buildings.Count;i++)
            {
                var b=buildings[i];
                if (b.BuiltBy!=0 && b.BuiltBy!=own.Side || b.Collapsed || !Structure.Enterable(b.Model) || Blocked(g,b)) continue;
                float d = (b.Center-post).sqrMagnitude;
                if (d >= nearest || secured==0 && (!AtHome(b.Door) || !AtHome(b.Center)) ||
                    Hostile(b,reports,tick) || ArmourCovers(b.Door)) continue;
                nearest = d;
                best = b;
            }
            return best;
        }

        // Whether a recent report places hostile people inside a building,
        // worked out once per building per decision: every section's choice
        // asks it of every building, and a fight brings a hundred reports.
        int[] hostileAt = System.Array.Empty<int>();
        int decision;
        bool[] hostile = System.Array.Empty<bool>();

        bool Hostile(Structure b, CommandPost reports, int tick)
        {
            if (b.Id >= hostileAt.Length)
            {
                System.Array.Resize(ref hostileAt,Mathf.Max(b.Id+1,hostileAt.Length*2));
                System.Array.Resize(ref hostile,hostileAt.Length);
            }
            if (hostileAt[b.Id] == decision) return hostile[b.Id];
            bool inside = false;
            foreach (var report in (towns.Count==0 ? reports.Contacts : reportedContacts).Values)
                if (tick-report.At is >=0 and <450 && b.Contains(report.Position,.5f)) { inside = true; break; }
            hostileAt[b.Id] = decision;
            hostile[b.Id] = inside;
            return inside;
        }
    }
}
