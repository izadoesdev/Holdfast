using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Directive { Move, Garrison, Build, Line, Recruit }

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
        readonly IReadOnlyList<Site> theirs;
        readonly Vector2[] posts;
        readonly IReadOnlyList<Structure> buildings;
        readonly Vector2 home, ahead, side;
        readonly float facing;
        readonly Dictionary<int,int> lastTask = new Dictionary<int,int>();
        readonly HashSet<int> claimed = new HashSet<int>();
        readonly HashSet<int> assault = new HashSet<int>();
        readonly List<Group> available = new List<Group>();
        int step, attempts, launched = -1, strength, attacking = -1;
        Vector2 objective, staging, forward;
        public readonly List<Direction> Orders = new List<Direction>();

        public Commander(Force own, IReadOnlyList<Site> theirs, Vector2[] posts, IReadOnlyList<Structure> buildings = null)
        {
            this.own = own;
            this.theirs = theirs ?? System.Array.Empty<Site>();
            this.posts = posts;
            this.buildings = buildings ?? System.Array.Empty<Structure>();
            home = own.Yard;
            ahead = (new Vector2(Battlefield.Width,Battlefield.Height)*.5f-home).normalized;
            side = Vector2.Perpendicular(ahead);
            // Buildings face the company: their front (-z) looks along `ahead`.
            facing = Mathf.Atan2(-ahead.x,-ahead.y)*Mathf.Rad2Deg;
            forward = posts.Length > 1 ? posts[1]-ahead*18 : home+ahead*80;
        }

        // Feedback from its own staff: the last placement went through, found no
        // room (three times and it moves on), or waits for the next truck.
        public void Placed(bool success, bool shortOfStock = false)
        {
            if (shortOfStock) return;
            if (success || ++attempts >= 3)
            {
                ++step;
                attempts = 0;
            }
        }

        public void Think(CommandPost reports, int tick)
        {
            Orders.Clear();
            claimed.Clear();
            foreach (var group in reports.Units)
                if (group.Garrison >= 0) claimed.Add(group.Garrison);
            Economy(reports, tick);
            Army(reports, tick);
        }

        bool Ready(Works type)
        {
            foreach (var s in own.Sites) if (s.Type == type && !s.Lost) return true;
            return false;
        }

        void Economy(CommandPost reports, int tick)
        {
            float minutes = tick*Skirmish.Step/60;
            int line = 0, guard = 0, medic = 0, scout = 0, armour = 0, crews = 0;
            foreach (var g in reports.Units)
            {
                if (g.Party >= 0 || g.Present == 0 || g.Safe) continue;
                if (g.Role == Role.Line) ++line;
                else if (g.Role == Role.Guard) ++guard;
                else if (g.Role == Role.Medic) ++medic;
                else if (g.Role == Role.Scout) ++scout;
                else if (g.Role == Role.Warden) ++armour;
                else if (g.Role == Role.Engineer) ++crews;
            }
            // One new job at a time, so the crews aren't spread thin.
            if (step < program.Length && own.Works.Count < 2)
            {
                var next = program[step];
                var plan = Blueprint.Of(next.Type);
                float price = plan.Line ? plan.Cost*next.Span*1.3f : plan.Cost;
                if (minutes >= next.Minutes && own.Supplies >= Mathf.Max(next.Supplies,price) && own.Personnel >= plan.Staff)
                {
                    var anchor = next.Type == Works.ForwardBase || (step > 6 && next.Ahead == 0) ? forward : home;
                    var at = anchor+ahead*next.Ahead+side*next.Side;
                    if (Blueprint.Of(next.Type).Line)
                        Orders.Add(Direction.Line(next.Type,new List<Vector2>{ at-side*next.Span*.5f, at+side*next.Span*.5f }));
                    else Orders.Add(Direction.Build(next.Type,at,facing));
                }
            }
            // One recruit per decision: platoons first, then gunners, medics,
            // armour, a scout team and a second crew.
            int wanted = Mathf.Min(7,2+Mathf.FloorToInt(minutes/2.5f));
            Role? recruit = null;
            if (Ready(Works.Barracks) && line < wanted) recruit = Role.Line;
            else if (Ready(Works.Barracks) && guard < line/2) recruit = Role.Guard;
            else if (medic < (line+1)/3) recruit = Role.Medic;
            else if (Ready(Works.MotorPool) && armour < Mathf.Min(2,line/2)) recruit = Role.Warden;
            else if (scout < 1 && minutes > 4) recruit = Role.Scout;
            else if (crews < 2 && minutes > 5) recruit = Role.Engineer;
            if (recruit.HasValue) Orders.Add(Direction.Recruit(recruit.Value));
        }

        void Army(CommandPost reports, int tick)
        {
            // The freshest sighting near any of its FOBs, and the company's nearest
            // reported presence anywhere.
            Sighting? threat = null, front = null;
            foreach (var c in reports.Contacts.Values)
            {
                if (tick-c.At > 600 || Profile.Roster[(int)c.Shape].Travel == Travel.Air) continue;
                foreach (var site in own.Sites)
                    if (!site.Lost && site.Type == Works.ForwardBase && (c.Position-site.Position).sqrMagnitude < 70*70 &&
                        tick-c.At < 300 && (!threat.HasValue || c.At > threat.Value.At)) threat = c;
                if (!front.HasValue || (c.Position-home).sqrMagnitude < (front.Value.Position-home).sqrMagnitude) front = c;
            }
            Vector2? target = null;
            float best = float.MaxValue;
            foreach (var site in theirs)
            {
                if (!site.Seen || site.Lost || site.Type != Works.ForwardBase) continue;
                float d = (site.Position-home).sqrMagnitude;
                if (d < best) { best = d; target = site.Position; }
            }

            available.Clear();
            Group defender = null, holder = null;
            foreach (var g in reports.Units)
            {
                if (g.Party >= 0 || !g.Ready || g.Pending || g.Busy || g.Safe) continue;
                if (g.Role == Role.Mole || g.Role == Role.Engineer || g.Role == Role.Kite || g.Role == Role.Kestrel) continue;
                if (g.Wounded*2 >= g.People.Length)
                {
                    assault.Remove(g.Id);
                    Task(g,new Direction(g.Id,home,"Fall back"),tick,300);
                    continue;
                }
                if (g.Role == Role.Medic)
                {
                    Group patient = null;
                    foreach (var team in reports.Units)
                        if (team.Wounded > 0 && team.Id != g.Id && tick-team.ReportedAt < 240 &&
                            (patient == null || (team.Position-g.Position).sqrMagnitude < (patient.Position-g.Position).sqrMagnitude)) patient = team;
                    if (patient != null) Task(g,new Direction(g.Id,patient.Position,"Assist section"),tick,147);
                    continue;
                }
                if (defender == null && g.Role != Role.Scout && g.Role != Role.Warden && !assault.Contains(g.Id)) { defender = g; continue; }
                if (holder == null && g.Role != Role.Warden && !assault.Contains(g.Id)) { holder = g; continue; }
                available.Add(g);
            }

            // Its FOB is under attack: everyone not already committed comes back.
            if (threat.HasValue)
            {
                if (defender != null) Task(defender,new Direction(defender.Id,threat.Value.Position,"Defend "+own.Sites[0].Name),tick,120);
                if (holder != null) Task(holder,new Direction(holder.Id,threat.Value.Position,"Defend the base"),tick,120);
                foreach (var g in available)
                    if (!assault.Contains(g.Id) || (g.Position-threat.Value.Position).sqrMagnitude < 90*90)
                        Task(g,new Direction(g.Id,threat.Value.Position,"Defend the base"),tick,120);
                return;
            }

            if (defender != null) Defend(defender,tick);
            if (holder != null)
            {
                var post = posts.Length > 1 ? posts[1] : home+ahead*60;
                if (Strongpoint(holder,post,reports,tick) is Structure hold)
                    Task(holder,new Direction(holder.Id,hold.Door,"Hold "+hold.Name,hold.Id),tick,400);
                else Task(holder,new Direction(holder.Id,post,"Hold the crossroads"),tick,400);
            }

            // Attack once enough groups stand ready, at the nearest place the
            // company was last seen, or at its nearest known FOB.
            int ready = 0;
            foreach (var g in available) if (!assault.Contains(g.Id)) ++ready;
            float minutes = tick*Skirmish.Step/60;
            if (assault.Count == 0 && (ready >= 3 || (ready >= 2 && minutes > 7)))
            {
                objective = front.HasValue && (front.Value.Position-home).sqrMagnitude < best ? front.Value.Position :
                    target ?? (posts.Length > 1 ? posts[1] : home+ahead*100);
                staging = objective+(home-objective).normalized*40;
                strength = 0;
                foreach (var g in available)
                {
                    assault.Add(g.Id);
                    strength += g.Present-g.Wounded;
                    Task(g,new Direction(g.Id,staging+side*((g.Id%3)-1)*9,"Form up"),tick,0);
                }
                launched = tick;
                attacking = -1;
                return;
            }
            if (assault.Count == 0) return;
            int left = 0, near = 0;
            foreach (var g in reports.Units)
            {
                if (!assault.Contains(g.Id)) continue;
                left += g.Present-g.Wounded;
                if ((g.Position-staging).sqrMagnitude < 22*22) ++near;
            }
            if (left*10 < strength*4)
            {
                foreach (var g in reports.Units)
                    if (assault.Contains(g.Id)) Task(g,new Direction(g.Id,home+ahead*30,"Fall back"),tick,0);
                assault.Clear();
                return;
            }
            bool go = attacking >= 0 || near*2 >= assault.Count || tick-launched > 1400;
            if (!go) return;
            if (attacking < 0 || tick-attacking > 600)
            {
                // Follow the company to where it was last seen near the objective.
                if (front.HasValue && (front.Value.Position-objective).sqrMagnitude < 60*60) objective = front.Value.Position;
                else if (target.HasValue) objective = target.Value;
                attacking = tick;
                foreach (var g in reports.Units)
                    if (assault.Contains(g.Id) && g.Ready)
                        Task(g,new Direction(g.Id,objective+side*((g.Id%3)-1)*7,"Attack"),tick,0);
            }
        }

        // The first section holds the base: in its own gun pits, bunkers and
        // towers near the FOB, else on the trench line in front of it.
        void Defend(Group g, int tick)
        {
            foreach (var b in buildings)
            {
                if (b.Collapsed || (claimed.Contains(b.Id) && g.Garrison != b.Id)) continue;
                if (b.Model != "MGNest" && b.Model != "Bunker" && b.Model != "Watchtower") continue;
                if ((b.Center-home).sqrMagnitude > 60*60) continue;
                Task(g,new Direction(g.Id,b.Door,"Man "+b.Name,b.Id),tick,600);
                claimed.Add(b.Id);
                return;
            }
            Task(g,new Direction(g.Id,home+ahead*33,"Hold the line"),tick,600);
        }

        void Task(Group g, Direction d, int tick, int patience)
        {
            if (lastTask.TryGetValue(g.Id,out int last) && tick-last < patience) return;
            if ((d.Building >= 0 && g.Garrison == d.Building) || (g.Position-d.Point).sqrMagnitude < 12 ||
                (g.EnRoute && (g.Destination-d.Point).sqrMagnitude < 40)) return;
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
                if (b.Collapsed || !Structure.Enterable(b.Model) || (claimed.Contains(b.Id) && g.Garrison != b.Id)) continue;
                float d = (b.Center-post).sqrMagnitude;
                if (d >= nearest || Hostile(b,reports,tick)) continue;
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
