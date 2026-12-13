using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        public const float Step = .05f;
        public const int Limit = 540;
        public readonly Battlefield Map;
        public readonly CommandPost Headquarters = new CommandPost();
        public readonly SearchSite[] Search;
        public readonly List<Site> Sites = new List<Site>();
        public readonly List<Assignment> WorksInProgress = new List<Assignment>();
        public IReadOnlyList<Group> Groups => Headquarters.Units;
        public float Supplies { get; private set; } = 100;
        public int Ticks { get; private set; }
        public float Seconds => Ticks * Step;
        public int Winner { get; private set; }
        int operationTick = -1;
        public bool Started => operationTick>=0;
        public float MissionTime => Started ? (Ticks-operationTick)*Step : 0;
        public event System.Action<string> Notice;

        internal readonly CommandPost ResidentDesk = new CommandPost();
        public IReadOnlyList<Dispatch> ResidentLog => Winner == 0 ? null : ResidentDesk.Log;
        readonly Commander resident;
        readonly Radio outbound, inland;
        readonly List<Section> blue = new List<Section>(), red = new List<Section>();
        readonly List<Person> people = new List<Person>();
        readonly Section[] lost = new Section[2];
        int reservedDrops;

        public Skirmish(Vale layout)
        {
            Map = new Battlefield(layout);
            var camp = layout.home;
            var other = Battlefield.Mirror(camp);
            var west = layout.relays[0];
            var east = layout.relays[2];
            var junction = layout.relays[1];
            Search = new[] { new SearchSite("Orchard",west), new SearchSite("Sawmill",east) };
            resident = new Commander(other,west,east,junction,Map.Structures);
            outbound = new Radio(Headquarters,camp);
            inland = new Radio(ResidentDesk,other);
            Inbound = new DeliverySchedule(camp);
            Add(1,Role.Engineer,NextCall(Role.Engineer),camp+new Vector2(12,1));
            Add(1,Role.Mole,NextCall(Role.Mole),camp+new Vector2(9,9));
            Add(1,Role.Mole,NextCall(Role.Mole),camp+new Vector2(18,-5));
            Headquarters.LogAt(0,"FOB Alder ready. All units standing by.");
        }

        public void StartOperation()
        {
            if (Started || Winner!=0) return;
            operationTick=Ticks;
            var west=Search[0].Position;
            var east=Search[1].Position;
            var junction=Map.Layout.relays[1];
            var other=Battlefield.Mirror(Map.Layout.home);
            lost[0]=MissingParty("Elder",west+new Vector2(-5,-3),0);
            lost[1]=MissingParty("Kestrel",east+new Vector2(-6,1),1);
            Add(-1,Role.Guard,  "Stone",east + new Vector2(33,12));
            Add(-1,Role.Line,   "Field",junction + new Vector2(27,-8));
            Add(-1,Role.Scout,  "Pine", junction + new Vector2(10,22));
            Add(-1,Role.Warden, "Elm",  other + new Vector2(-12,-9));
            Add(-1,Role.Medic,  "Rain", other + new Vector2(-15,10));
            Add(-1,Role.Line,   "Ash",  junction + new Vector2(23,23));
            Add(-1,Role.Kite,   "Haze", other + new Vector2(-17,7));
            Headquarters.LogAt(Ticks,"Low Water started. Locate both parties.");
        }

        Section MissingParty(string name,Vector2 at,int number)
        {
            var team=new Section(-1,1,Role.Engineer,name,at,number,Map,people.Count);
            people.AddRange(team.People);
            return team;
        }

        Section Add(int side, Role role, string call, Vector2 at, int party = -1)
        {
            var teams = side > 0 ? blue : red;
            var desk = side > 0 ? Headquarters : ResidentDesk;
            var team = new Section(teams.Count,side,role,call,at,party,Map,people.Count);
            if (side>0)
            {
                team.Radio=NetworkTier;
                ++Count;
            }
            teams.Add(team);
            people.AddRange(team.People);
            if (team.Stats.Travel==Travel.Wheel) vehicles.Add(team.Leader);
            desk.Register(team,side>0 ? Count : 0);
            desk.Units[team.Id].Radio = team.Radio;
            desk.Receive(new RollCall(team,Ticks),Ticks);
            team.NextReport=Ticks+4+team.Id%13;
            return team;
        }

        static float DistanceSquared(Vector2 a, Vector2 b) => (a-b).sqrMagnitude;

        bool Supported(Section s)
        {
            if (s.Side < 0) return DistanceSquared(s.Position,Map.Layout.relays[1]) < 38*38;
            foreach (var site in Sites)
                if (site.Run != null && site.Run.Linked && DistanceSquared(site.Position,s.Position) < 52*52) return true;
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
            Vector2 home = s.Side > 0 ? Map.Layout.home : Battlefield.Mirror(Map.Layout.home);
            bool digging = s.Work?.Type == Works.Trench && !s.Leader.Walking && s.Work.Elapsed > 0;
            foreach (var person in s.People)
            {
                if (Started && person.NextCheck <= Ticks)
                {
                    Observe(person);
                    person.NextCheck = Ticks+6;
                }
                if (person.Health != Condition.Fit)
                {
                    if (DistanceSquared(person.Position,home) < 19*19) person.ReceiveAid(Step/5);
                    else if (s.Side > 0)
                        foreach (var site in Sites)
                            if (DistanceSquared(person.Position,site.Position) < 16*16)
                                person.ReceiveAid(Step/(site.Type==Works.Clinic?5:12));
                }
                if (!digging) person.Step(Map,Ticks);
            }
            if (s.Work != null && s.Leader.Mobile && !s.Leader.Walking) AdvanceWork(s);
            if (s.NextReport <= Ticks) radio.Report(s,Supported(s));
        }

        void Parties()
        {
            foreach (var party in lost)
            {
                if (party.Isolated)
                {
                    Section escort = null;
                    foreach (var team in blue)
                    {
                        if (team.Party >= 0 || team.Stats.Travel == Travel.Air) continue;
                        foreach (var p in team.People)
                            if (p.Mobile && DistanceSquared(p.Position,party.Position) < 13*13 &&
                                Map.ClearView(p.Position,team.Stats.Eye,party.Position,party.Stats.Eye))
                            { escort = team; break; }
                        if (escort != null) break;
                    }
                    if (escort == null) continue;
                    party.Isolated = false;
                    party.Id=blue.Count;
                    party.Radio=NetworkTier;
                    blue.Add(party);
                    Headquarters.Register(party);
                    Groups[party.Id].Radio=NetworkTier;
                    party.Destination = RallyHome(party);
                    for (int i = 0; i < party.People.Length; ++i)
                        party.People[i].Accept(Map,party.Destination+party.Slot(i,party.Destination-party.Position),0);
                    foreach (var guide in escort.People) guide.Experience += 12;
                    outbound.Report(party,Supported(escort));
                }
                else if (!party.Safe)
                {
                    bool home = true;
                    foreach (var p in party.People)
                        if (DistanceSquared(p.Position,Map.Layout.home) > 15*15) home = false;
                    if (home)
                    {
                        party.Safe = true;
                        outbound.Report(party,true);
                    }
                }
                var record = Groups[party.Id];
                if (record.ReportedAt >= 0) Search[party.Party].Party = record;
            }
            if (Search[0].Home && Search[1].Home) Winner = 1;
            else if (MissionTime >= Limit) Winner = -1;
        }

        Vector2 RallyHome(Section crew) => Map.Layout.home + new Vector2(10,crew.Party == 0 ? 5 : -5);

        public void Tick()
        {
            if (Winner != 0) return;
            ++Ticks;
            PrepareMotion();
            outbound.Advance(Ticks);
            inland.Advance(Ticks);
            if (Started && (Ticks-operationTick)%100 == 1)
            {
                resident.Think(ResidentDesk,Ticks);
                foreach (var plan in resident.Orders)
                {
                    var hold = plan.Building >= 0 ? Map.Structures[plan.Building] : null;
                    Transmit(red[plan.Group],hold != null ? Intent.Garrison : Intent.Move,plan.Point,plan.Reason,null,hold);
                }
            }
            foreach (var s in blue) StepSection(s,outbound);
            foreach (var s in red) StepSection(s,inland);
            Siege();
            if (Started) Parties();
            ReceiveDeliveries();
        }
    }
}
