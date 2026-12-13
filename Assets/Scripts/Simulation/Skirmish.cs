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

        public Skirmish(Vale layout)
        {
            Map = new Battlefield(layout);
            var camp = layout.home;
            var other = Battlefield.Mirror(camp);
            Company = new Force(1,camp,"FOB Alder",-17);
            Rival = new Force(-1,other,"FOB Thorn",163);
            resident = new Commander(Rival,Company.Sites,layout.relays,Map.Structures);
            outbound = new Radio(Headquarters,camp);
            inland = new Radio(ResidentDesk,other);
            foreach (var f in new[]{ Company, Rival })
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
            var team = new Section(teams.Count,side,role,call,at,party,Map,people.Count);
            team.Radio = f.NetworkTier;
            ++f.Count;
            teams.Add(team);
            people.AddRange(team.People);
            if (team.Stats.Travel==Travel.Wheel) vehicles.Add(team.Leader);
            desk.Register(team,side>0 ? f.Count : 0);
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
                if (site.Lost || site.Type != Works.ForwardBase) continue;
                float reach = i == 0 ? 40 : site.Run != null && site.Run.Linked ? 52 : 0;
                if (reach > 0 && DistanceSquared(site.Position,s.Position) < reach*reach) return true;
            }
            return false;
        }

        void Observe(Person observer)
        {
            var s = observer.Team;
            if (!observer.Mobile || s.Isolated) return;
            bool air = s.Stats.Travel == Travel.Air;
            // At a window people see further over the walls and fences around them.
            var window = observer.Inside ? observer.Building : null;
            float radius = (air ? 52 : s.Role == Role.Scout ? 41 : 33) + (window != null ? 8+4*window.Fortification+2.4f*window.Floor : 0);
            var eye = window != null ? window.Window(observer.Post) : observer.Position;
            float closest = radius*radius, closestFriend = 16*16;
            Person other = null, casualty = null;
            foreach (var p in people)
            {
                if (p == observer || p.Team.Safe || p.Team.Isolated) continue;
                bool friendly = p.Team.Side == s.Side;
                if (friendly)
                {
                    if (!s.Stats.Human || s.Party >= 0 || p.Helper != null || p.Inside || window != null) continue;
                    bool medic = s.Role == Role.Medic && (p.Health == Condition.Injured || p.Health == Condition.Unable);
                    bool buddy = p.Health == Condition.Unable &&
                        (s == p.Team || p.Team.Party >= 0 || observer.Temper == Disposition.Kind);
                    if (!medic && !buddy) continue;
                }
                else if (!p.Mobile) continue;
                // Someone behind a window shows only a head and a muzzle.
                var target = p.Inside ? p.Building.Window(p.Post) : p.Position;
                var delta = target-eye;
                float d = delta.sqrMagnitude;
                if (d > (friendly ? closestFriend : closest)) continue;
                if (p.Inside && d > radius*radius*.38f) continue;
                if (!air && !friendly && d > 7*7 && Vector2.Dot(observer.Facing,delta.normalized) < -.18f)
                    continue;
                if (!Map.ClearView(eye,s.Stats.Eye+(window?.Floor ?? 0),target,p.Team.Stats.Eye+(p.Inside ? p.Building.Floor : 0),
                        window,p.Inside ? p.Building : null)) continue;
                if (friendly) { closestFriend = d; casualty = p; }
                else { closest = d; other = p; }
            }
            if (casualty != null) observer.Assist(Map,casualty);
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
            if (s.Isolated || s.Safe) return;
            var f = Of(s.Side);
            bool digging = s.Role == Role.Mole && s.Work?.Type == Works.Trench && !s.Leader.Walking && s.Work.Done > 0;
            foreach (var person in s.People)
            {
                if (person.NextCheck <= Ticks)
                {
                    Observe(person);
                    person.NextCheck = Ticks+6;
                }
                if (person.Health != Condition.Fit)
                {
                    if (!f.Sites[0].Lost && DistanceSquared(person.Position,f.Yard) < 19*19) person.ReceiveAid(Step/5);
                    else
                        foreach (var site in f.Sites)
                            if (!site.Lost && DistanceSquared(person.Position,site.Position) < 16*16)
                                person.ReceiveAid(Step/(site.Type==Works.Clinic?5:12));
                }
                if (!digging) person.Step(Map,Ticks);
            }
            if (s.Work != null && s.Leader.Mobile && !s.Leader.Walking) AdvanceWork(s);
            if (s.NextReport <= Ticks) radio.Report(s,Supported(s));
        }

        // The resident commander's plan for the next few seconds, carried out
        // through the same orders, placements and purchases the player uses.
        void Command()
        {
            resident.Think(ResidentDesk,Ticks);
            foreach (var d in resident.Orders)
            {
                switch (d.Kind)
                {
                    case Directive.Build:
                        var spot = FindSite(Rival,d.Type,d.Point,d.Yaw,4);
                        if (spot.HasValue) Commission(Rival,d.Type,spot.Value,null,d.Yaw,nobody,false);
                        break;
                    case Directive.Line:
                        Commission(Rival,d.Type,d.Point,d.Path,0,nobody,false);
                        break;
                    case Directive.Recruit:
                        Deploy(Rival,d.Role,out _);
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
            foreach (var f in new[]{ Company, Rival })
                foreach (var site in f.Sites)
                {
                    if (site.Seen) continue;
                    foreach (var p in people)
                    {
                        if (p.Team.Side == f.Side || !p.Mobile || p.Team.Safe || p.Team.Isolated) continue;
                        if (DistanceSquared(p.Position,site.Position) > 44*44) continue;
                        if (!Map.ClearView(p.Position,p.Team.Stats.Eye,site.Position,3.5f,null,null)) continue;
                        site.Seen = true;
                        Desk(-f.Side).LogAt(Ticks,"Enemy "+site.Plan.Name.ToLowerInvariant()+" seen at "+Grid(site.Position),true);
                        break;
                    }
                }
        }

        public void Tick()
        {
            if (Winner != 0) return;
            ++Ticks;
            PrepareMotion();
            outbound.Advance(Ticks);
            inland.Advance(Ticks);
            if (Ticks%100 == 1) Command();
            foreach (var s in blue) StepSection(s,outbound);
            foreach (var s in red) StepSection(s,inland);
            Siege();
            Dispatch(Company);
            Dispatch(Rival);
            ReceiveDeliveries(Company);
            ReceiveDeliveries(Rival);
            Bastions();
            Scout();
        }
    }
}
