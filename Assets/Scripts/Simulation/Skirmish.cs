using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One battle in Alder Reach, live from the first tick: the company at FOB Alder
    // in the west, the resident force at FOB Thorn in the east, each with one crew,
    // two excavators and trucks every 45 seconds. Losing every FOB loses the battle.
    public sealed partial class Skirmish
    {
        public const float Step = .05f;
        public readonly Battlefield Map;
        public readonly CommandPost Headquarters = new CommandPost();
        public IReadOnlyList<Group> Groups => Headquarters.Units;
        public int Ticks { get; private set; }
        public float Seconds => Ticks * Step;
        public int Winner { get; private set; }
        public event System.Action<string> Notice;

        internal readonly CommandPost ResidentDesk = new CommandPost();
        public IReadOnlyList<Dispatch> ResidentLog => Winner == 0 ? null : ResidentDesk.Log;
        readonly Commander resident;
        readonly Radio outbound, inland;
        readonly List<Section> blue = new List<Section>(), red = new List<Section>();
        readonly List<Person> people = new List<Person>();
        readonly Force[] sides;

        public Skirmish(Vale layout)
        {
            Map = new Battlefield(layout);
            var camp = layout.home;
            var other = Battlefield.Mirror(camp);
            Company = new Force(1,camp,"FOB Alder",-17);
            Rival = new Force(-1,other,"FOB Thorn",163);
            sides = new[]{ Company, Rival };
            ResidentDesk.BaseReport(0,camp,true,0);
            Headquarters.BaseReport(0,other,true,0);
            resident = new Commander(Rival,layout.relays,Map.Structures,Map);
            outbound = new Radio(Headquarters,camp);
            inland = new Radio(ResidentDesk,other);
            foreach (var f in sides)
            {
                var toward = new Vector2(f.Side,0);
                Add(f.Side,Role.Engineer,NextCall(f,Role.Engineer),f.Yard+toward*12+Vector2.up*f.Side);
                Add(f.Side,Role.Mole,NextCall(f,Role.Mole),f.Yard+toward*9+Vector2.up*9*f.Side);
                Add(f.Side,Role.Mole,NextCall(f,Role.Mole),f.Yard+toward*18-Vector2.up*5*f.Side);
            }
            Headquarters.LogAt(0,"FOB Alder ready. The resident force holds FOB Thorn in the east.");
        }

        Section Add(int side, Role role, string call, Vector2 at, int party = -1)
        {
            var f = Of(side);
            var teams = Teams(side);
            var desk = Desk(side);
            if (Map.Routes.Nearest(at,Profile.Roster[(int)role].Travel,out var open,8)) at = open;
            var team = new Section(teams.Count,side,role,call,at,party,Map,people.Count);
            team.Radio = f.NetworkTier;
            ++f.Count;
            ++f.Enlisted;
            teams.Add(team);
            people.AddRange(team.People);
            if (team.Stats.Travel==Travel.Wheel) vehicles.Add(team.Leader);
            desk.Register(team,side>0 ? f.Enlisted : 0);
            desk.Units[team.Id].Radio = team.Radio;
            desk.Receive(new RollCall(team,Ticks),Ticks);
            team.NextReport=Ticks+4+team.Id%13;
            return team;
        }

        static float DistanceSquared(Vector2 a, Vector2 b) => (a-b).sqrMagnitude;

        // Radios work best near a side's own FOBs and the forward bases its trucks reach.
        bool Supported(Section s)
        {
            var f = Of(s.Side);
            for (int i = 0; i < f.Sites.Count; ++i)
            {
                var site = f.Sites[i];
                if (!site.Lost && site.Type==Works.Relay && DistanceSquared(site.Position,s.Position)<65*65) return true;
                if (site.Lost || site.Type != Works.ForwardBase) continue;
                float reach = i == 0 ? 40 : site.Run != null && site.Run.Linked ? 52 : 0;
                if (reach > 0 && DistanceSquared(site.Position,s.Position) < reach*reach) return true;
            }
            return MobileRelay(s);
        }

        // Enemies within an observer's sight radius, ranked before any line of
        // sight is traced: the sight test, the costly part, runs only until the
        // best-ranked visible one is found.
        Person[] candidates = new Person[64];
        float[] ranks = new float[64];

        Person FirstVisible(in Look look, int count, int tries)
        {
            // Pick the best remaining rank, test it, strike it off: usually the
            // first or second pick is in sight. A few failed looks and the
            // observer tries again at the next check rather than scanning everyone.
            for (int picks = 0; picks < count && picks < tries; ++picks)
            {
                int best = -1;
                float rank = float.MaxValue;
                for (int i = 0; i < count; ++i)
                    if (ranks[i] < rank) { rank = ranks[i]; best = i; }
                if (best < 0) return null;
                ranks[best] = float.MaxValue;
                if (look.Sees(Map,candidates[best])) return candidates[best];
            }
            return null;
        }

        void Observe(Person observer)
        {
            var s = observer.Team;
            if (!observer.Mobile || s.Isolated) return;
            var look = new Look(observer);
            float closestFriend = 16*16;
            Person other = null, casualty = null, target = null, fallen=null;
            int count = 0;
            var area = Nearby(look.Eye,look.Radius);
            for (int y=area.yMin; y<area.yMax; ++y)
            for (int x=area.xMin; x<area.xMax; ++x)
            for (var p=sectors[y*Columns+x]; p!=null; p=p.NextInSector)
            {
                if (p == observer) continue;
                bool friendly = p.Team.Side == s.Side;
                if (friendly)
                {
                    if (!s.Stats.Human || s.Party >= 0 || p.Helper != null || p.Inside || observer.Inside || !p.Team.Stats.Human) continue;
                    if (p.Health==Condition.Dead)
                    {
                        if (s.Role==Role.Medic && !p.Recovered && !observer.UnderFire(Ticks) && !observer.Walking &&
                            DistanceSquared(p.Position,observer.Position)<144 && Map.ClearView(observer.Position,1.5f,p.Position,.5f))
                            fallen=p;
                        continue;
                    }
                    bool medic = s.Role == Role.Medic && (p.Health == Condition.Injured || p.Health == Condition.Unable);
                    bool buddy = p.Health == Condition.Unable &&
                        (s == p.Team || p.Team.Party >= 0 || observer.Temper == Disposition.Kind);
                    if (!medic && !buddy) continue;
                    float gap = DistanceSquared(p.Position,look.Eye);
                    if (gap < closestFriend && Map.ClearView(look.Eye,s.Stats.Eye,p.Position,p.Team.Stats.Eye))
                    { closestFriend = gap; casualty = p; }
                    continue;
                }
                if (!p.Mobile) continue;
                float d = DistanceSquared(look.Eye,p.Aperture);
                if (d > look.Radius*look.Radius) continue;
                if (count == candidates.Length)
                {
                    System.Array.Resize(ref candidates,count*2);
                    System.Array.Resize(ref ranks,count*2);
                }
                candidates[count] = p;
                ranks[count++] = observer.TargetScore(p,d);
            }
            // The best target in sight by score; failing one, the nearest enemy in sight.
            target = FirstVisible(look,count,5);
            if (target == null && count > 0)
            {
                for (int i = 0; i < count; ++i) ranks[i] = DistanceSquared(look.Eye,candidates[i].Aperture);
                other = FirstVisible(look,count,3);
            }
            observer.Acquire(target,Ticks);
            if (casualty!=null || fallen!=null)
            {
                var person=casualty??fallen;
                Vector2? returnTo=null;
                if (s.Role==Role.Medic && person.Health is Condition.Unable or Condition.Dead)
                {
                    var f=Of(s.Side);
                    var care=f.Depot;
                    float best=float.MaxValue;
                    foreach (var clinic in f.Sites)
                    {
                        if (clinic.Lost || clinic.Capture>0 || clinic.Type!=Works.Clinic) continue;
                        float distance=DistanceSquared(person.Position,clinic.Position);
                        if (distance<best) { best=distance; care=clinic; }
                    }
                    var offset=(person.Position-care.Position).normalized*(care.Plan.Radius+2);
                    if (!care.Lost && Map.Routes.Nearest(care.Position+offset,Travel.Foot,out var entry,6)) returnTo=entry;
                }
                observer.Assist(Map,person,returnTo,Ticks);
            }
            other = target ?? other;
            if (other == null) return;
            string source = observer.ReportName;
            var report = new Sighting(other.Key,Ticks,source,
                other.Position,other.Facing,other.Team.Role);
            observer.See(report);
            if (Ticks < observer.NextBroadcast) return;
            observer.NextBroadcast = Ticks + 64 + observer.Key%17;
            (s.Side > 0 ? outbound : inland).Share(observer,report,Supported(s));
        }

        void StepSection(Section s, Radio radio)
        {
            if (s.Isolated || s.Safe || s.Wiped) return;
            var f = Of(s.Side);
            bool digging = s.Role == Role.Mole && s.Work?.Type == Works.Trench && !s.Leader.Walking && s.Work.Done > 0;
            if (s.Work?.Building!=null)
            {
                var job=s.Work;
                var house=job.Building;
                if (house.Side!=0 && house.Side!=s.Side && job.Away(s.Position)<=job.Reach+3)
                {
                    CancelJob(job,false);
                    s.Response="Enemy inside "+house.Name;
                    radio.Report(s,Supported(s));
                }
            }
            if (s.Work?.Building!=null)
            {
                var job=s.Work;
                bool wasPaused=job.ResumeAt>Ticks;
                foreach (var member in s.People)
                    if (member.Mobile && (member.UnderFire(Ticks) || member.Strain>.12f))
                    {
                        job.ResumeAt=Ticks+80;
                        break;
                    }
                if (job.ResumeAt>Ticks)
                {
                    job.Workers=0;
                    foreach (var member in s.People)
                        if (member.Duty==Duty.Working) member.Duty=member.Inside?Duty.Holding:Duty.Waiting;
                    if (!wasPaused)
                    {
                        s.Response="Work paused / taking shelter";
                        radio.Report(s,Supported(s));
                    }
                }
            }
            March(s);
            foreach (var person in s.People)
            {
                if (person.Health==Condition.Dead) continue;
                if (person.NextCheck <= Ticks)
                {
                    long t0 = Costs != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    Observe(person);
                    if (Costs != null) Costs[5] += System.Diagnostics.Stopwatch.GetTimestamp()-t0;
                    // Someone already engaging looks round less often; the shot
                    // itself checks the target is still in sight.
                    person.NextCheck = Ticks+(person.Target != null ? 12 : 6);
                }
                // Base aid reaches the hurt only out of the fight: not under fire
                // and not at a base being overrun.
                if (person.Health is Condition.Injured or Condition.Unable && !person.UnderFire(Ticks))
                {
                    float seconds=Parked(s.Side,Role.Ambulance,person.Position)?6:float.PositiveInfinity;
                    foreach (var site in f.Sites)
                    {
                        if (site.Lost || site.Capture>0 || site.Type is Works.Relay or Works.Depot or Works.Bunkhouse) continue;
                        bool main=site==f.Sites[0];
                        if (DistanceSquared(person.Position,site.Position) >= (main?19*19:16*16)) continue;
                        seconds=Mathf.Min(seconds,site.Type==Works.Clinic ? (site.Host==null?4:5) : main?5:12);
                    }
                    if (float.IsFinite(seconds)) person.ReceiveAid(Step/seconds);
                }
                if (!digging)
                {
                    long t0 = Costs != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    person.Step(Map,Ticks);
                    if (Costs != null) Costs[6] += System.Diagnostics.Stopwatch.GetTimestamp()-t0;
                }
            }
            if (s.Work != null && s.Leader.Mobile && !s.Leader.Walking) AdvanceWork(s);
            if (s.Leader.Stalled && !s.Leader.Walking && s.Response != "Held up: no way through")
            {
                s.Response = "Held up: no way through";
                radio.Report(s,Supported(s));
            }
            if (s.NextReport <= Ticks) radio.Report(s,Supported(s));
        }

        // Pace and cover on the march, from what the section's members can see
        // of each other: how far the furthest trails its station, and whether
        // anyone has an enemy in sight or is under fire, so half covers the other.
        void March(Section s)
        {
            s.Straggle = 0;
            s.Overwatch = false;
            if (!s.Stats.Human) return;
            s.Spacing=Mathf.Max(0,s.Spacing-Step/180);
            var leader = s.Leader;
            if (!leader.Walking || leader.Duty != Duty.Moving) return;
            int alert = 0, mobile = 0;
            foreach (var p in s.People)
            {
                if (!p.Mobile) continue;
                ++mobile;
                if (p != leader && p.Walking && p.LastOrder == leader.LastOrder)
                {
                    float behind = Vector2.Dot(leader.Position-p.Position,leader.Facing)-p.Station;
                    if (behind < 25) s.Straggle = Mathf.Max(s.Straggle,behind);
                }
                if ((p.Seen.HasValue && Ticks-p.Seen.Value.At < 60) || p.Strain > .3f) ++alert;
            }
            s.Overwatch = mobile >= 4 && alert > 0 && (s.Role == Role.Line || s.Role == Role.Guard);
            if (Ticks%70 == 0) s.Bound ^= 1;
        }

        // A section with nobody left alive (or a wrecked vehicle) frees its slot
        // and lets go of its work, so the job goes to someone else.
        void Reap()
        {
            if (Ticks%20 != 3) return;
            foreach (var f in sides)
                foreach (var s in Teams(f.Side))
                {
                    if (s.Wiped || s.Safe || s.Isolated) continue;
                    bool gone = true;
                    foreach (var p in s.People)
                        if (p.Health != Condition.Dead && (s.Stats.Human || p.Mobile)) { gone = false; break; }
                    if (!gone) continue;
                    s.Wiped = true;
                    --f.Count;
                    Leave(s);
                    s.Queue.Clear();
                    s.Response = s.Stats.Human ? "No survivors" : "Destroyed";
                    (s.Side>0?outbound:inland).Report(s,Supported(s));
                }
        }

        internal int LastCommandTick { get; private set; }

        void Command()
        {
            // Both radios have drained this tick. A scheduled review consumes
            // the same batch, so it never triggers a second planning pass.
            bool periodic=(Ticks-1)%100==0;
            if (!periodic && !ResidentDesk.ReviewPending) return;
            ResidentDesk.ReviewPending=false;
            LastCommandTick=Ticks;
            resident.Think(ResidentDesk,Ticks,planEconomy:periodic);
            foreach (var d in resident.Orders)
            {
                switch (d.Kind)
                {
                    case Directive.Build:
                        var spot = FindSite(Rival,d.Type,d.Point,d.Yaw,4);
                        string error = spot.HasValue ? Commission(Rival,d.Type,spot.Value,null,d.Yaw,nobody,false) : "No room";
                        resident.Placed(error == null,error != null && error.StartsWith("Need"));
                        break;
                    case Directive.Line:
                        // The staff try the line a few metres either side before
                        // reporting it can't go in (the company's works may be there).
                        error = Commission(Rival,d.Type,d.Point,d.Path,0,nobody,false);
                        var across = Vector2.Perpendicular(d.Path[d.Path.Count-1]-d.Path[0]).normalized;
                        for (int k = 1; k <= 8 && error != null && !error.StartsWith("Need"); ++k)
                        {
                            var shift = across*((k+1)/2*3.5f*(k%2 == 0 ? -1 : 1));
                            var moved = new List<Vector2>(d.Path.Count);
                            foreach (var p in d.Path) moved.Add(p+shift);
                            error = Commission(Rival,d.Type,moved[0],moved,0,nobody,false);
                        }
                        resident.Placed(error == null,error != null && error.StartsWith("Need"));
                        break;
                    case Directive.Recruit:
                        resident.PurchaseResult(d.Role,OrderUnit(Rival,d.Role),Ticks);
                        break;
                    case Directive.ExpandFleet:
                        resident.PurchaseResult(Role.Hauler,OrderUnit(Rival,Role.Hauler,true),Ticks);
                        break;
                    case Directive.Garrison:
                        red[d.Group].Standby = false;
                        Transmit(red[d.Group],Intent.Garrison,d.Point,d.Reason,null,Map.Structures[d.Building]);
                        break;
                    default:
                        red[d.Group].Standby = false;
                        Transmit(red[d.Group],Intent.Move,d.Point,d.Reason);
                        break;
                }
            }
        }

        // The other side's buildings show once one of a side's people has seen them.
        void Scout()
        {
            if (Ticks%20 != 11) return;
            foreach (var f in sides)
                foreach (var site in f.Sites)
                {
                    if (site.Reporting) continue;
                    var desk=Desk(-f.Side);
                    int index=f.Sites.IndexOf(site);
                    if (site.Seen && (site.Type!=Works.ForwardBase ||
                        desk.KnownBases.ContainsKey(index)!=site.Lost)) continue;
                    foreach (var p in people)
                    {
                        if (p.Team.Side == f.Side || !p.Mobile || p.Team.Safe || p.Team.Isolated) continue;
                        if (DistanceSquared(p.Position,site.Position) > 44*44) continue;
                        if (!Map.ClearView(p.Position,p.Team.Stats.Eye,site.Position,3.5f,null,null)) continue;
                        site.Reporting=true;
                        int at=Ticks;
                        var location=site.Position;
                        bool occupied=!site.Lost;
                        (p.Team.Side>0 ? outbound : inland).Send(p.Team,Supported(p.Team),() =>
                        {
                            site.Reporting=false;
                            site.Seen=true;
                            if (site.Type==Works.ForwardBase) desk.BaseReport(index,location,occupied,at);
                            desk.LogAt(Ticks,"Enemy "+site.Plan.Name.ToLowerInvariant()+" seen at "+Grid(location),true);
                        });
                        break;
                    }
                }
        }

        internal IReadOnlyList<Person> People => people;
        internal IReadOnlyList<Section> Sections(int side) => Teams(side);
        internal int Backlog => outbound.Backlog+inland.Backlog;
        internal Commander Resident => resident;
        // Time spent in each stage of the tick (motion, radio and orders, sections,
        // combat, upkeep), for the benchmark only; null unless it asks.
        internal long[] Costs;
        long stamp;
        void Stamp(int stage)
        {
            if (Costs == null) return;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (stage >= 0) Costs[stage] += now-stamp;
            stamp = now;
        }

        // A sampled digest of world and command state, not a replay snapshot.
        internal ulong StateHash()
        {
            ulong h = 14695981039346656037;
            void Mix(int v) { h = (h ^ (uint)v) * 1099511628211; }
            void Real(float v) => Mix(System.BitConverter.SingleToInt32Bits(v));
            Mix(Ticks); Mix(Winner); Mix((int)seed);
            foreach (var f in sides)
            {
                Real(f.Supplies); Mix(f.Personnel); Mix(f.Count); Mix(f.Works.Count); Mix(f.Sites.Count);
                Mix(f.Reserved); Mix(f.Inbound.Deliveries); Mix(f.Inbound.Fleet); Mix(f.Inbound.Remaining);
                foreach (var job in f.Queue)
                {
                    Mix((int)job.Role); Mix(job.Left); Mix(job.Cost); Mix(f.Sites.IndexOf(job.Source));
                }
                foreach (var w in f.Works) Real(w.Done);
                foreach (var site in f.Sites)
                {
                    Real(site.Capture); Mix(site.Lost ? 1 : 0); Mix(site.Ammo);
                    if (site.Run==null) continue;
                    Mix(site.Run.Cargo); Mix((int)site.Run.State); Real(site.Run.Position.x); Real(site.Run.Position.y);
                }
                var post=Desk(f.Side);
                Mix(post.Fatalities);
                foreach (var c in post.Contacts.Values) { Mix(c.Key); Mix(c.At); Real(c.Position.x); Real(c.Position.y); }
                foreach (var g in post.Units) { Mix(g.Issued); Mix(g.Acknowledged); Mix(g.ReportedAt); Mix(g.Garrison); }
                foreach (var s in Teams(f.Side)) { Mix(s.Reserve); Real(s.Spacing); Mix(s.NextAreaEvent); }
            }
            foreach (var b in Structures) { Real(b.Integrity); Real(b.PendingDamage); Mix(b.Inside); Mix(b.Fortification); }
            foreach (var p in people)
            {
                Real(p.Position.x); Real(p.Position.y); Real(p.Facing.x); Real(p.Facing.y);
                Mix((int)p.Health); Mix((int)p.Duty); Real(p.Strain); Mix(p.Grenades); Mix(p.LastOrder);
                Mix(p.Ammo); Mix(p.Injuries); Mix(p.Bleeding); Mix(p.Helper?.Key??-1); Mix(p.Recovered?1:0);
            }
            Mix(Headquarters.Contacts.Count); Mix(ResidentDesk.Contacts.Count);
            Mix(Map.Routes.Revision); Mix(shots.Count); Mix(live.Count);
            return h;
        }

        public void Tick()
        {
            if (Winner != 0) return;
            ++Ticks;
            Map.Routes.NewTick();
            Stamp(-1);
            PrepareMotion();
            Stamp(0);
            outbound.Advance(Ticks);
            inland.Advance(Ticks);
            Command();
            Stamp(1);
            foreach (var s in blue) StepSection(s,outbound);
            foreach (var s in red) StepSection(s,inland);
            ResolveBodies();
            Stamp(2);
            CombatStep();
            Stamp(3);
            Siege();
            Dispatch(Company);
            Dispatch(Rival);
            ClearSites(Company);
            ClearSites(Rival);
            ReceiveDeliveries(Company);
            ReceiveDeliveries(Rival);
            Bastions();
            Reap();
            Scout();
            Stamp(4);
        }
    }
}
