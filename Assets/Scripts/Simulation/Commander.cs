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
        {
            Kind = building >= 0 ? Directive.Garrison : Directive.Move;
            Group = group;
            Point = point;
            Reason = reason;
            Building = building;
            Type = default;
            Role = default;
            Yaw = 0;
            Path = null;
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
            new Step(Works.Trench,36,0,1.1f,0,26),
            new Step(Works.MGNest,33,-4,1.6f),
            new Step(Works.MotorPool,3,-17,3,150),
            new Step(Works.Sandbags,30,16,4,0,12),
            new Step(Works.Bunker,35,10,5,100),
            new Step(Works.ForwardBase,0,0,6,190),
            new Step(Works.Clinic,-4,13,7,90),
            new Step(Works.Watchtower,0,0,8,60),
            new Step(Works.Trench,0,0,9,0,22),
        };

        readonly Force own;
        readonly Vector2[] posts;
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
        int step, attempts, launched = -1, strength, attacking = -1, regroupUntil, leg;
        bool rebuilding;
        int now, retryConstruction, failedBuilds;
        readonly int[] purchaseAfter=new int[Profile.Roster.Length];
        readonly int[] roster=new int[Profile.Roster.Length];
        readonly Role[] vehicleMix={Role.Warden,Role.IFV,Role.AFV,Role.Tank};
        int escort=-1;
        const int MemberLimit=24;
        readonly Dictionary<int,int> avoidBuildings=new();
        // Site indices are stable. Positive keys are reported bases, negative
        // keys our own sites (both one-based); zero is a public map visit.
        readonly List<(int key,int retry)> failures=new(12);
        readonly HashSet<int> lastCommitment=new();
        int objectiveKey, nextVisit, progressAt;
        float bestDistance;

        bool Cooling(int key)
        {
            foreach (var failure in failures)
                if (failure.key==key && now<failure.retry) return true;
            return false;
        }

        void Finish(bool failed)
        {
            if (failed && objectiveKey!=0)
            {
                failures.RemoveAll(f=>f.key==objectiveKey || f.retry<=now);
                if (failures.Count==12) failures.RemoveAt(0);
                failures.Add((objectiveKey,now+1800));
            }
            assault.Clear();
            escort=-1;
            axis.Clear();
            sent.Clear();
            launched=attacking=-1;
            regroupUntil=now+(failed?900:200);
        }

        bool Choose(CommandPost reports)
        {
            float best=float.PositiveInfinity;
            objectiveKey=0;
            bool known=reports.KnownBases.Count>0;
            void Consider(int key,Vector2 point,float priority)
            {
                if (Cooling(key)) return;
                float score=priority+Vector2.Distance(home,point)+Danger(point)*12;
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
            foreach (var pair in reports.KnownBases) Consider(pair.Key+1,pair.Value,0);
            if (objectiveKey!=0) return true;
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
            this.posts = posts;
            this.buildings = buildings ?? System.Array.Empty<Structure>();
            // Plan against the starting terrain, never an unreported enemy
            // blueprint or hidden obstacle. Actual movement still uses the field.
            this.map = map==null ? null : new Battlefield(map.Layout);
            home = own.Yard;
            ahead = (new Vector2(Battlefield.Width,Battlefield.Height)*.5f-home).normalized;
            side = Vector2.Perpendicular(ahead);
            // Buildings face the company: their front (-z) looks along `ahead`.
            facing = Mathf.Atan2(-ahead.x,-ahead.y)*Mathf.Rad2Deg;
            forward = posts.Length > 1 ? posts[1]-ahead*18 : home+ahead*80;
            // A scout's round: the relays, then the ground either side of the
            // company's main FOB where it would put a forward base, then back
            // through the middle of the district.
            foreach (var post in posts) patrol.Add(post);
            var company = Battlefield.Mirror(home);
            patrol.Add(company+(home-company).normalized*70+side*45);
            patrol.Add(company+(home-company).normalized*70-side*45);
            patrol.Add((home+company)*.5f);
        }

        // Feedback from its own staff: the last placement went through, found no
        // room (three times and it moves on), or waits for the next truck.
        public void Placed(bool success, bool shortOfStock = false)
        {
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

        public void Think(CommandPost reports, int tick)
        {
            now=tick;
            Orders.Clear();
            claimed.Clear();
            rebuilding = false;
            foreach (var group in reports.Units)
                if (group.Garrison >= 0) claimed.Add(group.Garrison);
            Learn(reports, tick);
            Economy(reports, tick);
            Army(reports, tick);
        }

        // A section reporting more wounded than before marks where it was as a
        // kill zone for the next three minutes.
        void Learn(CommandPost reports, int tick)
        {
            foreach (var g in reports.Units)
            {
                if (g.ReportedAt < 0) continue;
                hurt.TryGetValue(g.Id,out int before);
                if (g.Wounded+g.Dead > before) scars.Add((g.Position,tick));
                hurt[g.Id] = g.Wounded+g.Dead;
            }
            scars.RemoveAll(s => tick-s.tick > 3600);
            while (scars.Count > 24) scars.RemoveAt(0);
        }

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

        void Economy(CommandPost reports, int tick)
        {
            float minutes = tick*Skirmish.Step/60;
            System.Array.Clear(roster,0,roster.Length);
            int casualties=0,shortages=0;
            int sawAir=0,sawArmor=0;
            foreach (var c in reports.Contacts.Values)
            {
                if (tick-c.At>600) continue;
                if (Profile.Roster[(int)c.Shape].Travel==Travel.Air) ++sawAir;
                if (IsVehicle(c.Shape)) ++sawArmor;
            }
            foreach (var g in reports.Units)
            {
                if (g.Party>=0 || g.Safe) continue;
                if (g.Stats.Human && g.ReportedAt>=0 && tick-g.ReportedAt<240)
                {
                    foreach (var p in g.People) if (p.Condition is Condition.Injured or Condition.Unable || (p.Condition==Condition.Dead && !p.Recovered)) ++casualties;
                    if (g.Ready && StockLow(g)) ++shortages;
                }
                // A depleted group still occupies a slot and can receive replacements.
                if (g.ReportedAt<0 || g.Dead<g.People.Length) ++roster[(int)g.Role];
            }
            foreach (var job in own.Queue)
                if (!job.Fleet) ++roster[(int)job.Role];
            int line=roster[(int)Role.Line], guard=roster[(int)Role.Guard], crews=roster[(int)Role.Engineer];
            int medic=roster[(int)Role.Medic], airTeams=roster[(int)Role.AirGuard], atTeams=roster[(int)Role.AntiArmor];
            bool full=own.Count+own.Reserved>=own.Slots;
            // Save across deliveries. Unlock one of each model, including jobs
            // already paid for, instead of filling every spare slot with Line.
            Role? vehicle=null;
            if (!full && line>=2 && crews>0 && own.ProductionSite(Works.MotorPool,out int depth)!=null && depth<4)
            {
                int unlocked=guard==0?1:Mathf.Clamp(1+Mathf.FloorToInt((minutes-4)/3),1,vehicleMix.Length);
                for (int i=0;i<unlocked;++i)
                {
                    var role=vehicleMix[i];
                    if (roster[(int)role]!=0 || tick<purchaseAfter[(int)role] || own.Personnel<Profile.Roster[(int)role].Personnel) continue;
                    vehicle=role;
                    break;
                }
            }
            bool saveForUnit=vehicle.HasValue || (!full && line>=2 && guard==0 && Ready(Works.MotorPool) &&
                own.ProductionSite(Works.Barracks,out int backlog)!=null && backlog<4 &&
                own.Personnel>=Profile.Roster[(int)Role.Guard].Personnel && tick>=purchaseAfter[(int)Role.Guard]);
            if (tick>=retryConstruction && full && Ready(Works.MotorPool) && own.Works.Count==0 && own.Slots<16 && own.Supplies>=Blueprint.Of(Works.Barracks).Cost &&
                own.Personnel>=Blueprint.Of(Works.Barracks).Staff && Ready(Works.Barracks) && minutes>4)
            {
                rebuilding=true;
                Orders.Add(Direction.Build(Works.Barracks,own.Depot.Position+side*20,facing));
            }
            else if (tick>=retryConstruction && casualties>=3 && own.Works.Count==0 && !Ready(Works.Clinic) && own.Supplies>=Blueprint.Of(Works.Clinic).Cost &&
                own.Personnel>=Blueprint.Of(Works.Clinic).Staff)
            {
                rebuilding=true;
                Orders.Add(Direction.Build(Works.Clinic,home+side*16,facing));
            }
            else if (tick>=retryConstruction && own.Works.Count < 2 && Rebuild(minutes)) { }
            // One new job at a time, so the crews aren't spread thin.
            else if (!saveForUnit && step < program.Length && own.Works.Count < 2)
            {
                var next = program[step];
                var plan = Blueprint.Of(next.Type);
                float price = plan.Line ? plan.Cost*next.Span*1.3f : plan.Cost;
                if (next.Type==Works.Clinic && Ready(Works.Clinic)) ++step;
                else if (minutes >= next.Minutes && own.Supplies >= Mathf.Max(next.Supplies,price) && own.Personnel >= plan.Staff)
                {
                    var anchor = next.Type == Works.ForwardBase || (step > 6 && next.Ahead == 0) ? forward : home;
                    var at = anchor+ahead*next.Ahead+side*next.Side;
                    if (Blueprint.Of(next.Type).Line)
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
            bool motor=Ready(Works.MotorPool);
            if (!saveForUnit && own.Works.Count<2 && line>=2 && crews>0 && Orders.Count==0 && step<program.Length && minutes>=program[step].Minutes)
            {
                var next=program[step];
                var plan=Blueprint.Of(next.Type);
                int reserve=plan.Line ? Mathf.CeilToInt(plan.Cost*next.Span*1.3f) : plan.Cost;
                cash-=Mathf.Max(reserve,Mathf.CeilToInt(next.Supplies));
                staff-=plan.Staff;
            }
            bool expanding=false;
            foreach (var job in own.Queue) expanding|=job.Fleet;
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
                if (waiting>=4 || score-5*waiting<=best) return;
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
            if (roster[(int)Role.Scout]==0 && minutes>3) Offer(Role.Scout,104);
            if (shortages>0 && roster[(int)Role.Hauler]==0) Offer(Role.Hauler,100);
            if (line>=2 && guard<(minutes>=8?2:1)) Offer(Role.Guard,guard==0?103:78);
            if (saveForUnit && !recruit.HasValue) return;
            if (line>=2 && medic==0) Offer(Role.Medic,68+Mathf.Min(30,casualties*4));
            if (crews<2 && minutes>5) Offer(Role.Engineer,46);
            if (recruit.HasValue) Orders.Add(Direction.Recruit(recruit.Value));
        }

        static bool IsVehicle(Role role) => role is Role.Warden or Role.IFV or Role.AFV or Role.Tank;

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

        bool Rebuild(float minutes)
        {
            foreach (var type in new[]{ Works.Barracks, Works.ForwardBase, Works.MotorPool, Works.Clinic })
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

        static int Recent(CommandPost reports,Vector2 center,int tick)
        {
            int n=0;
            foreach (var contact in reports.Contacts.Values)
                if (tick-contact.At<300 && (contact.Position-center).sqrMagnitude<30*30) ++n;
            return n;
        }

        void Army(CommandPost reports, int tick)
        {
            // A contact may demand attention but doesn't replace a base objective.
            Sighting? threat = null;
            foreach (var c in reports.Contacts.Values)
            {
                if (tick-c.At > 600 || Profile.Roster[(int)c.Shape].Travel == Travel.Air) continue;
                foreach (var site in own.Sites)
                {
                    float reach = site.Type == Works.ForwardBase ? 70 : 40;
                    if (!site.Lost && (c.Position-site.Position).sqrMagnitude < reach*reach &&
                        tick-c.At < 300 && (!threat.HasValue || c.At > threat.Value.At ||
                        c.At==threat.Value.At && c.Key<threat.Value.Key)) threat = c;
                }
            }
            if (launched>=0 && (objectiveKey>0 && !reports.KnownBases.ContainsKey(objectiveKey-1) ||
                objectiveKey<0 && !own.Sites[-objectiveKey-1].Lost ||
                objectiveKey==0 && reports.KnownBases.Count>0)) Finish(false);

            available.Clear();
            scouts.Clear();
            armour.Clear();
            assignedPatients.Clear();
            Group defender = null, holder = null;
            int pendingDefenders=0, pendingMembers=0;
            foreach (var g in reports.Units)
            {
                if (g.Party>=0 || !g.Ready || g.Safe || g.Busy || g.ReportedAt<0 || tick-g.ReportedAt>=CommandPost.Expiry)
                {
                    assault.Remove(g.Id);
                    continue;
                }
                if (IsVehicle(g.Role)) { armour.Add(g); continue; }
                if (g.Pending)
                {
                    if (g.Task=="Defend the base") { ++pendingDefenders; pendingMembers+=g.Present; }
                    continue;
                }
                if (g.Role == Role.Mole || g.Role == Role.Engineer || g.Role == Role.Kite || g.Role == Role.Kestrel) continue;
                if (g.Role==Role.Hauler)
                {
                    Group need=null;
                    foreach (var unit in reports.Units)
                        if (unit.Ready && unit.ReportedAt>=0 && tick-unit.ReportedAt<240 && StockLow(unit) && (need==null ||
                            (unit.Position-g.Position).sqrMagnitude<(need.Position-g.Position).sqrMagnitude)) need=unit;
                    if (g.People[0].Reserve<30) Task(g,new Direction(g.Id,own.Depot.Position+ahead*11,"Collect stores"),tick,200);
                    else if (need!=null) Task(g,new Direction(g.Id,need.Position,"Resupply "+need.Call),tick,200);
                    continue;
                }
                bool low=StockLow(g);
                if (g.Stats.Human && ((g.Wounded+g.Dead)*2 >= g.People.Length || low))
                {
                    assault.Remove(g.Id);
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
                        if (!team.Stats.Human || team.Id==g.Id || assignedPatients.Contains(team.Id) || team.ReportedAt<0 || tick-team.ReportedAt>=240) continue;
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
            Vector2? danger = threat.HasValue ? threat.Value.Position : pressed?.Position;

            // A transient contact must not suspend the rest of the decision
            // cycle. Keep existing commitments unless a site is being lost.
            if (danger.HasValue)
            {
                var at = pressed?.Position ?? danger.Value;
                int quota=Mathf.Clamp((Recent(reports,at,tick)+3)/4,pressed==null?1:2,2)-pendingDefenders;
                int budget=MemberLimit-pendingMembers;
                if (quota>0 && defender!=null && defender.Present<=budget)
                {
                    Task(defender,new Direction(defender.Id,at,"Defend the base"),tick,120,true);
                    budget-=defender.Present;
                    defender=null;
                    --quota;
                }
                if (quota>0 && holder!=null && holder.Present<=budget)
                {
                    Task(holder,new Direction(holder.Id,at,"Defend the base"),tick,120,true);
                    budget-=holder.Present;
                    holder=null;
                    --quota;
                }
                while (quota-->0)
                {
                    Group nearest=null;
                    foreach (var g in available)
                        if (g.Present<=budget && (!assault.Contains(g.Id) || pressed!=null) && (nearest==null ||
                            (g.Position-at).sqrMagnitude<(nearest.Position-at).sqrMagnitude)) nearest=g;
                    if (nearest==null) break;
                    assault.Remove(nearest.Id);
                    available.Remove(nearest);
                    budget-=nearest.Present;
                    Task(nearest,new Direction(nearest.Id,at,"Defend the base"),tick,120,true);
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
            if (canStart && holder!=null && !danger.HasValue && (minutes>7 || lost))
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
                var post = posts.Length > 1 ? posts[1] : home+ahead*60;
                if (Strongpoint(holder,post,reports,tick) is Structure hold)
                    Task(holder,new Direction(holder.Id,hold.Door,"Hold "+hold.Name,hold.Id),tick,400);
                else Task(holder,new Direction(holder.Id,post,"Hold the crossroads"),tick,400);
            }
            foreach (var g in scouts) Scout(g,tick);

            if (canStart &&
                (available.Count>=3 || available.Count>=2 && (minutes>7 || lost)) && Choose(reports))
            {
                Plan(objective);
                axis.Clear();
                sent.Clear();
                strength = 0;
                int members=0;
                // Prefer rested groups, then reported strength. Stable IDs break
                // ties even when the report collection arrives in a different order.
                available.Sort((a,b)=>
                {
                    int recent=lastCommitment.Contains(a.Id).CompareTo(lastCommitment.Contains(b.Id));
                    if (recent!=0) return recent;
                    int score=Strength(b).CompareTo(Strength(a));
                    return score!=0?score:a.Id.CompareTo(b.Id);
                });
                lastCommitment.Clear();
                // Prefer two different roles. Two full Line groups are the
                // fallback for a homogeneous roster, never four platoons.
                for (int pass=0;pass<2 && assault.Count<2;++pass)
                foreach (var g in available)
                {
                    if (assault.Count==2) break;
                    if (assault.Contains(g.Id) || members+g.Present>MemberLimit) continue;
                    if (pass==0 && assault.Count>0 && g.Role==available[0].Role) continue;
                    var stage = approaches[assault.Count%approaches.Count];
                    if (approaches.Count==1 && assault.Count>0)
                        stage+=Vector2.Perpendicular((stage-objective).normalized)*10;
                    assault.Add(g.Id);
                    members+=g.Present;
                    lastCommitment.Add(g.Id);
                    strength += Strength(g);
                    axis[g.Id] = stage;
                    Task(g,new Direction(g.Id,stage,"Form up"),tick,0);
                }
                launched = progressAt = tick;
                bestDistance=float.PositiveInfinity;
                attacking = -1;
                ++Attacks;
                Escort(reports,tick);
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
                if ((g.Position-stage).sqrMagnitude < 22*22) ++near;
                distance+=Vector2.Distance(g.Position,attacking<0?stage:objective);
            }
            distance/=assault.Count;
            if (distance<bestDistance-5)
            {
                bestDistance=distance;
                progressAt=tick;
            }
            if (objectiveKey==0 && attacking>=0 && distance<15) { Finish(false); return; }
            if (left*10 < strength*6 || tick-progressAt>=1400 || tick-launched>5400)
            {
                foreach (var g in reports.Units)
                    if (assault.Contains(g.Id)) Task(g,new Direction(g.Id,home+ahead*30,"Fall back"),tick,0);
                Finish(true);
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
                    var from = axis.TryGetValue(g.Id,out var stage) ? stage : home;
                    var point = objective+(from-objective).normalized*5+Vector2.Perpendicular((from-objective).normalized)*((g.Id%3)-1)*4;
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
            if (!armour.Exists(g=>g.Id==escort)) escort=armour[(Attacks-1)%armour.Count].Id;
            HoldVehicles(tick,escort);
            foreach (var c in armour)
            {
                if (c.Id!=escort) continue;
                Group lead = null;
                foreach (var g in reports.Units)
                    if (assault.Contains(g.Id) && g.Ready && (lead == null || (g.Position-c.Position).sqrMagnitude < (lead.Position-c.Position).sqrMagnitude)) lead = g;
                if (lead == null) continue;
                var goal = sent.TryGetValue(lead.Id,out var point) ? point : axis.TryGetValue(lead.Id,out var stage) ? stage : lead.Position;
                var back = (lead.Position-goal).sqrMagnitude > 1 ? (lead.Position-goal).normalized : (home-goal).normalized;
                // A destination can be an entire report cycle behind the
                // walkers. Refresh a stale rendezvous, not a nearby one.
                bool trailing=(lead.Position-c.Position).sqrMagnitude>18*18;
                var at = lead.Position+back*(trailing?2:7);
                bool refresh=trailing && c.EnRoute && (c.Destination-at).sqrMagnitude>12*12;
                Task(c,new Direction(c.Id,at,"Support "+lead.Call),tick,refresh?100:200,refresh);
            }
        }

        // Scouts walk a round of the places the company would expand to, and
        // skip any where its sections were recently hurt.
        void Scout(Group g, int tick)
        {
            if (patrol.Count == 0) return;
            var at = patrol[leg%patrol.Count];
            for (int tries = 0; tries < patrol.Count && Danger(at) > 0; ++tries) at = patrol[++leg%patrol.Count];
            if ((g.Position-at).sqrMagnitude < 15*15 || (lastTask.TryGetValue(g.Id,out int last) && tick-last > 1600))
            {
                at = patrol[++leg%patrol.Count];
                Task(g,new Direction(g.Id,at,"Scout"),tick,100);
                return;
            }
            Task(g,new Direction(g.Id,at,"Scout"),tick,600);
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
            }
            else if ((!g.EnRoute && (g.Position-d.Point).sqrMagnitude<12) ||
                     (g.EnRoute && (g.Destination-d.Point).sqrMagnitude<40)) return;
            if (d.Building >= 0) claimed.Add(d.Building);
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
