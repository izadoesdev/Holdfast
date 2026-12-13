using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Directive { Move, Garrison, Build, Line, Recruit, ExpandFleet }

    public readonly struct Direction
    {
        public readonly Directive Kind;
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

        Direction(Directive kind, Works type, Role role, Vector2 point, float yaw, List<Vector2> path, string reason)
        {
            Kind = kind;
            Group = -1;
            Building = -1;
            Point = point;
            Reason = reason;
            Type = type;
            Role = role;
            Yaw = yaw;
            Path = path;
        }

        public static Direction Build(Works type, Vector2 near, float yaw) =>
            new Direction(Directive.Build,type,default,near,yaw,null,"Build "+Blueprint.Of(type).Name.ToLowerInvariant());
        public static Direction Line(Works type, List<Vector2> path) =>
            new Direction(Directive.Line,type,default,path[0],0,path,"Lay "+Blueprint.Of(type).Name.ToLowerInvariant());
        public static Direction Recruit(Role role) => new Direction(Directive.Recruit,default,role,default,0,null,"Recruit");
        public static Direction Fleet() => new Direction(Directive.ExpandFleet,default,Role.Hauler,default,0,null,"Expand convoy");
    }

    // The resident force's commander. It plans from its own command post, its own
    // stock, buildings and works, the public map, and the company buildings its
    // people have seen. It never reads the company's units or plans.
    public sealed class Commander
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

        static readonly Step[] program =
        {
            new Step(Works.Barracks,17,9,0),
            new Step(Works.Trench,36,0,1.1f,0,18),
            new Step(Works.MGNest,33,-4,1.6f),
            new Step(Works.MotorPool,3,-17,2.5f),
            new Step(Works.Clinic,-4,13,7,90),
            new Step(Works.ForwardBase,0,0,9),
            new Step(Works.Bunker,35,10,12),
        };

        readonly Force own;
        readonly IReadOnlyList<Structure> buildings;
        // Public terrain only: heights, buildings, hedges and what blocks the way.
        readonly Battlefield map;
        readonly Vector2 home, ahead, side;
        readonly float facing;
        readonly Dictionary<int,int> lastTask = new Dictionary<int,int>();
        readonly HashSet<int> claimed = new HashSet<int>();
        readonly HashSet<int> assault = new HashSet<int>();
        readonly Dictionary<int,int> recovering=new();
        readonly HashSet<int> assignedPatients=new();
        readonly List<Group> available = new List<Group>(), scouts = new List<Group>(), armour = new List<Group>();
        // Where its own sections were last hurt (a kill zone to keep out of),
        // and how many wounded each section reported before.
        readonly List<(Vector2 at, int tick)> scars = new List<(Vector2,int)>();
        readonly Dictionary<int,int> hurt = new Dictionary<int,int>();
        // Each attacking section's approach: where it forms up, and where it was sent.
        readonly Dictionary<int,Vector2> axis = new Dictionary<int,Vector2>(), sent = new Dictionary<int,Vector2>();
        readonly List<Vector2> approaches = new List<Vector2>(2), patrol = new List<Vector2>();
        int step, attempts, launched = -1, attacking = -1, regroupUntil, leg;
        // Each committed group's strength when the leg began. A group gone back
        // to top up its rounds leaves the tally; one gone with its wounded does not.
        readonly Dictionary<int,int> committed = new Dictionary<int,int>();
        bool rebuilding;
        int now, retryConstruction, failedBuilds;
        readonly int[] purchaseAfter=new int[Profile.Roster.Length];
        readonly int[] roster=new int[Profile.Roster.Length];
        static readonly Role[] vehicleMix={Role.Tank,Role.Warden,Role.IFV,Role.AFV};
        static readonly Works[] rebuildOrder={Works.Barracks,Works.ForwardBase,Works.MotorPool,Works.Clinic};
        readonly System.Comparison<Group> compareGroups;
        int escort=-1;
        const int MemberLimit=24;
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
        Works PostType => secured==1 ? Works.Bunker : Works.Watchtower;
        Vector2? diversion;
        int resumeAt, nextDiversion;
        readonly HashSet<int> visitedStructures=new();
        int visiting=-1;
        // Fire and movement with two groups against an enemy objective, or an
        // enemy met on the way (`mark`): one goes to ground where it can see the
        // mark and fires on it (`support`); the other swings round to a flank,
        // wide first, then close, out of the mark's sight where the ground allows
        // (`flank`); then both go in, the flank first. `phase` counts those steps;
        // -1 groups without a pair.
        int support=-1, flank=-1, phase, phaseAt, swung;
        // The pair was formed against an enemy met on the way, and ends with that fight.
        bool diverted;
        Vector2 mark, firePost, flankWay, flankPost;
        // Points on the outside of the mark that a flank group starting near it
        // walks through on its way round, so the route can't cut across.
        readonly List<Vector2> swing=new List<Vector2>(4);
        // Where each of the pair was last sent.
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
        const float FireReach=62, WideReach=58, CloseReach=24;

        bool Cooling(int key)
        {
            foreach (var failure in failures)
                if (failure.key==key && now<failure.retry) return true;
            return false;
        }

        void Finish(bool failed)
        {
            if (failed && checkpoint) ++stopRetries;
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
            axis.Clear();
            sent.Clear();
            launched=attacking=-1;
            regroupUntil=now+(failed?900:200);
        }

        // Compare costs in equivalent metres, only between commitments. Reports
        // fade over 30 seconds; sum integer ticks so arrival order cannot sway ties.
        float LocalPressure(CommandPost reports,Vector2 point)
        {
            int weight=0;
            foreach (var c in reports.Contacts.Values)
            {
                int age=now-c.At;
                if (age<0 || age>=600 || (c.Position-point).sqrMagnitude>=30*30 ||
                    Profile.Roster[(int)c.Shape].Travel==Travel.Air) continue;
                weight+=600-age;
                if (weight>=2400) return 64;
            }
            return weight*(16f/600);
        }

        bool Choose(CommandPost reports)
        {
            float best=float.PositiveInfinity;
            objectiveKey=0;
            bool known=reports.KnownBases.Count>0;
            bool needsStop=false;
            // When stock cannot cover a post, favour shorter trips from the yard.
            float shortage=1-Mathf.Clamp01(own.Supplies/Blueprint.Of(PostType).Cost);
            void Consider(int key,Vector2 point,float priority)
            {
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
                Consider(-1-i,site.Position,site.Type==Works.ForwardBase?-500:0);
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
            // A distant report offers only the next stop, never the final site.
            // Prefer a direct local visit unless it entails a costly detour.
            if (needsStop) Consider(0,stops[secured],60+Mathf.Min(3,stopRetries)*12);
            checkpoint=needsStop && objectiveKey==0;
            if (checkpoint || objectiveKey!=0) return true;
            if (known) return false;
            objective=patrol[nextVisit];
            nextVisit=(nextVisit+1)%patrol.Count;
            return true;
        }
        public void PurchaseResult(Role role,string error,int tick)
        {
            if (error!=null) purchaseAfter[(int)role]=tick+300;
        }
        Vector2 objective, forward;
        public readonly List<Direction> Orders = new List<Direction>();
        // The approaches chosen for the current attack, for checks and the debrief.
        public IReadOnlyList<Vector2> Approaches => approaches;
        public int Attacks { get; private set; }

        public Commander(Force own, Vector2[] posts, IReadOnlyList<Structure> buildings = null, Battlefield map = null)
        {
            this.own = own;
            compareGroups=CompareGroups;
            this.buildings = buildings ?? System.Array.Empty<Structure>();
            // Plan against the starting terrain, never an unreported enemy
            // blueprint or hidden obstacle. Actual movement still uses the field.
            this.map = map==null ? null : new Battlefield(map.Layout);
            home = own.Yard;
            ahead = (new Vector2(Battlefield.Width,Battlefield.Height)*.5f-home).normalized;
            side = Vector2.Perpendicular(ahead);
            // Buildings face the company: their front (-z) looks along `ahead`.
            facing = Mathf.Atan2(-ahead.x,-ahead.y)*Mathf.Rad2Deg;
            // A scout's round: the relays, then the ground either side of the
            // company's main FOB where it would put a forward base, then back
            // through the middle of the district.
            foreach (var post in posts) patrol.Add(post);
            var company = Battlefield.Mirror(home);
            for (int i=0;i<stops.Length;++i)
            {
                var point=Vector2.Lerp(home,company,.29f+i*.22f);
                if (i==1 && posts.Length>1 && (posts[1]-point).sqrMagnitude<24*24) point=posts[1];
                if (this.map!=null && this.map.Routes.NearestReachable(home,point,Travel.Foot,out var open,12)) point=open;
                stops[i]=point;
            }
            forward=stops[1]-ahead*15;
            patrol.Add(company+(home-company).normalized*70+side*45);
            patrol.Add(company+(home-company).normalized*70-side*45);
            patrol.Add((home+company)*.5f);
        }

        // Feedback from its own staff: the last placement went through, found no
        // room (three times and it moves on), or waits for the next truck.
        public void Placed(bool success, bool shortOfStock = false)
        {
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

        public void Think(CommandPost reports, int tick, bool planEconomy=true)
        {
            now=tick;
            Orders.Clear();
            claimed.Clear();
            rebuilding=placingPost=false;
            if (planEconomy) System.Array.Clear(roster,0,roster.Length);
            int casualties=0,shortages=0;
            foreach (var g in reports.Units)
            {
                if (g.Garrison>=0) claimed.Add(g.Garrison);
                if (g.ReportedAt>=0)
                {
                    int losses=g.Wounded+g.Dead;
                    hurt.TryGetValue(g.Id,out int before);
                    if (losses>before) scars.Add((g.Position,tick));
                    hurt[g.Id]=losses;
                }
                if (!planEconomy || g.Party>=0 || g.Safe) continue;
                if (g.ReportedAt<0 || g.Dead<g.People.Length) ++roster[(int)g.Role];
                if (!RecentTeam(g)) continue;
                foreach (var p in g.People)
                    if (p.Condition is Condition.Injured or Condition.Unable || (p.Condition==Condition.Dead && !p.Recovered)) ++casualties;
                if (g.Ready && StockLow(g)) ++shortages;
            }
            // Reports append in tick order. Keep the newest 24 within three minutes.
            int drop=Mathf.Max(0,scars.Count-24);
            while (drop<scars.Count && tick-scars[drop].tick>3600) ++drop;
            if (drop>0) scars.RemoveRange(0,drop);

            Sighting? threat=null;
            int sawAir=0,sawArmor=0;
            foreach (var c in reports.Contacts.Values)
            {
                int age=tick-c.At;
                if (age>600) continue;
                if (Profile.Roster[(int)c.Shape].Travel==Travel.Air) { ++sawAir; continue; }
                if (Profile.Armored(c.Shape)) ++sawArmor;
                if (age>=300 || threat is Sighting t && (c.At<t.At || c.At==t.At && c.Key>=t.Key)) continue;
                foreach (var site in own.Sites)
                {
                    float reach=site.Type==Works.ForwardBase?70:40;
                    if (site.Lost || (c.Position-site.Position).sqrMagnitude>=reach*reach) continue;
                    threat=c;
                    break;
                }
            }
            if (planEconomy) Economy(tick,casualties,shortages,sawAir,sawArmor);
            Army(reports,tick,threat);
        }

        bool RecentTeam(Group g) => g.Stats.Human && g.ReportedAt>=0 && now-g.ReportedAt<240;

        float Danger(Vector2 p)
        {
            float danger = 0;
            foreach (var scar in scars)
                if ((scar.at-p).sqrMagnitude < 18*18) danger += 1;
            return danger;
        }

        bool Ready(Works type)
        {
            foreach (var s in own.Sites) if (s.Type == type && !s.Lost) return true;
            return false;
        }

        bool PostComplete()
        {
            foreach (var b in buildings)
                if (b.BuiltBy==own.Side && !b.Collapsed && b.Model==Blueprint.Of(PostType).Model &&
                    (b.Center-objective).sqrMagnitude<25*25) return true;
            return false;
        }

        void Economy(int tick,int casualties,int shortages,int sawAir,int sawArmor)
        {
            float minutes = tick*Skirmish.Step/60;
            bool expanding=false, motor=Ready(Works.MotorPool);
            foreach (var job in own.Queue)
                if (job.Fleet) expanding=true; else ++roster[(int)job.Role];
            int line=roster[(int)Role.Line], guard=roster[(int)Role.Guard], crews=roster[(int)Role.Engineer];
            int medic=roster[(int)Role.Medic], airTeams=roster[(int)Role.AirGuard], atTeams=roster[(int)Role.AntiArmor];
            bool full=own.Count+own.Reserved>=own.Slots;
            // Save across deliveries. Unlock one of each model, including jobs
            // already paid for, instead of filling every spare slot with Line.
            Role? vehicle=null;
            if (!full && line>=2 && crews>0 && guard>0 && own.ProductionSite(Works.MotorPool,out int depth)!=null && depth<Production.QueueLimit)
            {
                int unlocked=Mathf.Clamp(1+Mathf.FloorToInt((minutes-5)/2),1,vehicleMix.Length);
                for (int i=0;i<unlocked;++i)
                {
                    var role=vehicleMix[i];
                    if (roster[(int)role]!=0 || tick<purchaseAfter[(int)role] || own.Personnel<Profile.Roster[(int)role].Personnel) continue;
                    vehicle=role;
                    break;
                }
            }
            bool saveForUnit=vehicle.HasValue || (!full && line>=2 && guard==0 && motor &&
                own.ProductionSite(Works.Barracks,out int backlog)!=null && backlog<Production.QueueLimit &&
                own.Personnel>=Profile.Roster[(int)Role.Guard].Personnel && tick>=purchaseAfter[(int)Role.Guard]);
            bool needsPost=checkpoint && arrived>=0 && !PostComplete();
            if (needsPost)
                foreach (var w in own.Works)
                    if (w.Type==PostType && (w.Start-objective).sqrMagnitude<25*25) { needsPost=false; break; }
            bool room=own.Works.Count<2, retry=tick>=retryConstruction && room;
            if (needsPost && tick>=buildRetry && room && own.Supplies>=Blueprint.Of(PostType).Cost)
            {
                placingPost=true;
                Orders.Add(Direction.Build(PostType,objective+side*7,facing));
            }
            else if (retry && full && motor && own.Works.Count==0 && own.Slots<16 && own.Supplies>=Blueprint.Of(Works.Barracks).Cost &&
                own.Personnel>=Blueprint.Of(Works.Barracks).Staff && Ready(Works.Barracks) && minutes>4)
            {
                rebuilding=true;
                Orders.Add(Direction.Build(Works.Barracks,own.Depot.Position+side*20,facing));
            }
            else if (retry && casualties>=3 && own.Works.Count==0 && !Ready(Works.Clinic) && own.Supplies>=Blueprint.Of(Works.Clinic).Cost &&
                own.Personnel>=Blueprint.Of(Works.Clinic).Staff)
            {
                rebuilding=true;
                Orders.Add(Direction.Build(Works.Clinic,home+side*16,facing));
            }
            else if (retry && Rebuild()) { }
            // One new job at a time, so the crews aren't spread thin.
            else if (!needsPost && !saveForUnit && step < program.Length && room)
            {
                var next = program[step];
                var plan = Blueprint.Of(next.Type);
                float price = plan.Line ? plan.Cost*next.Span*1.3f : plan.Cost;
                if (next.Type==Works.Clinic && Ready(Works.Clinic)) ++step;
                else if ((next.Type!=Works.ForwardBase || secured>=2) && minutes >= next.Minutes && own.Supplies >= Mathf.Max(next.Supplies,price) && own.Personnel >= plan.Staff)
                {
                    var anchor = next.Type == Works.ForwardBase ? forward : home;
                    var at = anchor+ahead*next.Ahead+side*next.Side;
                    if (plan.Line)
                        Orders.Add(Direction.Line(next.Type,new List<Vector2>{ at-side*next.Span*.5f, at+side*next.Span*.5f }));
                    else Orders.Add(Direction.Build(next.Type,at,facing));
                }
            }
            // Reserve staff and supplies for this tick's build first. Compare
            // affordable offers only, counting queued as well as active units.
            int cash=(int)own.Supplies, staff=own.Personnel;
            foreach (var order in Orders)
            {
                var plan=Blueprint.Of(order.Type);
                cash-=plan.Line ? plan.Cost*Mathf.CeilToInt(Vector2.Distance(order.Path[0],order.Path[1])*1.3f) : plan.Cost;
                staff-=plan.Staff;
            }
            if (needsPost && !placingPost) cash-=Blueprint.Of(PostType).Cost;
            else if (!saveForUnit && room && line>=2 && crews>0 && Orders.Count==0 && step<program.Length &&
                (program[step].Type!=Works.ForwardBase || secured>=2) && minutes>=program[step].Minutes)
            {
                var next=program[step];
                var plan=Blueprint.Of(next.Type);
                int reserve=plan.Line ? Mathf.CeilToInt(plan.Cost*next.Span*1.3f) : plan.Cost;
                cash-=Mathf.Max(reserve,Mathf.CeilToInt(next.Supplies));
                staff-=plan.Staff;
            }
            if (motor && !saveForUnit && !expanding && tick>=purchaseAfter[(int)Role.Hauler] && !own.Sites[0].Lost && own.Inbound.Fleet<4 &&
                minutes>=5*own.Inbound.Fleet && staff>=6 && cash>=Skirmish.TruckPrice(own)+110)
            {
                Orders.Add(Direction.Fleet());
                return;
            }
            if (full) return;
            Role? recruit = null;
            int best=0;
            void Offer(Role role,int score)
            {
                if (score<=best || purchaseAfter[(int)role]>tick) return;
                var p=Profile.Roster[(int)role];
                if (p.Cost>cash || p.Personnel>staff || own.ProductionSite(Blueprint.Trains(role),out int waiting)==null) return;
                if (waiting>=Production.QueueLimit || score-5*waiting<=best) return;
                best=score-5*waiting;
                recruit=role;
            }
            if (crews==0) Offer(Role.Engineer,150);
            if (casualties>=2 && medic<1) Offer(Role.Medic,135);
            if (airTeams<Mathf.Min(2,(sawAir+1)/2)) Offer(Role.AirGuard,126-18*airTeams);
            if (atTeams<Mathf.Min(2,(sawArmor+1)/2)) Offer(Role.AntiArmor,125-18*atTeams);
            if (vehicle.HasValue)
            {
                Offer(vehicle.Value,119);
                if (!recruit.HasValue && !own.Sites[0].Lost) return;
            }
            if (line<2) Offer(Role.Line,112);
            else if (guard==0) Offer(Role.Guard,110);
            if (saveForUnit && !recruit.HasValue) return;
            if (roster[(int)Role.Scout]==0 && minutes>3) Offer(Role.Scout,104);
            if (shortages>0 && roster[(int)Role.Hauler]==0) Offer(Role.Hauler,100);
            if (guard==1 && minutes>=8) Offer(Role.Guard,78);
            if (line>=2 && medic==0 && (casualties>0 || roster[(int)Role.Tank]>0)) Offer(Role.Medic,68+Mathf.Min(30,casualties*4));
            if (crews<2 && minutes>5) Offer(Role.Engineer,46);
            if (recruit.HasValue) Orders.Add(Direction.Recruit(recruit.Value));
        }

        static bool StockLow(Group group)
        {
            if (!group.Stats.Human || group.People==null) return false;
            int available=0,standing=0;
            foreach (var p in group.People)
            {
                if (p.Condition is Condition.Unable or Condition.Dead) continue;
                available+=p.Ammo;
                ++standing;
            }
            return standing>0 && available+group.People[0].Reserve<standing*12;
        }

        static int Strength(Group g)
        {
            int points=0;
            foreach (var p in g.People)
                points+=p.Condition switch { Condition.Fit=>2,Condition.Injured or Condition.Exhausted=>1,_=>0 };
            return points;
        }

        Vector2 RecoveryPoint(Group g,bool stock)
        {
            var chosen=own.Depot;
            float nearest=float.MaxValue;
            foreach (var site in own.Sites)
            {
                if (site.Lost || site.Capture>0) continue;
                if (g.Dead>0 && site.Type==Works.ForwardBase) { chosen=site; break; }
                bool clinic=site.Type==Works.Clinic;
                if (site.Type!=Works.ForwardBase && !clinic || stock && (clinic || site.Ammo==0)) continue;
                float score=(site.Position-g.Position).sqrMagnitude*(clinic?.6f:1);
                if (score<nearest) { nearest=score; chosen=site; }
            }
            var direction=(g.Position-chosen.Position).normalized;
            if (direction==Vector2.zero) direction=ahead;
            return chosen.Position+direction*(chosen.Plan.Radius+3);
        }

        bool Rebuild()
        {
            foreach (var type in rebuildOrder)
            {
                bool lost = false, standing = false;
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
                // Nearer home than before, on the far side of the base.
                var at = type == Works.ForwardBase ? Vector2.Lerp(home,forward,.6f) : home-ahead*10+side*(type == Works.Barracks ? 14 : -14);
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
            map.Routes.Nearest(home,Travel.Foot,out var start,8);
            float best = float.MinValue, second = float.MinValue;
            Vector2 first = default, other = default;
            float firstAngle = 0;
            var scores = new List<(float angle, float score, Vector2 at)>();
            for (float angle = -80; angle <= 80; angle += 20)
            {
                float r = angle*Mathf.Deg2Rad;
                var dir = back*Mathf.Cos(r)+Vector2.Perpendicular(back)*Mathf.Sin(r);
                if (!map.Routes.Nearest(target+dir*40,Travel.Foot,out var at,6) || !map.Routes.Reachable(at,start,Travel.Foot)) continue;
                float cover = 0;
                for (int k = 1; k <= 8; ++k)
                {
                    var q = Vector2.Lerp(target+dir*8,at,k/8f);
                    if (!map.ClearView(target,1.6f,q,1.4f)) cover += 1;
                    if (map.Sheltered(q)) cover += .5f;
                }
                float score = cover*10-Mathf.Abs(angle)*.06f-Danger(at)*25-Danger(Vector2.Lerp(target,at,.5f))*25;
                scores.Add((angle,score,at));
            }
            foreach (var c in scores) if (c.score > best) { best = c.score; first = c.at; firstAngle = c.angle; }
            foreach (var c in scores)
                if (Mathf.Abs(c.angle-firstAngle) >= 50 && c.score > second) { second = c.score; other = c.at; }
            approaches.Add(scores.Count > 0 ? first : target+back*40);
            if (second > float.MinValue && second > best-40) approaches.Add(other);
        }

        static Vector2 Turn(Vector2 v,float degrees)
        {
            float r=degrees*Mathf.Deg2Rad;
            return v*Mathf.Cos(r)+Vector2.Perpendicular(v)*Mathf.Sin(r);
        }

        // Open ground for people on foot near a point, reachable from `start`.
        bool Ground(Vector2 point,Vector2 start,out Vector2 at) =>
            map.Routes.Nearest(Battlefield.Clamp(point),Travel.Foot,out at,6) && map.Routes.Reachable(at,start,Travel.Foot);

        // The fire position: in sight of the target's near edge and within a
        // rifle's reach of it, on the side we come from (`from`), by cover and
        // clear of recent kill zones and reported enemies; or, for a fight met on
        // the way, where the nearer group already is (`hold`). Then the flank,
        // 75 to 110 degrees round from it: the pair of wide and close points whose
        // way in is most hidden from the target. Planned on the starting
        // terrain, like every route.
        bool PlanFlank(CommandPost reports,Vector2 target,Vector2 from,Vector2? hold=null)
        {
            if (map==null) return false;
            map.Routes.Nearest(from,Travel.Foot,out var start,8);
            var back=(from-target).sqrMagnitude>1 ? (from-target).normalized : -ahead;
            float best=float.MinValue;
            if (hold.HasValue && map.Routes.Nearest(hold.Value,Travel.Foot,out var here,4)) { firePost=here; best=0; }
            else
                for (float angle=-60;angle<=60;angle+=15)
                for (float reach=FireReach;reach>=FireReach-14;reach-=14)
                {
                    if (!Ground(target+Turn(back,angle)*reach,start,out var at)) continue;
                    if (!map.ClearView(at,1.5f,target+(at-target).normalized*7,1.2f)) continue;
                    float score=(map.AtEdge(at) ? 12 : 0)-Danger(at)*25-Recent(reports,at,now)*20-Mathf.Abs(angle)*.08f;
                    if (score>best) { best=score; firePost=at; }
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
                float hidden=0;
                for (int k=1;k<=8;++k)
                {
                    var q=Vector2.Lerp(close,wide,k/8f);
                    if (!map.ClearView(target+dir*6,1.6f,q,1.4f)) hidden+=1;
                    if (map.Sheltered(q)) hidden+=.5f;
                }
                float score=hidden*10-(Danger(wide)+Danger(close))*25-
                    (Recent(reports,wide,now)+Recent(reports,close,now))*15-Mathf.Abs(angle-90)*.12f;
                if (score>best) { best=score; flankWay=wide; flankPost=close; }
            }
            if (best==float.MinValue) return false;
            mark=target;
            return true;
        }

        // Where a group goes in on the mark: from its own side of it.
        Vector2 Breach(Group g,Vector2 from)
        {
            var approach=(from-mark).normalized;
            return mark+approach*5+Vector2.Perpendicular(approach)*((g.Id%3)-1)*4;
        }

        // The pair's next step, from what they last reported: the flank group
        // moves on once it reaches each point (or has been held up too long),
        // the fire group holds until the flank is close, then follows it in.
        void Maneuver(CommandPost reports,int tick)
        {
            var holder=reports.Units[support];
            var mover=reports.Units[flank];
            while (phase==0 && swung<swing.Count && (mover.Position-swing[swung]).sqrMagnitude<14*14) ++swung;
            if (phase==0 && ((mover.Position-flankWay).sqrMagnitude<15*15 || tick-phaseAt>1600) ||
                phase==1 && ((mover.Position-flankPost).sqrMagnitude<10*10 || tick-phaseAt>1000))
            {
                ++phase;
                phaseAt=tick;
                progressAt=tick;
                bestDistance=float.PositiveInfinity;
            }
            // A fire group trading shots short of its post stays where it is,
            // if its rifles reach the mark from there.
            if (phase==0 && holder.Contact && (holder.Position-mark).sqrMagnitude<(FireReach+8)*(FireReach+8) &&
                (holder.Position-firePost).sqrMagnitude>8*8)
                firePost=holder.Position;
            bool closing=phase==2 && tick-phaseAt>=300;
            goals[support]=closing ? Breach(holder,firePost) : firePost;
            goals[flank]=phase==0 ? swung<swing.Count ? swing[swung] : flankWay : phase==1 ? flankPost : Breach(mover,flankPost);
            foreach (var g in available)
            {
                if (g.Id==flank) Task(g,new Direction(g.Id,goals[flank],phase==2 ? "Attack" : "Flank"),tick,0,true);
                // Settled near its post, the fire group is left to find its own cover.
                else if (g.Id==support && (closing || g.EnRoute || (g.Position-firePost).sqrMagnitude>=15*15))
                    Task(g,new Direction(g.Id,goals[support],closing ? "Attack" : "Support by fire"),tick,0,true);
            }
            Escort(reports,tick);
        }

        // The machine gunners, else the group nearer the fire position, hold and fire.
        void Pair(CommandPost reports)
        {
            Group a=null, b=null;
            foreach (var g in reports.Units)
                if (assault.Contains(g.Id)) { if (a==null) a=g; else b=g; }
            bool aHolds=a.Role==Role.Guard || b.Role!=Role.Guard &&
                (a.Position-firePost).sqrMagnitude<=(b.Position-firePost).sqrMagnitude;
            support=aHolds ? a.Id : b.Id;
            flank=aHolds ? b.Id : a.Id;
            phase=0;
            phaseAt=now;
            goals.Clear();
            Swing((aHolds ? b : a).Position);
        }

        // From a start near the mark round to the wide point, in steps of at
        // most 35 degrees on the outside. A start far off needs none.
        void Swing(Vector2 start)
        {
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
                if (map.Routes.Nearest(Battlefield.Clamp(point),Travel.Foot,out var open,8)) swing.Add(open);
            }
        }

        static int Recent(CommandPost reports,Vector2 center,int tick)
        {
            int n=0;
            foreach (var contact in reports.Contacts.Values)
                if (tick-contact.At<300 && (contact.Position-center).sqrMagnitude<30*30) ++n;
            return n;
        }

        // Pin a nearby report for a short visit. Do not chase every position
        // update, or repeatedly visit an empty building on the same route.
        bool VisitLocal(CommandPost reports)
        {
            if (diversion.HasValue && now>=resumeAt)
            {
                if (visiting>=0) visitedStructures.Add(visiting);
                diversion=null;
                if (diverted) support=flank=-1;
                diverted=false;
                nextDiversion=now+400;
                progressAt=now;
                bestDistance=float.PositiveInfinity;
            }
            if (!diversion.HasValue && now>=nextDiversion)
            {
                // A pair takes on what it meets within rifle range by fire and
                // flank; a group alone only closes on what is near. Neither
                // turns aside for the company's main FOB and whoever is at it:
                // that is an attack of its own, planned as one.
                float reach=assault.Count==2 && map!=null ? 60 : 42, nearest=reach*reach;
                bool main=reports.KnownBases.TryGetValue(0,out var headquarters);
                foreach (var g in reports.Units)
                {
                    if (!assault.Contains(g.Id)) continue;
                    void Consider(Vector2 point,int building)
                    {
                        float d=(point-g.Position).sqrMagnitude;
                        if (d>=nearest || (point-objective).sqrMagnitude<14*14 ||
                            main && (point-headquarters).sqrMagnitude<30*30 ||
                            Vector2.Dot(point-g.Position,(objective-g.Position).normalized)<-10) return;
                        nearest=d;
                        visiting=building;
                        diversion=point;
                    }
                    foreach (var c in reports.Contacts.Values)
                        if (now-c.At<300 && Profile.Roster[(int)c.Shape].Travel!=Travel.Air)
                            Consider(c.Position,-1);
                    foreach (var site in reports.KnownBases)
                        if (site.Key!=0 && !Cooling(site.Key+1)) Consider(site.Value,-1);
                    foreach (var b in buildings)
                    {
                        if (b.Collapsed || visitedStructures.Contains(b.Id) ||
                            (b.BuiltBy!=-own.Side && !(b.Service!=null && b.Service.Side==-own.Side && b.Service.Seen && !b.Service.Lost))) continue;
                        if ((g.Position-b.Center).sqrMagnitude<reach*reach &&
                            (map==null || map.ClearView(g.Position,g.Stats.Eye,b.Center,3.5f,null,b)))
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
                    if (assault.Count==2 && PlanFlank(reports,diversion.Value,centre,near.Position))
                    {
                        Pair(reports);
                        diverted=true;
                        resumeAt=now+3000;
                    }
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
            // A new leg starts clean: no pair, and no fight met on the last one.
            support=flank=-1;
            diversion=null;
            diverted=false;
            // An enemy base or a site of ours to retake, with two groups: fire and flank.
            if (!checkpoint && objectiveKey!=0 && assault.Count==2 && PlanFlank(reports,objective,home))
            {
                Pair(reports);
                approaches.Clear();
                approaches.Add(firePost);
                approaches.Add(flankWay);
            }
            else if (!checkpoint) Plan(objective);
            else
            {
                approaches.Clear();
                // A failed stop keeps its place in the sequence but retries
                // from a different pair of reachable map cells.
                float shift=stopRetries==0 ? 0 : stopRetries%2==1 ? 14 : -14;
                for (int i=0;i<2;++i)
                {
                    var at=Vector2.Lerp(Frontier,objective,.55f)+side*(shift+(i==0?-5:5));
                    if (map!=null && map.Routes.NearestReachable(Frontier,at,Travel.Foot,out var open,12)) at=open;
                    approaches.Add(at);
                }
            }
            axis.Clear();
            sent.Clear();
            committed.Clear();
            foreach (var g in reports.Units)
            {
                if (!assault.Contains(g.Id)) continue;
                committed[g.Id]=Strength(g);
                if (flank>=0)
                {
                    axis[g.Id]=g.Id==support ? firePost : flankWay;
                    continue;
                }
                var stage=approaches[axis.Count%approaches.Count];
                if (approaches.Count==1 && axis.Count>0)
                    stage+=Vector2.Perpendicular((stage-objective).normalized)*10;
                axis[g.Id]=stage;
                Task(g,new Direction(g.Id,stage,"Form up"),now,0);
            }
            launched=progressAt=now;
            bestDistance=float.PositiveInfinity;
            arrived=attacking=-1;
            ++Attacks;
            if (flank>=0) Maneuver(reports,now);
            else Escort(reports,now);
        }

        // Rested groups first, then reported strength, with stable IDs for ties.
        int CompareGroups(Group a,Group b)
        {
            int recent=lastCommitment.Contains(a.Id).CompareTo(lastCommitment.Contains(b.Id));
            if (recent!=0) return recent;
            int score=Strength(b).CompareTo(Strength(a));
            return score!=0?score:a.Id.CompareTo(b.Id);
        }

        void Army(CommandPost reports,int tick,Sighting? threat)
        {
            if (launched>=0 && (objectiveKey>0 && !reports.KnownBases.ContainsKey(objectiveKey-1) ||
                objectiveKey<0 && !own.Sites[-objectiveKey-1].Lost ||
                objectiveKey==0 && !checkpoint && reports.KnownBases.Count>0)) Finish(false);

            available.Clear();
            scouts.Clear();
            armour.Clear();
            assignedPatients.Clear();
            Group defender = null, holder = null;
            int pendingDefenders=0, pendingMembers=0;
            foreach (var g in reports.Units)
            {
                if (g.Party>=0 || !g.Ready || g.Busy || g.ReportedAt<0 || tick-g.ReportedAt>=CommandPost.Expiry)
                {
                    assault.Remove(g.Id);
                    continue;
                }
                if (Profile.Armored(g.Role)) { armour.Add(g); continue; }
                if (g.Pending)
                {
                    if (g.Task=="Defend the base") { ++pendingDefenders; pendingMembers+=g.Present; }
                    continue;
                }
                if (g.Role is Role.Mole or Role.Engineer or Role.Kite or Role.Kestrel) continue;
                if (g.Role==Role.Hauler)
                {
                    if (g.People[0].Reserve<30)
                    {
                        Task(g,new Direction(g.Id,own.Depot.Position+ahead*11,"Collect stores"),tick,200);
                        continue;
                    }
                    Group need=null;
                    foreach (var unit in reports.Units)
                        if (unit.Ready && RecentTeam(unit) && StockLow(unit) && (need==null ||
                            (unit.Position-g.Position).sqrMagnitude<(need.Position-g.Position).sqrMagnitude)) need=unit;
                    if (need!=null) Task(g,new Direction(g.Id,need.Position,"Resupply "+need.Call),tick,200);
                    continue;
                }
                bool low=StockLow(g);
                if (g.Stats.Human && ((g.Wounded+g.Dead)*2 >= g.People.Length || low))
                {
                    assault.Remove(g.Id);
                    if ((g.Wounded+g.Dead)*2 < g.People.Length) committed.Remove(g.Id);
                    var at=RecoveryPoint(g,low);
                    bool returning=recovering.ContainsKey(g.Id);
                    recovering[g.Id]=tick+300;
                    Task(g,new Direction(g.Id,at,"Recover and resupply"),tick,returning?300:100);
                    continue;
                }
                if (recovering.TryGetValue(g.Id,out int until))
                {
                    if (tick<until || g.EnRoute && tick<until+900) continue;
                    recovering.Remove(g.Id);
                }
                if (g.Role == Role.Medic)
                {
                    Vector2? patient=null;
                    int assigned=-1;
                    float bestPatient=float.PositiveInfinity;
                    bool carrying=false;
                    foreach (var member in g.People) carrying|=member.Duty==Duty.Carrying;
                    if (carrying) continue;
                    foreach (var team in reports.Units)
                    {
                        if (!RecentTeam(team) || team.Id==g.Id || assignedPatients.Contains(team.Id)) continue;
                        foreach (var p in team.People)
                        {
                            if (p.Recovered || p.Duty==Duty.Evacuated || p.Building>=0 ||
                                p.Condition is Condition.Fit or Condition.Exhausted) continue;
                            float score=(p.Position-g.Position).sqrMagnitude+(p.Condition==Condition.Dead?200000:0);
                            if (score<bestPatient) { bestPatient=score; patient=p.Position; assigned=team.Id; }
                        }
                    }
                    if (patient.HasValue)
                    {
                        assignedPatients.Add(assigned);
                        Task(g,new Direction(g.Id,patient.Value,"Recover casualties"),tick,147);
                    }
                    continue;
                }
                if (!g.Stats.Human) continue;
                if (g.Role == Role.Scout && !threat.HasValue) { scouts.Add(g); continue; }
                if (defender == null && g.Role != Role.Scout && !assault.Contains(g.Id)) { defender = g; continue; }
                if (holder == null && !assault.Contains(g.Id)) { holder = g; continue; }
                available.Add(g);
            }

            // A building of its own being overrun counts as a threat even unseen.
            Site pressed = null;
            bool lost=false;
            foreach (var site in own.Sites)
            {
                if (site.Lost) lost=true;
                else if (site.Capture > 0 && (pressed == null || site.Type == Works.ForwardBase)) pressed = site;
            }
            Vector2? danger=pressed?.Position ?? threat?.Position;

            // A transient contact must not suspend the rest of the decision
            // cycle. Keep existing commitments unless a site is being lost.
            if (danger.HasValue)
            {
                var at=danger.Value;
                int quota=(pressed!=null || Recent(reports,at,tick)>4 ? 2 : 1)-pendingDefenders;
                int budget=MemberLimit-pendingMembers;
                void Assign(ref Group group)
                {
                    if (quota<=0 || group==null || group.Present>budget) return;
                    Task(group,new Direction(group.Id,at,"Defend the base"),tick,120,true);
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
                        if (g.Present<=budget && (!assault.Contains(g.Id) || pressed!=null) && (nearest==null ||
                            (g.Position-at).sqrMagnitude<(nearest.Position-at).sqrMagnitude)) nearest=g;
                    if (nearest==null) break;
                    assault.Remove(nearest.Id);
                    available.Remove(nearest);
                    Assign(ref nearest);
                }
                if (pressed!=null && assault.Count==0)
                {
                    if (launched>=0) Finish(false);
                    if (armour.Count>0)
                        Task(armour[0],new Direction(armour[0].Id,at,"Support the defence"),tick,200);
                    HoldVehicles(tick,armour.Count>0?armour[0].Id:-1);
                    return;
                }
            }

            if (launched>=0 && assault.Count==0) Finish(true);
            float minutes = tick*Skirmish.Step/60;
            bool canStart=assault.Count==0 && tick>=regroupUntil;
            bool readyPair=minutes>5 || lost;
            if (canStart && holder!=null && !danger.HasValue && readyPair)
            {
                if (minutes>12 && available.Count==0 && defender!=null && reports.KnownBases.Count>0)
                {
                    available.Add(defender);
                    defender=null;
                }
                if (available.Count==1)
                {
                    available.Add(holder);
                    holder=null;
                }
                else if (available.Count>=2 && holder.Role==Role.Line && !available.Exists(g=>g.Role==Role.Line))
                {
                    // Keep one of the smaller groups on the post instead.
                    var swap=available[0];
                    available[0]=holder;
                    holder=swap;
                }
            }
            if (defender != null) Defend(defender,tick,reports);
            if (holder != null)
            {
                var post = secured>0 ? Frontier : home+ahead*36;
                if (Strongpoint(holder,post,reports,tick) is Structure hold)
                    Task(holder,new Direction(holder.Id,hold.Door,"Hold "+hold.Name,hold.Id),tick,400);
                else Task(holder,new Direction(holder.Id,post,"Hold the crossroads"),tick,400);
            }
            foreach (var g in scouts) Scout(g,tick);

            if (canStart &&
                (available.Count>=3 || available.Count>=2 && readyPair) && Choose(reports))
            {
                int members=0;
                available.Sort(compareGroups);
                lastCommitment.Clear();
                // Prefer two different roles. Two full Line groups are the
                // fallback for a homogeneous roster, never four platoons.
                for (int pass=0;pass<2 && assault.Count<2;++pass)
                foreach (var g in available)
                {
                    if (assault.Count==2) break;
                    if (assault.Contains(g.Id) || members+g.Present>MemberLimit) continue;
                    if (pass==0 && assault.Count>0 && g.Role==available[0].Role) continue;
                    assault.Add(g.Id);
                    members+=g.Present;
                    lastCommitment.Add(g.Id);
                }
                StartLeg(reports);
                return;
            }
            if (assault.Count == 0)
            {
                HoldVehicles(tick,-1);
                return;
            }
            int left = 0, near = 0;
            float distance=0;
            foreach (var g in reports.Units)
            {
                if (!assault.Contains(g.Id)) continue;
                left += Strength(g);
                var stage=axis[g.Id];
                if ((g.Position-stage).sqrMagnitude < 22*22 ||
                    (g.Position-objective).sqrMagnitude<(stage-objective).sqrMagnitude) ++near;
                distance+=Vector2.Distance(g.Position,flank>=0 && goals.TryGetValue(g.Id,out var goal) ? goal :
                    attacking<0 ? stage : objective);
            }
            distance/=assault.Count;
            if (distance<bestDistance-5)
            {
                bestDistance=distance;
                progressAt=tick;
            }
            int strength=0;
            foreach (int points in committed.Values) strength+=points;
            if (left*10 < strength*6 || arrived<0 && (tick-progressAt>=1400 || tick-launched>(flank>=0 ? 7200 : 5400)))
            {
                foreach (var g in reports.Units)
                    if (assault.Contains(g.Id)) Task(g,new Direction(g.Id,secured>0?Frontier:home+ahead*30,"Fall back"),tick,0);
                Finish(true);
                return;
            }
            if (flank>=0 && phase<2 && !(assault.Contains(support) && assault.Contains(flank)))
            {
                // One of the pair has dropped out before the assault: nobody goes
                // in alone. A fight met on the way ends as any other does (see
                // VisitLocal); an attack is broken off. Once both are going in,
                // whoever is left carries on.
                support=flank=-1;
                if (diversion.HasValue) resumeAt=now;
                else
                {
                    foreach (var g in reports.Units)
                        if (assault.Contains(g.Id)) Task(g,new Direction(g.Id,secured>0?Frontier:home+ahead*30,"Fall back"),tick,0);
                    Finish(false);
                    return;
                }
            }
            if (flank>=0 && !diversion.HasValue)
            {
                Maneuver(reports,tick);
                return;
            }
            if (arrived<0 && VisitLocal(reports)) return;
            if (objectiveKey==0 && attacking>=0 && (distance<17 || arrived>=0))
            {
                if (!checkpoint) { Finish(false); return; }
                if (arrived<0) arrived=tick;
                // Placement only queues a job. Wait for the completed map
                // object, with a bounded delay if builders cannot get there.
                if (tick-arrived>=400 && (PostComplete() || tick-arrived>=2000) && distance<22 &&
                    Recent(reports,objective,tick)==0)
                {
                    ++secured;
                    stopRetries=0;
                    if (Choose(reports)) StartLeg(reports);
                    else Finish(false);
                    return;
                }
                if (tick-arrived>=3000) { Finish(true); return; }
                foreach (var g in available)
                    if (assault.Contains(g.Id)) Task(g,new Direction(g.Id,objective,"Consolidate"),tick,400);
                Escort(reports,tick);
                return;
            }
            bool go = attacking >= 0 || near*3 >= assault.Count*2 || (near>0 && tick-launched > 1200);
            if (!go)
            {
                foreach (var g in available)
                    if (assault.Contains(g.Id)) Task(g,new Direction(g.Id,axis[g.Id],"Form up"),tick,600);
                Escort(reports,tick);
                return;
            }
            if (attacking < 0 || tick-attacking > 600)
            {
                if (attacking<0)
                {
                    progressAt=tick;
                    bestDistance=float.PositiveInfinity;
                }
                attacking = tick;
                foreach (var g in reports.Units)
                {
                    if (!assault.Contains(g.Id)) continue;
                    // Each comes in from its own approach, so the company is hit
                    // from more than one side at once.
                    var from=axis[g.Id];
                    var approach=(from-objective).normalized;
                    var point=objective+approach*5+Vector2.Perpendicular(approach)*((g.Id%3)-1)*4;
                    // Held up by wire or tank traps: try the other approach.
                    if (g.Feedback != null && (g.Feedback.Contains("short") || g.Feedback.Contains("Held up")) && approaches.Count > 1)
                    {
                        axis[g.Id] = approaches[(approaches.IndexOf(from)+1)%approaches.Count];
                        point = axis[g.Id];
                    }
                    sent[g.Id] = point;
                }
            }
            foreach (var g in available)
                if (assault.Contains(g.Id) && sent.TryGetValue(g.Id,out var goal))
                    Task(g,new Direction(g.Id,goal,"Attack"),tick,g.Task=="Attack"?600:200);
            Escort(reports,tick);
        }

        void HoldVehicles(int tick,int except)
        {
            for (int i=0;i<armour.Count;++i)
            {
                var g=armour[i];
                if (g.Id!=except) Task(g,new Direction(g.Id,home+ahead*26+side*(i*10-15),"Hold the yard"),tick,600);
            }
        }

        // Keep one stable vehicle assignment even while its order is pending.
        void Escort(CommandPost reports, int tick)
        {
            if (armour.Count==0) return;
            Group c=null;
            foreach (var vehicle in armour)
            {
                if (vehicle.Role==Role.Tank && (secured<stops.Length || Attacks%2==0)) { c=vehicle; break; }
                if (vehicle.Id==escort) c=vehicle;
            }
            c??=armour[(Attacks-1)%armour.Count];
            escort=c.Id;
            HoldVehicles(tick,escort);
            Group lead=null;
            foreach (var g in reports.Units)
                if (assault.Contains(g.Id) && (lead==null || (g.Position-c.Position).sqrMagnitude<(lead.Position-c.Position).sqrMagnitude)) lead=g;
            if (lead==null) return;
            // Stay on the home side. Refresh a stale rendezvous, not a nearby one.
            bool trailing=(lead.Position-c.Position).sqrMagnitude>18*18;
            var at=lead.Position+(home-lead.Position).normalized*(trailing?2:7);
            bool refresh=trailing && c.EnRoute && (c.Destination-at).sqrMagnitude>12*12;
            Task(c,new Direction(c.Id,at,"Support "+lead.Call),tick,refresh?100:200,refresh);
        }

        // Scouts walk a round of the places the company would expand to, and
        // skip any where its sections were recently hurt.
        void Scout(Group g, int tick)
        {
            var at = patrol[leg%patrol.Count];
            for (int tries = 0; tries < patrol.Count && Danger(at) > 0; ++tries) at = patrol[++leg%patrol.Count];
            bool advance=(g.Position-at).sqrMagnitude<15*15 || lastTask.TryGetValue(g.Id,out int last) && tick-last>1600;
            if (advance) at=patrol[++leg%patrol.Count];
            Task(g,new Direction(g.Id,at,"Scout"),tick,advance?100:600);
        }

        // The first section holds the base: in its own gun pits, bunkers and
        // towers near the FOB, else on the trench line in front of it.
        void Defend(Group g, int tick,CommandPost reports)
        {
            Structure best=null;
            foreach (var b in buildings)
            {
                if (b.BuiltBy!=own.Side || b.Collapsed || (claimed.Contains(b.Id) && g.Garrison != b.Id) || Hostile(b,reports,tick)) continue;
                if (b.Model != "MGNest" && b.Model != "Bunker" && b.Model != "Watchtower") continue;
                if ((b.Center-home).sqrMagnitude > 60*60) continue;
                if (Blocked(g,b,tick)) continue;
                if (best==null || Mathf.Min(b.Capacity,g.Present)>Mathf.Min(best.Capacity,g.Present)) best=b;
            }
            if (best!=null)
            {
                Task(g,new Direction(g.Id,best.Door,"Man "+best.Name,best.Id),tick,600);
                return;
            }
            Task(g,new Direction(g.Id,home+ahead*33,"Hold the line"),tick,600);
        }

        bool Blocked(Group g,Structure b,int tick)
        {
            if (g.Target==b.Id && g.Feedback!=null && g.Feedback.Contains("Cannot reach") && tick-g.OrderedAt<900)
                avoidBuildings[b.Id]=g.OrderedAt+1200;
            return avoidBuildings.TryGetValue(b.Id,out int until) && tick<until;
        }

        void Task(Group g, Direction d, int tick, int patience, bool urgent=false)
        {
            int cooldown=Mathf.Max(urgent?100:200,patience);
            if (g.Pending || lastTask.TryGetValue(g.Id,out int last) && tick-last<cooldown) return;
            if (d.Building>=0)
            {
                if (g.Garrison==d.Building || g.EnRoute && g.Target==d.Building) return;
                claimed.Add(d.Building);
            }
            else if ((!g.EnRoute && (g.Position-d.Point).sqrMagnitude<12) ||
                     (g.EnRoute && (g.Destination-d.Point).sqrMagnitude<40)) return;
            Orders.Add(d);
            lastTask[g.Id] = tick;
        }

        // The nearest standing building to a post that no other section has taken
        // and no report places hostile people inside.
        Structure Strongpoint(Group g, Vector2 post, CommandPost reports, int tick)
        {
            Structure best = null;
            float nearest = 46*46;
            foreach (var b in buildings)
            {
                if (b.BuiltBy==-own.Side || b.Collapsed || !Structure.Enterable(b.Model) || (claimed.Contains(b.Id) && g.Garrison != b.Id)) continue;
                float d = (b.Center-post).sqrMagnitude;
                if (d >= nearest || Hostile(b,reports,tick) || Blocked(g,b,tick)) continue;
                nearest = d;
                best = b;
            }
            return best;
        }

        static bool Hostile(Structure b, CommandPost reports, int tick)
        {
            foreach (var report in reports.Contacts.Values)
                if (tick-report.At < 450 && b.Contains(report.Position,.5f)) return true;
            return false;
        }
    }
}
