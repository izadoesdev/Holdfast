using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum MissingResource : byte { None, Supplies, Personnel }

    internal enum OrderPause : byte { None, UnderFire, Storm, Evading, Boarding, Target, Helping,
        Rearming, EngineOut, NoHelipad, HelipadBusy, NoStores, AirDefence, ArmorAhead, Regrouping, Supplies, Minefield, Outgunned, Watched, Guiding, Together, WayHome, RoadClosed, Breaking, Visibility, VehicleBusy }

    internal static class OrderPauses
    {
        internal static string Reason(this OrderPause reason) => reason switch
        {
            OrderPause.Regrouping => "Paused, regrouping",
            OrderPause.ArmorAhead => "Paused, enemy armour ahead",
            OrderPause.Together => "Waiting for the others",
            OrderPause.Guiding => "Paused, guiding a missile",
            OrderPause.Watched => "Paused, the way is covered by the enemy",
            OrderPause.Outgunned => "Paused, out of sight of a heavier gun",
            OrderPause.Breaking => "Running for cover from a heavier gun",
            OrderPause.Minefield => "Paused, minefield ahead",
            OrderPause.UnderFire => "Paused, under fire",
            OrderPause.Storm => "Paused, entrance under fire",
            OrderPause.RoadClosed => "Taking cover until the route is clear",
            OrderPause.Evading => "Taking cover",
            OrderPause.Boarding => "Paused, waiting to board",
            OrderPause.Target => "Paused, moving into range",
            OrderPause.Helping => "Paused, helping nearby",
            OrderPause.Visibility => Weather.FlightHold,
            OrderPause.Rearming => "Paused, rearming and refuelling",
            OrderPause.EngineOut => "Paused, engine needs repair",
            OrderPause.NoHelipad => "Paused, no helipad to rearm at",
            OrderPause.HelipadBusy => "Paused, helipad in use",
            OrderPause.NoStores => "Paused, the helipad has no fuel or ammunition left",
            OrderPause.Supplies => "Paused, waiting for supplies",
            OrderPause.AirDefence => "Paused, air defence at its post",
            OrderPause.WayHome => "Paused, enemy air defence on the way home",
            OrderPause.VehicleBusy => "Paused, the vehicle is in action",
            _ => null
        };
    }

    internal sealed partial class Section
    {
        // The pause belongs to the accepted order. Its replacement carries no old reason to wait.
        internal OrderPause PausedFor => Accepted.Pause;
        // Which way the order says to watch from the house they are in, or on their way to.
        internal Vector2 Watches(Structure house) => Garrison==house ? Accepted.Toward : default;
        // On the run from a gun they can't hurt, or out of its sight.
        internal bool Hiding => PausedFor is OrderPause.Breaking or OrderPause.Outgunned;
        // Out of ammunition, behind the last cover before the house they are to take.
        internal bool AwaitsRounds => PausedFor==OrderPause.Supplies && Accepted.Kind==Intent.Garrison && BrokenApproach.HasValue;
        internal bool Armed => Reserve>0 || System.Array.Exists(People,p=>p.Mobile && (p.Ammo>0 || p.HasTube || p.Grenades>0));
        // When one of them last saw or heard it drive.
        internal int GunNear=-Person.QuietTicks;
        // One reason can follow from another, with the same owner.
        // On the way under an order that says the same. Whoever stands still, or gets no farther, takes it as a new one.
        internal bool Carries(in OrderDetails order,Vector2 at,Vector2 arrival,bool run) =>
            Leader.Driver!=null && Leader.HasTeamOrder && Leader.TravelPending && !Leader.HeldUp && !Leader.Short &&
            order.Kind==Intent.Move && Accepted.Kind==order.Kind && Accepted.Purpose==order.Purpose && Accepted.Escort==order.Escort &&
            Accepted.Entry==order.Entry && Accepted.StepOff==order.StepOff && Work==null && order.Work==0 && order.Building==null &&
            (Leader.Asked-at).sqrMagnitude<.02f && run==(RunOrder==LastOrder) &&
            (arrival==default ? ArrivalOrder!=LastOrder : ArrivalOrder==LastOrder && Heading==arrival);

        // He only takes down the new number. Road, gear and turn go on, and so does whatever he was doing about being shot at.
        internal void CarryOn(in OrderDetails before,int was)
        {
            (Accepted.Pause,Accepted.ResumePurpose,Accepted.ResumeRun)=(before.Pause,before.ResumePurpose,before.ResumeRun);
            if (ArrivalOrder==was) ArrivalOrder=LastOrder;
            if (RunOrder==was) RunOrder=LastOrder;
            if (RiskOrder==was) RiskOrder=LastOrder;
            Leader.CarryOn(was,LastOrder);
        }

        internal bool PauseOrder(OrderPause reason,int tick,OrderPause after=OrderPause.None)
        {
            if (reason==OrderPause.None || AwaitingOrder(Field.Routes.Game.Desk(Side).Units[Id])) return false;
            // An actual interruption takes priority over waiting for the rear, for the others or for a missile on its way.
            if (PausedFor==reason) return true;
            if (PausedFor is not (OrderPause.None or OrderPause.Regrouping or OrderPause.Together or OrderPause.Guiding) && PausedFor!=after) return false;
            Accepted.Pause=reason;
            Respond(reason.Reason(),reason==OrderPause.Together ? OrderReply.Acknowledged : OrderReply.HeldUp);
            NextReport=tick;
            return true;
        }

        // The work goes on by itself after either.
        internal bool WorkPaused => PausedFor is OrderPause.UnderFire or OrderPause.Helping;

        internal bool ResumeOrder(OrderPause reason,int tick)
        {
            if (reason==OrderPause.None || PausedFor!=reason || AwaitingOrder(Field.Routes.Game.Desk(Side).Units[Id])) return false;
            Accepted.Pause=OrderPause.None;
            Respond(Accepted.Task==null ? "Resuming work" : "Resuming "+Accepted.Task,OrderReply.Acknowledged);
            NextReport=tick;
            return true;
        }
    }

    // Quotes, confirmations and automatic orders share the same shortage report.
    internal readonly struct OrderCheck
    {
        public readonly string Error;
        public readonly MissingResource Missing;
        // What he should know before he gives the order. It stands all the same.
        public readonly string Warning;
        public bool Shortage => Missing!=MissingResource.None;
        public bool Success => Error==null;

        public OrderCheck(string error,MissingResource missing=MissingResource.None,string warning=null)
        {
            Error=error;
            Missing=missing;
            Warning=warning;
        }

        internal OrderCheck Watched => new(Error,Missing,"Enemy tanks can see every way out of the base");

        public static OrderCheck Cost(Force f,int supplies,int staff=0)
        {
            int stock=supplies-(int)f.Supplies, people=staff-f.Personnel;
            if (stock>0) return new OrderCheck(stock==1 ? "Need 1 more supply" : $"Need {stock} more supplies",MissingResource.Supplies);
            if (people>0) return new OrderCheck(people==1 ? "Need 1 more person" : $"Need {people} more people",MissingResource.Personnel);
            return default;
        }
    }

    public sealed partial class Skirmish
    {
        public bool CanOrder(Group g) => g?.Side==Viewer && Orderable(g,allowDisabled:true);

        internal bool CanDirect(Group g) => g?.Side==Viewer && Orderable(g,allowDisabled:true,aboard:true);

        bool Registered(Group g) => OnRoster(g) && PlayerSide(g.Side);

        bool OnRoster(Group g) => g!=null && Rules.HasSide(g.Side) &&
            (uint)g.Id<Desk(g.Side).Units.Count && Desk(g.Side).Units[g.Id]==g;

        bool Orderable(Group g,bool allowDisabled=false,bool aboard=false) => Registered(g) && Able(g,allowDisabled,aboard);

        // Whoever gives the order, a player or a planner: what the unit itself can do. A squad aboard
        // a vehicle can be told where to go from there, and nothing else.
        bool Able(Group g,bool allowDisabled=false,bool aboard=false) => UnitError(g,allowDisabled,aboard)==null;

        internal string UnitError(Group g,bool allowDisabled=false,bool aboard=false)
        {
            if (Winner!=0) return "Battle ended";
            if (g==null || !g.Commandable || g.Party>=0) return "This unit can't take orders";
            if (!aboard && (g.Riding!=null || Team(g).Carrier!=null)) return "Dismount first";
            return !allowDisabled && Team(g).Leader.Crew.Disabled ? "Vehicle disabled" : null;
        }

        bool FieldUnit(Group g) => OnRoster(g) && Able(g);

        // Free to start a job where it stands.
        Section FieldCrew(Group g) => !g.Pending && !g.Busy && g.Boarding==null && g.Staffing==null ? CrewAtHand(g) : null;

        // Able to go on with one. What headquarters has sent since doesn't count until it is heard.
        Section CrewAtHand(Group g) => FieldUnit(g) && Team(g) is { Isolated:false, Work:null, Garrison:null } team ? team : null;

        public string Location(Vector2 at) => Location(at,Viewer);

        internal bool Protected(Site site) => Rules.ProtectedYards && site==Of(site.Side).Sites[0];

        // Approach the threatened edge of the yard. Its centre may be solid.
        internal Vector2 YardApproach(Group group,Site site)
        {
            var line=PositionFront(group.Side,site.Position);
            var goal=site.Position+line*(site.CaptureReach-3);
            return Map.Routes.NearestReachable(group.Position,goal,group.Stats.Travel,out var at,6) &&
                (at-site.Position).sqrMagnitude<site.CaptureReach*site.CaptureReach ? at : goal;
        }

        // Count only friendly reports and orders. An unobserved occupant cannot
        // change either the preview or the choice of the next house.
        internal List<BattleOrder> PlanGarrison(List<Group> selection,Structure house,out int outside)
        {
            var orders=new List<BattleOrder>(selection.Count);
            var foot=selection.FindAll(g=>g.Stats.Human && Able(g,aboard:true));
            var vehicles=selection.FindAll(g=>!g.Stats.Human);
            var free=new Dictionary<Structure,int>();
            int Room(Structure b)
            {
                if (free.TryGetValue(b,out int left)) return left;
                left=b.Capacity;
                foreach (var g in Desk(foot[0].Side).Units)
                {
                    if (g.Safe || foot.Contains(g)) continue;
                    if (g.Target==b.Id) left-=g.Present;
                    else if (g.Garrison==b.Id) left-=g.Held;
                }
                return free[b]=Mathf.Max(0,left);
            }
            outside=0;
            if (foot.Count>1 && house.CanAdapt && house.Service==null)
            {
                // Fill the clicked house first when a smaller squad can fit it.
                int seats=Room(house);
                int fit=foot.FindIndex(g=>g.Present<=seats);
                if (fit>0) (foot[0],foot[fit])=(foot[fit],foot[0]);
            }
            foreach (var g in foot)
            {
                var destination=house;
                if (foot.Count>1 && house.CanAdapt && house.Service==null && Room(house)<g.Present)
                {
                    const float adjacent=35;
                    float best=adjacent*adjacent;
                    foreach (var b in Structures)
                    {
                        float gap=(b.Center-house.Center).sqrMagnitude;
                        if (b==house || gap>best || !b.CanAdapt || b.Service!=null || Room(b)<g.Present ||
                            HeldByEnemy(b,g.Side) || !Map.Routes.Reachable(Departure(g),b.Door,Travel.Foot)) continue;
                        destination=b;
                        best=gap;
                    }
                }
                outside+=Mathf.Max(0,g.Present-Room(destination));
                free[destination]=Mathf.Max(0,Room(destination)-g.Present);
                orders.Add(new(Request.Garrison,g){House=destination});
            }
            if (foot.Count==0)
                foreach (var g in vehicles) orders.Add(new(Request.Move,g){Point=house.Door});
            else
                foreach (var p in SupportPlaces(vehicles,house.Center))
                    if (p.Refusal==null) orders.Add(new(Request.Move,p.Unit){Point=p.Point,Heading=(house.Center-p.Point).normalized});
            return orders;
        }

        static string KnownSiteName(Site site,int side) =>
            site!=null && site.SeenBy(side) ? site.Name : null;

        string Location(Vector2 at,int side,bool publicOnly=false)
        {
            foreach (var town in towns)
                if ((town.Center-at).sqrMagnitude<9*9) return town.Name;
            foreach (var f in sides)
                foreach (var site in f.Sites)
                    if ((site.Position-at).sqrMagnitude < 9*9 && KnownSiteName(site,side) is string name)
                        return publicOnly ? null : name;
            foreach (var b in Map.Structures)
            {
                if (b.Cleared || (b.Door-at).sqrMagnitude>=2.5f && !b.Contains(at)) continue;
                if (!publicOnly) return b.Name;
                if (b.BuiltBy!=0) return null;
                // Ordinary houses have a grid suffix. Only a unique public name survives the cut.
                string label=b.Name.EndsWith(" "+Map.Size.Grid(b.Center),System.StringComparison.Ordinal) ? b.Plan?.label : b.Name;
                if (string.IsNullOrEmpty(label)) return null;
                foreach (var other in Map.Structures)
                    if (other!=b && other.BuiltBy==0 && (other.Name==label || other.Plan?.label==label)) return null;
                return "the "+label;
            }
            foreach (var town in towns)
            {
                int block=town.BlockAt(at);
                if (block<0) continue;
                if (publicOnly) return town.Name;
                // Cards ask for this every frame.
                int key=town.Index*Town.BlockCount+block;
                if (!streetPlaces.TryGetValue(key,out string words)) streetPlaces[key]=words=town.Name+" / "+town.BlockName(block);
                return words;
            }
            return publicOnly ? null : OpenPlace(at);
        }

        // Open ground is told from the nearest town, and a deck out there as the bridge it is.
        [LanLocal("Cached words for places")] readonly Dictionary<int,string> openPlaces=new(), streetPlaces=new();
        internal bool FromTown(string place) => openPlaces.ContainsValue(place);
        string OpenPlace(Vector2 at)
        {
            Town near=null;
            float best=float.PositiveInfinity;
            foreach (var town in towns)
                if ((town.Center-at).sqrMagnitude<best) (near,best)=(town,(town.Center-at).sqrMagnitude);
            if (near==null) return Map.Size.Grid(at);
            bool deck=Map.Bridge(at);
            int way=Group.Octant(at-near.Center), key=(near.Index*Group.Octants+way)*2+(deck?1:0);
            if (!openPlaces.TryGetValue(key,out string words))
                openPlaces[key]=words=(deck ? "bridge " : "")+Group.Compass[way]+" of "+near.Name;
            return words;
        }

        // The nearest other street of the same town that isn't known to be held by this side's own people.
        (Vector2 at,string name)? OpenStreet(Section s,Vector2 at)
        {
            foreach (var town in towns)
            {
                int here=town.BlockAt(at);
                if (here<0) continue;
                var known=town.Reported(s.Side,Ticks);
                (Vector2 at,string name)? street=null;
                float best=float.PositiveInfinity;
                for (int b=0;b<Town.BlockCount;b++)
                {
                    var center=town.BlockCenter(b);
                    float gap=(center-at).sqrMagnitude;
                    if (b==here || known.Block(b)?.Owner==s.Alliance || gap>=best) continue;
                    best=gap;
                    street=(center,town.Name+" / "+town.BlockName(b));
                }
                return street;
            }
            return null;
        }

        internal Vector2 MoveGoal(Vector2 at) => Map.Size.Clamp(at,1.5f);

        internal string MoveError(Profile stats,Vector2 at) =>
            stats.Helicopter || Map.PassableGoal(at,stats.Travel) ? null : "That place is blocked. Pick open ground";

        // A point off the map means its edge; open water is refused.
        public bool Move(Group g, Vector2 at, bool run=false, Vector2 arrival=default) =>
            Registered(g) && Move(g,at,run,arrival,null);

        bool Move(Group g,Vector2 at,bool run,Vector2 arrival,StaffRequest staffing)
        {
            ForgetLegs(g);
            return MoveOrder(g,at,run,arrival,staffing)==null;
        }

        string MoveOrder(Group g,Vector2 at,bool run,Vector2 arrival,StaffRequest staffing,int escort=0,Vector2 entry=default,
            bool attack=false,bool pickup=false)
        {
            if (UnitError(g,aboard:true) is string error) return error;
            at = MoveGoal(at);
            if (g.Stats.Helicopter) at=Helicopters.FlightGoal(g,at,out _);
            else if (MoveError(g.Stats,at) is string refusal) return refusal;
            // People run there, vehicles drive there backwards.
            var team=Team(g);
            run=!g.Stats.Helicopter && (run || team.Tempo==Tempo.Fast);
            arrival=arrival.normalized;
            // Replacing an identical order puts it at the back of the radio queue.
            // Once delivered, allow a retry even if the reply is still in flight.
            if (staffing==null && team.Drop==null && team.Departure==null && team.AwaitingOrder(g) && g.PendingMove is { } move &&
                g.Destination.Equals(at) && move.run==run && move.heading.Equals(arrival) && g.Details.Escort==escort &&
                g.Details.Entry.Equals(entry) && g.Staffing==null && g.Supply==null)
                return null;
            Transmit(team,Intent.Move,at,attack ? "Attack" : !run ? "Move" : g.Stats.Human ? "Run" : "Reverse",run:run,arrival:arrival,
                staffing:staffing,escort:escort,purpose:attack ? MovePurpose.Attack : run && g.Stats.Human ? MovePurpose.Other : MovePurpose.Direct,approach:(default,entry,false),pickup:pickup,
                // Whoever sits at the wheel needs no radio.
                told:team.Leader.AtGunControls);
            if (staffing==null && (pickup || team.Departure==null)) g.PendingMove=(run,arrival);
            return null;
        }

        // Get him. Of the squads that are sent, the one that would be done with him first: one of them goes, drags him into cover and
        // treats him, the others cover. Whoever is too far off or on the move closes up first. An ambulance drives up beside him.
        internal string AidOrder(List<Group> teams,Group target,int member,out int sent)
        {
            sent=0;
            if (!OnRoster(target)) return BattleOrder.Stale;
            if (Neediest(target,member) is not Person wounded) return "Nobody there is wounded";
            string refusal=null;
            foreach (var g in teams)
            {
                if (UnitError(g) is string error) { refusal??=error; continue; }
                if (g.Role==Role.Ambulance)
                {
                    string blocked=wounded.BesideFor(Team(g).Leader) is Vector2 stop ? MoveOrder(g,stop,false,default,null) : "It can't get to him";
                    if (blocked!=null) { refusal??=blocked; continue; }
                    ++sent;
                    LeaveAssault(g);
                }
            }
            if (SoonestSquad(teams,wounded) is not Group squad) return sent>0 ? null : refusal ?? "Nobody here can carry him";
            var team=Team(squad);
            bool near=System.Array.Exists(team.People,p=>p!=wounded && p.Mobile && p.CanGoTo(wounded) && DistanceSquared(p.Position,wounded.Position)<=LocalReach*LocalReach);
            // On the march they stop for him. In a house, or on the way into one, the others stay at it.
            if (!near || team.Garrison==null && (squad.Pending || squad.EnRoute))
            {
                // Sent on to another while still on the way to one, they keep what the first walk broke off.
                var back=squad.Issued==team.FetchWalk ? team.FetchBack : BrokenOff(squad,team);
                if (MoveOrder(squad,near ? team.Position : wounded.StopShort(team.Position),!near,default,null) is string halted) return halted;
                (team.FetchBack,team.FetchWalk)=(back,squad.Issued);
            }
            team.GoFetch(wounded,squad.Issued);
            LeaveAssault(squad);
            ++sent;
            return null;
        }

        // The march, or the house they hold or are on their way into, that a walk to a wounded man takes them from.
        PassengerDeparture BrokenOff(Group squad,Section team)
        {
            // Pulled out of a storm, they don't walk on into it by themselves with the attack called off.
            if (squad.Order==Intent.Hold || squad.Assault is { } attack && (attack.Runners==squad || attack.Follower==squad)) return null;
            if (squad.Order==Intent.Move && squad.Purpose!=MovePurpose.Board && (squad.Pending || squad.EnRoute))
            {
                var (run,arrival)=squad.PendingMove ?? default;
                return new PassengerDeparture { Point=squad.Destination, Arrival=arrival, Run=run, Text=squad.Details.Task,
                    Purpose=squad.Purpose, Escort=squad.Details.Escort, Entry=squad.Details.Entry };
            }
            var house=squad.Order==Intent.Garrison && squad.Details.Building is int id ? Map.Structures[id] : team.Garrison;
            return house==null ? null : new PassengerDeparture { House=house, Purpose=squad.Purpose, Arrival=team.Watches(house) };
        }

        // Done with the wounded man, they take that up again. A newer order stands instead.
        internal void GoBack(Section team)
        {
            var record=Desk(team.Side).Units[team.Id];
            var back=team.FetchBack;
            team.FetchBack=null;
            if (record.Issued!=team.FetchWalk || UnitError(record)!=null) return;
            if (back.House is { } house)
            {
                if (house.Holdable) HoldPosition(team,house,purpose:back.Purpose,toward:back.Arrival);
                return;
            }
            Transmit(team,Intent.Move,back.Point,back.Text,run:back.Run,arrival:back.Arrival,purpose:back.Purpose,escort:back.Escort,
                approach:(default,back.Entry,false));
            record.PendingMove=(back.Run,back.Arrival);
        }

        // The one meant, or whoever of the squad needs help first.
        Person Neediest(Group target,int member)
        {
            Person wounded=null;
            foreach (var p in Team(target).People)
                if ((member<0 || p.Slot==member) && p.Health is Condition.Unable or Condition.Injured && p.Grounded && !p.Aboard && !p.Recovered && !p.Team.Safe &&
                    (wounded==null || p.Health==Condition.Unable && (wounded.Health!=Condition.Unable || p.AidLeft<wounded.AidLeft)))
                    wounded=p;
            return wounded;
        }

        // The squad that would be done with him first.
        Group SoonestSquad(List<Group> teams,Person wounded)
        {
            Group squad=null;
            float least=float.PositiveInfinity;
            foreach (var g in teams)
            {
                if (!g.Stats.Human || g.Stats.Unarmed || UnitError(g)!=null) continue;
                foreach (var p in Team(g).People)
                    if (p!=wounded && p.Mobile && p.TimeToHelp(wounded) is var time && time<least) (least,squad)=(time,g);
            }
            return squad;
        }

        // Whether whoever this order would send to him wouldn't go by himself, for the sign at the pointer: his own price for the road he
        // would take, against the guns his side has on its map. It changes nothing in the battle.
        sealed class AidLook
        {
            internal Group Target;
            internal int Member, Review;
            internal bool Dear, Begun;
            internal readonly List<Group> Teams=new();
            internal Person Wounded;
            // Who still has to be asked, whether his road is known, and the road.
            internal readonly List<(Group unit,Person who)> Goers=new();
            internal KnownFire Fire;
            internal Vector2 From, To;
            internal bool Planned;
            internal readonly List<Vector2> Road=new();
        }
        [LanLocal("The wounded man one player points at")] readonly AidLook aiding=new();

        // Asked anew for every picture, with nobody when the pointer is on no wounded man. The answer comes a few pictures after he is first
        // asked about, and then it is looked at twice a second.
        internal bool AidDanger(List<Group> teams,Group target,int member)
        {
            var look=aiding;
            bool same=look.Target==target && look.Member==member && look.Teams.Count==teams.Count;
            for (int i=0;same && i<teams.Count;i++) same=look.Teams[i]==teams[i];
            if (!same)
            {
                (look.Target,look.Member,look.Review,look.Dear,look.Begun)=(target,member,Ticks,false,false);
                look.Teams.Clear();
                look.Teams.AddRange(teams);
            }
            return look.Dear;
        }

        // The same work in every picture as for the way into a house, and before the other ways. False while it goes on.
        bool LookForAid()
        {
            var look=aiding;
            if (look.Target==null || !look.Begun && Ticks<look.Review) return true;
            sought=default;
            if (!look.Begun)
            {
                (look.Begun,look.Fire)=(true,null);
                look.Goers.Clear();
                look.Wounded=OnRoster(look.Target) ? Neediest(look.Target,look.Member) : null;
                if (look.Wounded==null) return Settle(false);
                foreach (var g in look.Teams) if (g.Role==Role.Ambulance && UnitError(g)==null) look.Goers.Add((g,Team(g).Leader));
                if (SoonestSquad(look.Teams,look.Wounded) is Group squad && Team(squad).Soonest(look.Wounded,Ticks) is Person helper &&
                    !(helper.Inside && look.Wounded.Inside && helper.CanGoTo(look.Wounded))) look.Goers.Add((squad,helper));
            }
            for (int work=4*WayWork;look.Goers.Count>0;look.Goers.RemoveAt(0),look.Fire=null)
            {
                var (unit,who)=look.Goers[0];
                bool resume=look.Fire!=null;
                if (!resume)
                {
                    look.Planned=false;
                    look.From=who.Position;
                    look.To=look.Wounded.PlaceFor(who);
                    if (unit.Stats.Human) who.TimeToAid(look.Wounded,(look.To-who.Position).sqrMagnitude,out look.From);
                    var seen=unit.Stats.Human ? default : unit.Reports[0];
                    look.Fire=DrawnFire(unit.Side).For(unit.Stats,unit.Equipment,seen.Injuries,seen.Crew.CabHits,default,look.From,look.To,unit:unit.Id);
                    if (look.Fire==null) continue;
                    if (!unit.Stats.Human)
                    {
                        if (look.Wounded.BesideFor(who,look.Fire.Watches) is not Vector2 stop) continue;
                        look.To=stop;
                    }
                }
                if (!look.Planned)
                {
                    if (work<=0) return false;
                    var found=Map.Routes.PlanShown(look.From,look.To,unit.Stats.Travel,look.Road,false,look.Fire,unit.Stats.VehicleFor(unit.Equipment),resume,ref work);
                    if (!found.HasValue) return false;
                    if (found==false) look.Road.Add(look.To);
                    look.Planned=true;
                }
                look.Fire.Allow(Mathf.Max(1,work/Routes.SightCost));
                int traced=look.Fire.Traced;
                bool dear=who.KnownRisk(look.Wounded,look.From,look.To,look.Fire,look.Road)>=1, told=!look.Fire.Short;
                work-=Routes.SightCost*(look.Fire.Traced-traced);
                look.Fire.Allow(-1);
                if (dear) return Settle(true);
                if (!told) return false;
            }
            return Settle(false);

            bool Settle(bool dear)
            {
                (look.Dear,look.Begun,look.Fire,look.Review)=(dear,false,null,Ticks+Production.TicksPerSecond/2);
                return true;
            }
        }

        // Choose from the last reports of the unit and of its side and from what it sees now. An unseen shooter
        // must not give away a bearing just because the player orders a retreat.
        internal string Withdraw(Group g)
        {
            if (UnitError(g) is string unable) return unable;
            // Out of the fight means home for a helicopter: to its pad, or beside the headquarters without one.
            if (g.Stats.Helicopter)
            {
                var way=Choose(g,g.Position,null,null,null,FlightAct.Return,false,null);
                return way.Refusal ?? FlyOrder(g,FlightAct.Return,way.At,way.Walk,null,null,false,0);
            }
            bool human=g.Stats.Human;
            var team=Team(g);
            if (g.Pending && g.Purpose==MovePurpose.Withdraw) return null;
            var origin=g.Garrison>=0 ? Structures[g.Garrison].Door : g.Position;
            var home=team.Company.Sites[0].Position;
            Vector2 away=home-origin;
            float homeDistance2=away.sqrMagnitude;
            float nearest=float.PositiveInfinity;
            var enemies=new List<Vector2>();
            foreach (var report in g.Reports)
            {
                Watch(report.Direct);
                Watch(report.Shared);
            }
            foreach (var seen in Desk(g.Side).Contacts.Values)
                if ((seen.Position-origin).sqrMagnitude<homeDistance2) Watch(seen); // With nobody nearer than home, they go home.
            // Whoever is in plain sight needs no report first.
            foreach (var p in GroundContacts(g.Side))
                if (p.Mobile && !p.Team.Isolated && (p.Position-origin).sqrMagnitude<homeDistance2) Avoid(p.Position);
            void Watch(Sighting? contact)
            {
                if (contact is Sighting seen && seen.Located(Ticks) && !Desk(g.Side).Withdrawn(seen)) Avoid(seen.Position);
            }
            void Avoid(Vector2 enemy)
            {
                var delta=origin-enemy;
                float distance=delta.sqrMagnitude;
                if (distance<.01f) return;
                enemies.Add(enemy);
                if (distance>=nearest) return;
                nearest=distance;
                away=delta;
            }
            if (away.sqrMagnitude<.01f) return "Already at base";
            away.Normalize();
            var cross=Vector2.Perpendicular(away);
            var goal=origin;
            float best=float.NegativeInfinity;
            bool checkedHome=false;
            // Somewhere none of the known enemies sees a man on his feet, or the vehicle, comes first, near by or else farther back. After that
            // prefer a clear run, then a screened landing or another reachable street. Keep private hazards out of the shared navigation grid.
            bool hidden=false;
            bool Unseen(Vector2 to) => enemies.TrueForAll(enemy=>!Map.ClearSight(enemy,Laws.StandingEye,to,g.Stats.Eye,smoke:false));
            for (int far=32;far==32 || !hidden && far*far<homeDistance2;far+=30)
            for (int i=-2;i<=2;i++)
            {
                var bearing=(away+cross*(i*.65f)).normalized;
                for (int length=far;length>far-30;length-=10)
                {
                    Vector2 point;
                    if (nearest==float.PositiveInfinity && homeDistance2<length*length)
                    {
                        if (checkedHome) continue;
                        checkedHome=true;
                        point=home;
                    }
                    else point=MoveGoal(origin+bearing*length);
                    if (!Map.Routes.NearestReachable(origin,point,g.Stats.Travel,out var to,4) ||
                        !Map.PassableGoal(to,g.Stats.Travel) ||
                        !human && Taken(team,new Routes.Strip(to,-away,Routes.WreckSize(g)))) continue;
                    float score=Vector2.Dot(to-origin,away);
                    if (score<4) continue;
                    // Away from the nearest, but not up to the next one.
                    float clear=nearest;
                    foreach (var enemy in enemies) clear=Mathf.Min(clear,(to-enemy).sqrMagnitude);
                    if (clear<nearest) score-=Mathf.Sqrt(nearest)-Mathf.Sqrt(clear);
                    bool marked=false;
                    foreach (var field in team.Company.MarkedFields)
                        if (field.Threatens(human,g.Side) && Vector2.Dot(field.Point-origin,to-origin)>0 &&
                            Battlefield.DistanceToLine(field.Point,origin,to)<=Minefields.Radius+1) { marked=true; break; }
                    if (marked) continue;
                    if (Map.Routes.OpenSegment(origin,to,g.Stats.Travel)) score+=24;
                    if (human && (Person.Screens(Map,to,origin,g.Side) || Map.CutWeight(to)>Battlefield.TrenchBank)) score+=14;
                    if (hidden && score<=best) continue;
                    bool unseen=Unseen(to);
                    // Farther than this only for a place to hide.
                    if (!unseen && far>32 || (hidden==unseen ? score<=best : hidden)) continue;
                    (hidden,best,goal)=(unseen,score,to);
                }
            }
            if (goal==origin) return "No clear retreat route";
            // A vehicle backs its people up: it goes along and turns its front to the enemy.
            if (!human) return MoveOrder(g,goal,true,-away,null);
            Transmit(team,Intent.Move,goal,"Break contact",run:true,purpose:MovePurpose.Withdraw);
            return null;
        }

        internal static bool HasFireControl(Profile stats) => stats.DirectRange>0 || Profile.Battery(stats.Family);
        internal bool CanControlFire(Group g) => Orderable(g,allowDisabled:true) && HasFireControl(g.Stats);
        internal bool CanDirectFire(Group g) => CanControlFire(g) && !Profile.Battery(g.Role);

        internal bool CanHoldWeapon(Group g,VehicleMount mount) =>
            Orderable(g,allowDisabled:true) && g.Vehicle?.HasWeapon((int)mount)==true;

        internal bool WeaponHeld(Group g,VehicleMount mount) => CanHoldWeapon(g,mount) && Team(g).Leader.WeaponHeld(mount);

        // Resolve presses in order on both peers, independently of the unit's fire order.
        internal string ToggleWeapon(Group g,int mount,out bool held)
        {
            held=false;
            if ((uint)mount>byte.MaxValue || !CanHoldWeapon(g,(VehicleMount)mount)) return "This unit doesn't have that weapon";
            var hull=Team(g).Leader;
            hull.HeldWeapons^=1<<mount;
            held=hull.WeaponHeld((VehicleMount)mount);
            return null;
        }

        // Fire controls and stance take effect locally, route orders on receipt.
        static void CancelWatch(Section team,bool keepFire=false)
        {
            if (!keepFire) team.SuppressArea=null;
            foreach (var member in team.People) member.CancelWatch();
        }

        internal bool ShouldHoldFire(List<Group> selection)
        {
            if (selection==null) return false;
            foreach (var g in selection)
                if (CanControlFire(g) && !Team(g).HoldFire) return true;
            return false;
        }

        internal string DirectFire(List<Group> selection,int? key,bool hold,out int accepted,out string left,bool advance=false)
        {
            accepted=0;
            left=null;
            if (selection==null || selection.Count==0) return "Select an armed unit";
            Sighting? target=null;
            Person enemy=null;
            bool escorted=false, watch=false;
            if (key is int id)
            {
                enemy=ContactByKey(GroundContacts(selection[0].Side),id);
                if (enemy==null || !enemy.Mobile || enemy.Team.Isolated) return "Enemy no longer in sight";
                target=new Sighting(enemy,Ticks,"Fire order");
                escorted=selection.Exists(g=>Rank(g)<3 && CanDirectFire(g));
                watch=target.Value.Armored && !enemy.Airborne && !selection.Exists(g=>CanDirectFire(g) && Team(g).Hurts(target.Value));
            }
            Person opener=null;
            if (!hold)
                foreach (var g in selection)
                    if (opener==null && Registered(g) && Team(g).HoldFire) opener=System.Array.Find(Team(g).People,static p=>p.Mobile && p.InWait);
            foreach (var g in selection)
            {
                // Medics and mortars go on with their own work while others can attack.
                if (target.HasValue ? !CanDirectFire(g) || escorted && Rank(g)==3 : !CanControlFire(g)) continue;
                var team=Team(g);
                if (target is Sighting mark && (watch && g.Stats.Human ? PositionToWatch(g,team,enemy,advance) :
                    PositionForShot(g,team,enemy,mark,advance)) is string reason)
                {
                    // Why the one with the weapon for it can't go says more than that a rifle is none.
                    if (left==null || team.Hurts(mark)) left=reason;
                    continue;
                }
                bool waited=team.HoldFire;
                CancelWatch(team);
                team.DirectFire(Ticks,target,hold,advance);
                // As long as he would need to settle from scratch under fire.
                if (opener!=null && waited) (team.Opener,team.OpenBy)=(opener,Ticks+2*opener.ATWeapon.SettleTicks);
                if (watch)
                {
                    left=Section.NoWeaponForIt;
                    team.Respond(left,OrderReply.Acknowledged);
                    team.NextReport=Ticks;
                }
                ++accepted;
            }
            return accepted>0 ? null : left ?? (target.HasValue ? "No suitable weapon selected" : "Select an armed unit");
        }

        // Whether somebody can fire at him from where they are, or from another window if they may change it.
        // If not: who would, how far his weapon carries, and what a team that needs an observer lacks.
        bool ShotFromHere(Group g,Section team,Person enemy,in Sighting mark,bool move,out Person shooter,out float reach,out string lacks)
        {
            shooter=null;
            reach=0;
            lacks=null;
            foreach (var p in team.People)
            {
                // Down on the ground it can't fire. It takes off for that.
                if (team.Stats.Helicopter && !p.Airborne)
                {
                    if (p.Hurts(mark)) (shooter,reach)=(p,p.StationRange(mark.Armored,mark.Airborne));
                    continue;
                }
                float range=p.OrderRange(enemy);
                if (range<=0) continue;
                float d=DistanceSquared(p.Aperture,enemy.Aperture);
                if (p.WithinWeaponRange(mark.Vehicle,d,range*range) && (p.CanFireAt(enemy) || Person.InThrowRange(d)))
                {
                    if (team.Stats.SharedObserver)
                    {
                        if (MissileObserver(p,enemy)) return true;
                        lacks="No observer on target";
                        return false;
                    }
                    var look=new Look(p,Ticks,true);
                    Vector3? muzzle=null;
                    if (look.Spot(Map,enemy,enemy.Aperture,out bool blocked,this) && !blocked &&
                        !FriendlyBlocks(look,enemy,ref muzzle,out _,out _) &&
                        (g.Vehicle==null || p.Airborne || GunPosition(p,p.Position,p.Facing,DirectPoint(enemy),out _))) return true;
                    if (move && p.Inside && p.Building.Response(p,Map,(mark.Position,mark),reserveShot:true)>=0)
                        return true;
                }
                // Nobody crosses open ground to a vehicle his weapon can't hurt, for a grenade or a head in a hatch.
                if (range>reach && p.DirectWeapon(enemy.Team.Vehicle,airborne:enemy.Airborne)) { shooter=p; reach=range; }
            }
            return false;
        }

        // A local fire order leaves the route alone if anyone can take the shot, including from another window.
        string PositionForShot(Group g,Section team,Person enemy,Sighting mark,bool advance)
        {
            bool holding=g.Order==Intent.Hold || team.Holding;
            if (ShotFromHere(g,team,enemy,mark,advance && !holding,out var shooter,out float reach,out string lacks)) return null;
            if (lacks!=null) return lacks;
            if (shooter==null) return "No suitable weapon selected";
            if (!advance) return null;
            if (holding) return "Holding position · No clear shot";
            if (UnitError(g) is string error) return error;
            if (team.Stats.SharedObserver) return "No clear shot from here";
            // It flies there itself, and attacks in runs or from the hover as the weapon asks (GunRuns.cs).
            if (team.Stats.Helicopter)
            {
                var from=(shooter.Position-enemy.Position).normalized;
                if (from==default) from=-shooter.Facing;
                return MoveOrder(g,Map.Size.Clamp(enemy.Position+from*(reach-6),g.Vehicle.Airframe.Length*.5f),false,-from,null,attack:true);
            }

            if (FiringPosition(g,shooter,enemy,reach,out _,ordered:true) is not Vector2 spot) return "No reachable firing position";
            // One free shooter can step around a corner without dislodging the rest of the squad.
            if (g.Stats.Human && !team.AwaitingOrder(g) && shooter.CanTakePlace(Ticks) && NearPlace(team.Destination,spot) &&
                (!shooter.Sheltered || shooter.CoveredHere(Map,spot,Ticks)) && Map.RoomFor(shooter,spot,reserved:true,ownOnly:true))
            {
                shooter.TakePlace(Map,spot);
                return null;
            }
            return MoveOrder(g,spot,false,(enemy.Aperture-spot).normalized,null,attack:true);
        }

        // Where they meant to fire from won't do any more: he has gone farther off, lain down or got behind leaves since, too small
        // to make out from there. The attack goes on. Whoever is only behind something for a moment will show himself again.
        void CloseIn(Section s,Person enemy)
        {
            var g=Desk(s.Side).Units[s.Id];
            bool walking=s.MembersInTransit;
            // One who is under way himself they follow from place to place, not at every step.
            if (s.Accepted.Purpose!=MovePurpose.Attack || s.PausedFor!=OrderPause.None || s.AwaitingOrder(g) ||
                walking && enemy.Velocity!=Vector2.zero || (Ticks+s.ScanStart)%Production.TicksPerSecond!=0) return;
            bool reaches=false;
            foreach (var p in s.People)
            {
                float range=p.OrderRange(enemy);
                if (range<=0) continue;
                var at=walking ? s.Destination : p.Aperture;
                var delta=enemy.Aperture-at;
                float d=delta.sqrMagnitude;
                if (p.Target==enemy)
                {
                    if (s.Response==NoShot) TellShot(s,"Target in sight");
                    return;
                }
                reaches|=p.WithinWeaponRange(enemy.Team.Vehicle,d,range*range) &&
                    d<=Laws.Square(new Look(p,Ticks,at).Recognise(enemy,delta,d,Laws.Silhouette(enemy,Ticks),false)*
                        Laws.LeafShare(p,at,enemy,Ticks));
            }
            var mark=s.ForcedTarget.Value;
            if (!reaches)
            {
                string why=PositionForShot(g,s,enemy,mark,advance:true);
                // Whoever only watches a vehicle has said so already.
                if (!s.Watching) TellShot(s,why);
            }
            else if (!walking && !s.Watching && !ShotFromHere(g,s,enemy,mark,false,out _,out _,out _)) TellShot(s,NoShot);
        }

        const string NoShot="No clear shot · Waiting";

        // Why nobody fires at the enemy they were given. Once is enough.
        void TellShot(Section s,string why)
        {
            if (why==null || s.Response==why || s.Reply!=OrderReply.Acknowledged) return;
            s.Respond(why,OrderReply.Acknowledged);
            s.NextReport=Ticks;
        }

        // Nobody who was sent has a weapon that goes through it. They watch it from cover, report it and fire at whoever gets out.
        string PositionToWatch(Group g,Section team,Person enemy,bool advance)
        {
            if (!advance) return null;
            Person watcher=null;
            foreach (var p in team.People)
                if (p.Mobile && p.Ammo>0 && p.DirectWeapon(null) && (watcher==null || p.Range>watcher.Range)) watcher=p;
            if (watcher==null) return "No suitable weapon selected";
            bool seen=false;
            foreach (var p in team.People)
            {
                if (!p.Mobile || DistanceSquared(p.Aperture,enemy.Aperture)>watcher.RangeSquared ||
                    !new Look(p,Ticks,true).Spot(Map,enemy,enemy.Aperture,out _,this)) continue;
                if (p.Inside || p.CoveredFrom(Map,enemy.Position,p.Position)) return null;
                seen=true;
            }
            if (g.Order==Intent.Hold || team.Holding) return seen ? null : "Holding position · No clear shot";
            if (UnitError(g) is string error) return error;
            var place=FiringPosition(g,watcher,enemy,watcher.Range,out bool covered,watch:true);
            // With nothing to get behind, those who see it already stay where they are.
            if (seen && !covered) return null;
            return place is Vector2 spot ? MoveOrder(g,spot,false,(enemy.Aperture-spot).normalized,null,attack:true) :
                "No reachable place with a view of it";
        }

        // Nobody on this side has seen him for a while. They fire at whom they like again.
        internal void LoseTarget(Section s)
        {
            s.DirectFire(Ticks);
            TellShot(s,"Lost sight of the target");
        }

        // A target that is down or has given up needs nobody at a firing place any more.
        internal void EndTarget(Section s)
        {
            bool pursuit=s.Pursuing;
            s.DirectFire(Ticks);
            if (!pursuit) return;
            ref var order=ref s.Accepted;
            if (order.Kind!=Intent.Move) return;
            if (order.Purpose!=MovePurpose.Attack) return;
            EndApproach(s);
            s.Respond("Target down",OrderReply.Acknowledged);
            s.NextReport=Ticks;
        }

        bool GunPosition(Person shooter,Vector2 at,Vector2 facing,Vector3 end,out Vector3 muzzle)
        {
            var hull=shooter.Team.Vehicle;
            var aim=(end.Ground()-at).normalized;
            var bed=hull.Plates.Support.Fit(Map,at,facing,false);
            muzzle=RoofCradle(hull.Plates,at,facing,aim,bed);
            var line=end-muzzle;
            return hull.ClearsDeck(facing,aim,line.y/Mathf.Max(.1f,line.Ground().magnitude),bed.Slope);
        }

        // Use the vehicle in the report, even when it has since moved out of sight.
        internal Vector2? ClearLaneFor(Group g,int key)
        {
            if (g?.Role!=Role.SPG9 || !Orderable(g)) return null;
            var desk=Desk(g.Side);
            if (!desk.Contacts.TryGetValue(key,out var seen) || seen.ByEar || seen.Airborne || seen.Vehicle==null ||
                !desk.IsContact(seen,Ticks)) return null;
            var shooter=Team(g).Leader;
            float reach=shooter.StationRange(seen.Armored);
            if (reach<=0 || !shooter.Hurts(seen)) return null;
            SurveyForSuppression(g.Side);
            var point=seen.Position;
            float height=BodyHeight(Map,point,false,Stance.Stand);
            var end=point.World(Map.SightBase(point,null,suppressionSurvey)+height);
            var eye=new Look.Preview(Map,suppressionSurvey,g,new Place(0,g.Position,PlaceKind.Open,-1,0),null,default);
            return FiringPosition(g,shooter,g.Position,seen.Vehicle,point,end,height,null,-1,reach,
                Look.ReportReach(eye.Radius,false,null,-1),out _,false,preview:true);
        }

        Vector2? FiringPosition(Group g,Person shooter,Person enemy,float reach,out bool covered,bool watch=false,Routes.RingSearch scan=null,
            bool ordered=false)
        {
            var from=Departure(g);
            var point=enemy.Aperture;
            var end=DirectPoint(enemy);
            var room=enemy.AtPost ? enemy.Building : null;
            // A man standing now can be on one knee by the time the squad arrives.
            float targetHeight=end.y-Map.SightBase(point,room);
            if (enemy.Team.Stats.Human && room==null) targetHeight=Mathf.Min(targetHeight,BodyHeight(Map,point,true,Stance.Crouch));
            var delta=point-from;
            float sight=new Look(shooter,Ticks,from).Recognise(enemy,delta,delta.sqrMagnitude,Laws.Silhouette(enemy,Ticks),false);
            SurveyForSuppression(g.Side);
            return FiringPosition(g,shooter,from,enemy.Team.Vehicle,point,end,targetHeight,room,enemy.ReportedPost,reach,sight,out covered,watch,scan:scan,ordered:ordered);
        }

        [LanLocal("Independent sight lines in a vehicle search")] readonly List<Battlefield.SurveyMask> firingEyes=new();
        [LanLocal("Blocked firing places in the current batch")] bool[] masked=System.Array.Empty<bool>();
        [LanLocal("Places already refused in one search")] readonly HashSet<int> refusedPlaces=new();
        Vector2? FiringPosition(Group g,Person shooter,Vector2 from,VehicleSpec vehicle,Vector2 point,Vector3 end,float targetHeight,
            Structure room,int post,float reach,float sight,out bool covered,bool watch,bool preview=false,Routes.RingSearch scan=null,
            bool ordered=false)
        {
            covered=false;
            var sent=shooter.Team.OrderedPlace;
            bool lane=g.Role==Role.SPG9 && vehicle!=null;
            var half=g.Stats.Human ? Vector2.zero : Routes.WreckSize(g);
            // The circles it looks in overlap. A place refused once stays refused.
            refusedPlaces.Clear();
            bool Clear(Vector2 at)
            {
                int cell=(int)at.y*Map.Size.Width+(int)at.x;
                bool middle=at.x==(int)at.x+.5f && at.y==(int)at.y+.5f;
                if (middle && refusedPlaces.Contains(cell)) return false;
                bool clear=Suits(at);
                if (middle && !clear) refusedPlaces.Add(cell);
                return clear;
            }
            float targetLevel=Map.SightBase(point,room,suppressionSurvey)+targetHeight;
            bool HasView(Vector2 at,Battlefield.SurveyMask survey,out Vector2 facing,out Vector3 muzzle)
            {
                muzzle=default;
                facing=default;
                float d=DistanceSquared(at,point);
                if (d>sight*sight || !preview && shooter.StandsAt(at) || !shooter.WithinWeaponRange(vehicle,d,reach*reach) ||
                    !Map.PassableGoal(at,g.Stats.Travel)) return false;
                facing=(point-at).normalized;
                if (g.Stats.Human) muzzle=at.World(Map.SightBase(at,null,survey)+
                    BodyHeight(Map,at,true,watch && LooksOver(Map,at) ? Stance.Stand : Stance.Crouch));
                else if (!GunPosition(shooter,at,facing,end,out muzzle)) return false;
                // One place in a thousand has the view. Only that one has to be free as well.
                float ground=Map.SightBase(muzzle.Ground(),null,survey);
                float height=muzzle.y-ground;
                if (survey!=suppressionSurvey && survey.Wall.Hides(Map,muzzle.Ground(),ground+height,point,targetLevel)) return false;
                // The barrel can reach past a corner that still hides the report from the crew.
                return Look.GroundView(Map,muzzle.Ground(),height,point,targetHeight,room,post,survey,true,sight,search:true) &&
                    (scan==null || Look.GroundView(Map,at,shooter.EyeHeight(Map,Ticks),
                        point,targetHeight,room,post,survey,true,sight,search:true));
            }

            bool Suits(Vector2 at) => HasView(at,suppressionSurvey,out var facing,out var muzzle) &&
                !(lane && at!=from && Map.Routes.Hits(at,facing,half)) &&
                !Taken(shooter.Team,new Routes.Strip(at,facing,half)) &&
                !FriendlyInLane(new Look(shooter,Ticks,at),muzzle,end,shooter.Launcher);

            System.Action<List<Vector2>> surveyBatch=null;
#if !UNITY_WEBGL || UNITY_EDITOR
            if (room==null && System.Environment.ProcessorCount>1) surveyBatch=Survey;
            void Survey(List<Vector2> places)
            {
                // The rig and ground are read-only here. Each worker has its own last wall and sight mask.
                const int block=64;
                int count=places.Count, next=0;
                int workers=System.Math.Min(System.Environment.ProcessorCount,(count+block-1)/block);
                if (masked.Length<count) masked=new bool[count];
                while (firingEyes.Count<workers) firingEyes.Add(new Battlefield.SurveyMask(Map));
                System.Threading.Tasks.Parallel.For(0,workers,n=>
                {
                    var eye=firingEyes[n];
                    eye.Refresh(sides,g.Side);
                    eye.Blocker=0;
                    eye.Wall=default;
                    // A strip behind the same wall is cheap. Share the remaining strips as the rays finish.
                    while (true)
                    {
                        int first=System.Threading.Interlocked.Add(ref next,block)-block;
                        if (first>=count) break;
                        int last=System.Math.Min(count,first+block);
                        // The ring alternates left and right. Read one side together to reuse its wall.
                        for (int side=0;side<2;side++)
                        for (int i=first+side;i<last;i+=2)
                            masked[i]=!HasView(places[i],eye,out _,out _);
                    }
                });
                int keep=0;
                for (int i=0;i<count;i++) if (!masked[i]) places[keep++]=places[i];
                places.RemoveRange(keep,count-keep);
            }
#endif

            // Start at the near edge of our own sight and weapon range. Search only connected ground.
            float radius=Mathf.Min(reach,sight);
            var edge=Vector2.MoveTowards(point,from,radius);
            if (lane)
                return Map.Routes.NearestReachable(from,edge,g.Stats.Travel,out var firing,Mathf.CeilToInt(2*radius),
                    Clear,rangeEdge:true) ? firing : null;
            if (scan!=null)
            {
                // Search the whole ground the crew may use, even when the near edge lies off their block.
                if (DistanceSquared(sent,point)>Laws.Square(scan.Reach+radius)) return null;
                int rings=Mathf.CeilToInt(scan.Reach+Vector2.Distance(sent,edge));
                return Map.Routes.NearestReachable(from,edge,g.Stats.Travel,out var near,rings,
                    at=>scan.Within(at) && Clear(at),prepare:surveyBatch,scan:scan) ? near : null;
            }
            // Leaves can hide him from everywhere out there, so an ordered attack goes nearer until somewhere has the view, in
            // steps that leave no ground out. Who can't answer its gun looks for cover first, as far as anybody who gets out of
            // its sight, and goes nearer only if nobody sees it from there.
            const int around=48;
            for (float far=(point-edge).magnitude;far>0;far-=watch ? Town.SearchRadius : around)
            {
                edge=Vector2.MoveTowards(point,from,far);
                if (watch)
                {
                    var screen=Cover(edge,Town.SearchRadius);
                    covered=screen.HasValue;
                    if (covered) return screen;
                }
                if (Open(edge,out var spot)) return !watch && g.Stats.Human ? Cover(spot,Battlefield.RefugeReach) ?? spot : spot;
                if (!watch && !ordered) break;
            }
            return null;

            bool Open(Vector2 round,out Vector2 place) =>
                Map.Routes.NearestReachable(from,round,g.Stats.Travel,out place,around,accept:Clear);

            Vector2? Cover(Vector2 round,int radius)
            {
                Vector2? nearest=null;
                Map.CoverPlaces(round,g.Side,point,radius,frontageCover);
                float best=float.MaxValue;
                foreach (var (at,_) in frontageCover)
                {
                    float walk=DistanceSquared(from,at);
                    if (walk>=best || !Clear(at) || !Map.Routes.Reachable(from,at,Travel.Foot)) continue;
                    best=walk;
                    nearest=at;
                }
                return nearest;
            }
        }

        internal bool CanSuppress(Group g) => Orderable(g,allowDisabled:true) && Team(g).CanSuppress;

        // No eligible squads means no control. A mixed selection switches on together.
        internal bool? SuppressionOrdered(List<Group> selection)
        {
            bool? active=null;
            foreach (var g in selection)
            {
                if (!CanSuppress(g)) continue;
                if (!Team(g).SuppressionOrdered) return false;
                active=true;
            }
            return active;
        }

        internal bool? ToggleSuppression(List<Group> selection)
        {
            SuppressionOrder(selection,out var enabled);
            return enabled;
        }

        internal string SuppressionOrder(List<Group> selection,out bool? enabled)
        {
            enabled=null;
            if (selection==null || SuppressionOrdered(selection) is not bool active)
                return "Select infantry able to suppress";
            enabled=!active;
            foreach (var g in selection)
                if (CanSuppress(g))
                {
                    var team=Team(g);
                    CancelWatch(team);
                    if (team.HoldFire || team.ForcedTarget.HasValue) team.DirectFire(Ticks);
                    team.SuppressionOrdered=!active;
                }
            return null;
        }

        internal Stance? Posture(Group g) => Team(g).OrderedStance;

        internal bool SetPosture(Group g,Stance? posture) => PostureOrder(g,posture)==null;

        internal string PostureOrder(Group g,Stance? posture)
        {
            if (!Registered(g) || !g.Stats.Human) return "Select infantry first";
            if (UnitError(g) is string error) return error;
            var team=Team(g);
            CancelWatch(team);
            team.OrderedStance=posture;
            return null;
        }

        internal Assignment CurrentWork(Group g) => g.Pending ? null : Team(g).Work;

        public void Stop(Group g) => HoldOrder(g);

        // Null once the order is out, or why this unit can't take it.
        internal string HoldOrder(Group g)
        {
            if (!Registered(g)) return BattleOrder.Stale;
            if (UnitError(g,allowDisabled:true,aboard:true) is string error) return error;
            Halt(g);
            return null;
        }

        void Halt(Group g) => Transmit(Team(g),Intent.Hold,g.Position,"Hold");

        public static string RadioName(int tier) => tier == 0 ? "Voice" : tier == 1 ? "Buffered" : "Data link";

        internal void HoldPosition(Section s,Structure building,string reason=null,StaffRequest staffing=null,
            Vector2 stepOff=default,Vector2 entry=default,bool covered=false,Sighting? quarry=null,MovePurpose purpose=MovePurpose.Other,
            Vector2 toward=default)
        {
            var site=building.Service;
            bool post=site is { Plan: { Ring:true }, Lost: false } && site.Side==s.Side;
            reason??=post ? "Post at "+site.Name : "Hold "+building.Name;
            Transmit(s,Intent.Garrison,building.Door,reason,building:building,arrival:toward,staffing:staffing,
                purpose:purpose,approach:(stepOff,entry,covered),quarry:quarry);
            if (post && PlayerSide(s.Side) && staffing==null)
                RefundTraining(RequestFor(CrewOf(building),s.Role));
        }

        int IssueOrder(Section s,Intent intent,Vector2 at,string text,Tasking task,
            Structure building=null,Vector2[] posts=null,StaffRequest staffing=null,
            MovePurpose purpose=MovePurpose.Other,Assignment work=null,int escort=0,
            (Vector2 stepOff,Vector2 entry,bool covered) approach=default,DeskUpdate kind=DeskUpdate.Order,Sighting? quarry=null,bool deploys=false,
            bool waited=false)
        {
            var desk=Desk(s.Side);
            var record=desk.Units[s.Id];
            s.FireEnds=true;
            // Already in its seats, it keeps them until the roll call from the vehicle.
            if (s.Riding==null) record.Boarding=null;
            record.PendingWork=work;
            record.Trip=null;
            // A change of assignment releases the standing purchase immediately.
            // A task performed at the current post keeps that assignment.
            bool mission=intent==Intent.Mission;
            bool keepsPost=(mission || DigsFromPost(s,work)) && s.Garrison!=null && s.Accepted.Building==s.Garrison.Id;
            if (!keepsPost && record.Staffing!=staffing) record.Staffing?.Cancel();
            if (intent is not (Intent.Supply or Intent.SupplyWait)) SetSupply(s,null);
            s.ExitPost=null;
            s.ExitRally=null;
            // An earlier request could already be in effect while its reply travels back.
            if (record.Pending && record.TrenchPosts!=null && record.OrderedAt<Ticks)
                (record.SupersededPosts??=new()).Enqueue((record.Issued,Ticks,record.TrenchPosts));
            s.WatchNext=s.OutOfReachUntil=0;
            s.CrewReturn=null;
            s.GoFetch(null,0);
            int serial=++record.Issued;
            record.ApplyOrder(new OrderDetails
            {
                Kind=intent, Purpose=purpose, Escort=escort, OrderedAt=Ticks, From=record.Position, Work=work?.Ticket ?? 0,
                Place=Location(at,s.Side), Task=text,
                Watch=deploys ? OpenStreet(s,at)?.name : null,
                StepOff=approach.stepOff, Entry=approach.entry, Covered=approach.covered, Quarry=quarry,
                TrenchPosts=posts, Building=keepsPost ? s.Accepted.Building : building?.Id
            },mission ? record.Position : at);
            desk.LogAt(Ticks,kind,$"{record.Call} / {text} / {record.Place}",mission,at,unit:record.Id);
            desk.Net?.Order(record,Ticks,task,waited);
            return serial;
        }

        static bool Halts(Intent? intent) => intent is Intent.Hold or Intent.SupplyWait or Intent.Tow;

        // A squad goes on with what it does until the word has reached it: its way, its watch, its work and its fire.
        // An older message that has not yet started cannot take over once its replacement was sent.
        static bool ForDelivery(Section s,Group record,int serial) => serial==record.Issued && serial>s.LastReceived;

        bool ReceiveOrder(Section s,Group record,int serial,Radio network,bool possible=true,Structure building=null)
        {
            if (!ForDelivery(s,record,serial)) return false;
            s.LastReceived=serial;
            bool cancelled=record.Order==Intent.Work && record.PendingWork==null ||
                record.Order==Intent.Tow && !Tows.Exists(t=>t.Winch==record || t.Load==record);
            record.PendingWork=null;
            // Nobody walks to a house that came down before the order got through.
            bool gone=building is { Holdable:false } || building?.FellSince(record.OrderedAt)==true;
            if (cancelled || gone || !possible || !s.Leader.Mobile ||
                s.Leader.Crew.Disabled && record.Order is not (Intent.Hold or Intent.Mission or Intent.Tow))
            {
                s.FireEnds=false;
                s.Respond(cancelled ? "Job cancelled" : gone ? building.Name+" collapsed" : "They can't go on with this",OrderReply.Refused);
                network.Report(s,Supported(s));
                return false;
            }
            StopWork(s);
            CancelWatch(s,keepFire:!s.FireEnds);
            if (s.FireEnds && (s.Lying || record.Order==Intent.Mission && s.HoldFire || s.ForcedTarget.HasValue &&
                (record.Order is Intent.Mission or Intent.Work or Intent.Supply or Intent.SupplyWait || record.Purpose==MovePurpose.Withdraw)))
                s.DirectFire(Ticks);
            s.FireEnds=false;
            s.LastOrder=serial;
            s.BrokenApproach=null;
            s.Accepted=record.Details;
            if (Profile.Battery(s.Role) && record.Order!=Intent.Mission && s.LaidAt>=0)
                s.PackBattery(Ticks);
            s.Mission=null;
            return true;
        }

        void Overhear(Section s,Vector2 at,int words,string reason)
        {
            if (Planner(s.Company)==null || RadioOverride(s.Side,s.Position).HasValue) return;
            foreach (var f in sides)
            {
                if (f.Beaten || !Hostile(f.Side,s.Side) || Planner(f)!=null || !ListeningPost(f,s.Position)) continue;
                string unit=s.Stats.Human ? "infantry" : s.Stats.Helicopter ? "helicopter" : s.Armored ? "armour" : "vehicles";
                string place=words>1 ? Location(at,f.Side,publicOnly:true) : null;
                Town town=null;
                if (place!=null)
                    for (int i=0;i<towns.Length;i++)
                        if (towns[i].Name==place || towns[i].Contains(at)) { town=towns[i]; break; }
                // What he means by it, where the order says so.
                string way=reason switch
                {
                    "Attack"=>" to attack ", "Secure town"=>" to take ", "Retake town"=>" to retake ", "Reinforce town"=>" to reinforce ",
                    "Fall back"=>" back to ", "Flank"=>" round the flank towards ", _=>" towards "
                };
                string name=NamedCommander(s.Company).surname;
                string lead=name==null ? "Overheard · " : place==null ? $"Overheard · {name} · " : $"{name} is sending ";
                Desk(f.Side).Overheard(Ticks,lead+unit+(place==null ? " …" : way+place),town,s.Side);
            }
        }

        internal void Transmit(Section s, Intent intent, Vector2 at, string text, Structure building = null,
            bool run=false, Vector2 arrival=default,Vector2[] posts=null,StaffRequest staffing=null,
            MovePurpose purpose=MovePurpose.Other,bool finishCare=false,Assignment work=null,int escort=0,
            (Vector2 stepOff,Vector2 entry,bool covered) approach=default,bool pickup=false,Sighting? quarry=null,bool told=false,bool waited=false)
        {
            var network=RadioFor(s.Side);
            var record=Desk(s.Side).Units[s.Id];
            // Leave the pickup brake and any recovery move in force until the last reservation clears.
            if (!pickup && s.Stats.Seats>0)
            {
                if (intent==Intent.Move && s.Departure is null or { Standing:true } && staffing==null && work==null && AwaitingPassengers(record))
                {
                    ForgetDeparture(s);
                    s.Departure=new PassengerDeparture { Point=at, Arrival=arrival, Reverse=run, Text=text,
                        Purpose=purpose, Escort=escort, Entry=approach.entry };
                    return;
                }
                ForgetDeparture(s);
            }
            if (intent==Intent.Move && posts==null && s.Stats.Human && building==null && staffing==null &&
                purpose is MovePurpose.Direct or MovePurpose.Other or MovePurpose.DefendBase && escort==0 &&
                approach==default && !finishCare && work==null && s.Drop==null)
            {
                posts=NearbyPosts(record,at,out var host,issue:true);
                if (host!=null) { HoldPosition(s,host,purpose:purpose==MovePurpose.DefendBase ? purpose : MovePurpose.Other,toward:arrival.normalized); return; }
                if (posts!=null) at=posts[0];
            }
            // A squad that waits to be picked up is on its way, not holding.
            var task=posts!=null ? Tasking.Trench : Halts(intent) ? s.Stats.Human && purpose==MovePurpose.Board ? Tasking.Move : Tasking.Hold : intent switch
            {
                Intent.Garrison => Tasking.Building, Intent.Work => Tasking.Work,
                _ => run ? Tasking.Run : Tasking.Move
            };
            int serial=IssueOrder(s,intent,at,text,task,building,posts,staffing,purpose,work,escort,approach,quarry:quarry,
                deploys:intent==Intent.Move && s.Stats.Human && posts==null && arrival==default &&
                    purpose is MovePurpose.Direct or MovePurpose.Other or MovePurpose.Attack,waited:waited);
            var payload=new LanHash(RadioEvent.Order);
            payload.Add(serial); payload.Order(record.Details);
            payload.Add(at); payload.Add(arrival); payload.Add(run); payload.Add(finishCare);
            int reported=0,words=0;
            if (posts!=null)
            {
                // The next roll call can overtake this order. Keep the slots
                // counted in the preview, without retaining a radio buffer.
                for (int i=0;i<record.Reports.Length;i++)
                    if (record.Reports[i].Condition is not (Condition.Dead or Condition.Unable)) reported|=1<<i;
                payload.Add(reported);
            }
            System.Action deliver=null;
            deliver=() =>
            {
                // Heard aboard a vehicle, it waits there with the squad unless another order takes its place.
                if ((s.Carrier!=null || s.Stats.Helicopter && LettingDown(s)) && ForDelivery(s,record,serial)) { network.Wait(s,payload,deliver); return; }
                var before=s.Accepted;
                var held=s.Garrison;
                int was=s.LastOrder;
                bool same=!finishCare && s.Carries(record.Details,at,arrival,run);
                if (!ReceiveOrder(s,record,serial,network,building:building)) return;
                if (purpose==MovePurpose.Withdraw && s.Stealth) s.Tempo=Tempo.Auto;
                s.Respond(purpose==MovePurpose.Attack && s.Watching ? Section.NoWeaponForIt : "Copy: "+text.ToLowerInvariant(),OrderReply.Acknowledged);
                if (same)
                {
                    s.CarryOn(before,was);
                    network.Report(s,Supported(s));
                    return;
                }
                if (words>0) Overhear(s,at,words,text);
                s.Work=work;
                bool digs=work?.Type==Works.Trench && s.Stats.Human, fromPost=DigsFromPost(s,work);
                if (digs) ShareOut(work);
                if (intent==Intent.Garrison && building!=null && staffing==null && !s.Accepted.Approach)
                    CoveredEntry(s,record,building);
                if (s.Accepted.Approach) s.HandOver();
                // Nobody goes into an attack wounded. He stays where the word reaches him until it is over (BringUp).
                bool StaysBack(Person p)
                {
                    if (!p.OutOfAttack) return false;
                    p.EndApproach(Map);
                    return true;
                }
                var post=building;
                if (finishCare)
                {
                    // End the dispatch for everyone, retaining the current patient
                    // and replacing the destination they would resume after care.
                    EndApproach(s);
                }
                else if (post!=null && s.Stats.Human)
                {
                    s.Garrison=post;
                    s.Destination=post.Door;
                    s.Heading=Vector2.zero;
                    s.Accepted.Toward=arrival;
                    // Whoever has a window there already picks anew when the order names another side.
                    bool turned=arrival!=before.Toward;
                    if (!StaysBack(s.Leader) && !s.Leader.Hold(Map,post,serial,turned))
                    {
                        s.Respond("There is no way to "+post.Name,OrderReply.Unreachable);
                        EndApproach(s);
                    }
                    else for (int i=0;i<s.People.Length;i++)
                    {
                        var person=s.People[i];
                        if (person!=s.Leader) network.Local(person,i,serial,()=> { if (!StaysBack(person)) person.Hold(Map,post,serial,turned); },post:post);
                    }
                }
                else
                {
                    bool halt=Halts(intent);
                    bool move=intent is Intent.Move or Intent.Supply;
                    var guide=s.Leader;
                    if (move && !s.Stats.Helicopter && posts==null && purpose!=MovePurpose.Board && !s.Bridging)
                        at=Alongside(s,at);
                    // Told to unload while it still brakes, it goes on to the place it was sent to.
                    bool arriving=purpose==MovePurpose.Unload && s.Drop!=null && guide.Airborne;
                    s.Destination = !halt ? at : arriving ? s.Drop.Point : s.Stats.Helicopter ? guide.Position : guide.BrakePoint(Map.Routes);
                    if (!fromPost) s.Garrison=null;
                    if (halt)
                    {
                        // Halt wherever the order arrives. Only a real, usable
                        // post keeps the section assigned to a building. Whoever was fighting his way in comes out.
                        foreach (var member in s.People)
                            if (member.Mobile && member.Inside && !member.Raiding && (member.Fighting || member.Building.SafePost(member.Post)))
                            { s.Garrison=member.Building; break; }
                    }
                    // Halted or digging where they are, they go on watching the side they were told.
                    if (s.Garrison!=null && s.Garrison==held) s.Accepted.Toward=before.Toward;
                    Vector2 heading = arrival!=Vector2.zero ? arrival : at-s.Position;
                    s.ArrivalOrder=arrival!=Vector2.zero ? serial : -1;
                    if (!arriving) s.Heading = arrival!=Vector2.zero ? arrival : posts is { Length:>0 } ? PostFront(record,posts[0]) :
                        !move || heading.sqrMagnitude<=1 ? Vector2.zero :
                        s.Stats.Helicopter ? Helicopters.Broadside(s,at,heading.normalized) : heading.normalized;
                    // Only the visible terrace determines the approach. The crew checks
                    // for room when it is time to put people on the ropes. After a first try only the ropes hang over it.
                    if (purpose==MovePurpose.Unload && guide.Airborne && RoofUnder(s.Destination,arriving ? s.Heading : guide.Facing,s.Vehicle) is { } roof)
                    {
                        s.Accepted.Building=roof.Id;
                        s.Heading=RoofNose(s,roof,arriving ? s.Heading : guide.Facing);
                        s.Destination=roof.RopeDrop.middle-s.Heading*s.Vehicle.Plates.Rope.Forward;
                    }
                    if (move && s.Party<0) s.StepOff=s.Position;
                    if (move && !s.Stats.Human) s.RunOrder=run ? serial : -1;
                    if (move && s.Stats.Human && s.Party<0)
                    {
                        s.TrenchPaths=trenchPaths;
                        s.Screen=Section.ScreenPhase.None;
                        s.DashLeft=-1;
                        s.Street=default;
                        s.Shield=null;
                        s.OpenWedge=false;
                        s.Lookout=default;
                        s.MarchOrder=serial;
                        s.RunOrder=run ? serial : -1;
                        var forward=s.Heading==Vector2.zero ? guide.Facing : s.Heading;
                        if (posts==null) AssignMarch(s,forward,at,intent==Intent.Move &&
                            purpose is MovePurpose.Direct or MovePurpose.Other or MovePurpose.Attack);
                        else
                        {
                            s.TrenchOrder=serial;
                            AssignPosts(s,guide,posts,reported,forward);
                            if (posts.Length>1) UncrossTrench(s,guide);
                        }
                    }
                    for (int i = 0; i < s.People.Length; ++i)
                    {
                        Person person = s.People[i];
                        if (fromPost && work.FaceOf(person)==null)
                        {
                            person.KeepWatch(serial);
                            continue;
                        }
                        Vector2 point = work!=null && s.Stats.Human ? HelperSpot(work,person,i) :
                            s.MarchOrder==serial ? person.MarchGoal :
                            person==guide ? s.Destination : halt ? person.Position : at+s.Slot(i,heading,serial);
                        // Keep reserve walkers out of the post count. Late recruits still halt in place.
                        bool unassigned=posts!=null && point==default;
                        bool reserve=unassigned && (reported & (1<<i))!=0;
                        Vector2? target=(halt && s.Stats.Human || unassigned) ? null : point;
                        bool Accept() => StaysBack(person) || person.Accept(Map,reserve ? TrenchCover(person,at,posts) : target ?? person.Position,serial,
                            person==guide && intent==Intent.Move && purpose==MovePurpose.Direct && s.Stats.Travel==Travel.Wheel && !s.Stats.Helicopter
                                ? Column(s,point) : null);
                        // Who has no way to his stretch of a trench finds another one (Dig).
                        if (person == guide && digs) Accept();
                        else if (person == guide)
                        {
                            if (!Accept())
                            {
                                s.Respond("There is no way to get there",OrderReply.Unreachable);
                                EndApproach(s);
                                break;
                            }
                            if (person.Short && !unassigned)
                            {
                                float gap = (person.Destination-(posts==null ? at : point)).magnitude;
                                s.RespondShort(gap,$"Stopping {gap:F0} m short: no way through");
                            }
                        }
                        else network.Local(person,i,serial,()=>Accept(),point:reserve ? at : target);
                    }
                }
                network.Report(s,Supported(s));
            };
            // What he was told beforehand he does the moment it is time.
            if (told || s==briefed) deliver();
            else
            {
                bool supported=Supported(s);
                if (intent is Intent.Move or Intent.Garrison && Planner(s.Company)!=null && !RadioOverride(s.Side,s.Position).HasValue)
                    words=network.OrderWords(s,supported);
                network.Send(s,supported,payload,deliver,!Halts(intent) && s.Stats.Travel==Travel.Wheel && !s.Stats.Helicopter ? at : null,command:true);
            }
        }

        internal static bool Specialist(Person p) => p.MemberRole==Role.Guard || Profile.IsLauncher(p.MemberRole) || p.Team.Stats.Medical;

        void AssignPosts(Section s,Person guide,Vector2[] posts,int reported,Vector2 forward,MarchPlan preview=null)
        {
            int held=0;
            Vector2 center=default;
            foreach (var post in posts) center+=post;
            center/=Mathf.Max(1,posts.Length);
            SurveyForSuppression(s.Side);
            bool Mobile(Person p) => preview==null ? p.Mobile : preview.Men[p.Slot].Mobile;
            bool Expected(Person p) => (reported & (1<<p.Slot))!=0;
            bool Goes(Person p) => Expected(p) && (preview!=null || !p.OutOfAttack);
            void Assign(Person p)
            {
                if (preview==null && p.MarchGoal!=default) return;
                int choice=-1, best=int.MinValue;
                float nearest=float.PositiveInfinity;
                // Keep the line centred if only part of the squad arrives.
                var from=p==guide || !Specialist(p) ? center : preview==null ? p.Position : preview.Men[p.Slot].At;
                for (int i=0;i<posts.Length;i++)
                {
                    if ((held & (1<<i))!=0) continue;
                    int score=p!=guide && Specialist(p) ? FiringLanes(Map,p,posts[i],forward,suppressionSurvey) : 0;
                    float distance=(posts[i]-from).sqrMagnitude;
                    if (score<best || score==best && distance>=nearest) continue;
                    choice=i;
                    nearest=distance;
                    best=score;
                }
                if (choice<0) return;
                held|=1<<choice;
                if (preview==null) p.MarchGoal=posts[choice];
                else preview.Men[p.Slot].Goal=posts[choice];
            }
            if (preview==null) foreach (var p in s.People) p.MarchOffset=p.MarchGoal=default;
            if (Mobile(guide) && Goes(guide)) Assign(guide);
            for (int pass=0;pass<2;pass++)
                foreach (var p in s.People)
                    if (p!=guide && Mobile(p) && Goes(p) && Specialist(p)==(pass==0)) Assign(p);
            if (preview!=null) return;
            // A returning member can fill a vacancy. Keep any remaining
            // place for a walker who went down while the order travelled.
            if (!Goes(guide)) Assign(guide);
            foreach (var p in s.People)
                if (p!=guide && p.Mobile && !Goes(p)) Assign(p);
            foreach (var p in s.People)
                if (p.Health==Condition.Unable && Expected(p)) Assign(p);
        }

        // Back on the way, or back to the post, with the order as it was given.
        void TakeUpMarch(Section s,Vector2 goal,OrderPause pause,Structure house=null)
        {
            if (!s.ResumeOrder(pause,Ticks)) return;
            s.BrokenApproach=null;
            if (house!=null || pause is OrderPause.Breaking or OrderPause.Outgunned) s.Garrison=house;
            s.Accepted.Purpose=s.Accepted.ResumePurpose;
            s.RunOrder=s.Accepted.ResumeRun ? s.LastOrder : -1;
            s.Accepted.ResumePurpose=default;
            s.Accepted.ResumeRun=false;
            s.Destination=goal;
            s.StepOff=s.Position;
            if (house==null) AssignMarch(s,s.Heading==default ? s.Leader.Facing : s.Heading,goal,true);
            // A recovering man can become the leader again. Give him his return goal too.
            foreach (var p in s.People)
                if (p.Health!=Condition.Dead && p.HasTeamOrder && !p.OutOfAttack && !(house!=null ? p.Hold(Map,house,s.LastOrder) : p.Accept(Map,p.MarchGoal,s.LastOrder)) && p==s.Leader)
                    s.Respond("There is no way to get there",OrderReply.Unreachable);
        }

        // Everyone's place for a move, asked of the men themselves as the order reaches them.
        void AssignMarch(Section s,Vector2 forward,Vector2 at,bool deploy)
        {
            var plan=marchPlan;
            plan.Begin(s,s.Leader.Slot,s.Position,s.LastOrder,s.ArrivalOrder==s.LastOrder);
            foreach (var p in s.People)
                plan.Add(p,p.Position,p.Mobile,p.Health,p.Alarm(Ticks),p.MarchThreat(Ticks));
            s.OpenWedge=PlanMarch(plan,forward,at,deploy);
            s.Lookout=plan.Lookout;
            foreach (var p in s.People)
            {
                p.MarchGoal=plan.Men[p.Slot].Goal;
                p.MarchOffset=plan.Men[p.Slot].Offset;
            }
        }

        readonly List<Vector2> guidePath=new();

        // Measure both sets of stations on the same walk, including anyone
        // already around a corner. The file can extend past either end.
        float AlongTrench(Vector2 from,Vector2 point)
        {
            float length=0, at=0, best=float.PositiveInfinity;
            for (int i=0;i<guidePath.Count;i++)
            {
                var leg=guidePath[i]-from;
                float span=leg.magnitude;
                if (span==0) continue;
                var axis=leg/span;
                float along=Vector2.Dot(point-from,axis);
                if (i>0) along=Mathf.Max(0,along);
                if (i+1<guidePath.Count) along=Mathf.Min(span,along);
                float gap=(point-from-axis*along).sqrMagnitude;
                if (gap<best)
                {
                    best=gap;
                    // A reversal can leave the next walker just past a turn
                    // outside this path. Measure back from the bend there.
                    at=i==0 ? span-(point-guidePath[i]).magnitude :
                        i==guidePath.Count-1 ? length+(point-from).magnitude : length+along;
                }
                length+=span;
                from=guidePath[i];
            }
            return at;
        }

        void UncrossTrench(Section s,Person guide,MarchPlan preview=null)
        {
            Vector2 Start(Person p) => preview==null ? p.Position : preview.Men[p.Slot].At;
            Vector2 End(Person p) => preview==null ? p.MarchGoal : preview.Men[p.Slot].Goal;
            bool Eligible(Person p) => End(p)!=default && (preview!=null || !p.OutOfAttack);
            // The leader may be off the floor, or already standing on the
            // click. Span the file with one walk before assigning any routes.
            bool file=true;
            float longest=-1;
            Vector2 from=default,to=default;
            foreach (var p in s.People)
            {
                if (preview==null && !p.Mobile) continue;
                if (!Eligible(p) || Map.CutWeight(Start(p))<Battlefield.TrenchFloor) { file=false; continue; }
                float distance=longest;
                var far=Start(p);
                foreach (var q in s.People)
                {
                    if (!Eligible(q)) continue;
                    float gap=(End(q)-Start(p)).sqrMagnitude;
                    // A station closed during delivery still belongs to
                    // its walker, but cannot describe the file's turns.
                    if (gap<=distance || !Map.Routes.Free(End(q),Travel.Foot)) continue;
                    distance=gap;
                    far=End(q);
                }
                if (distance<=longest) continue;
                if (TrenchWalk.Open(Map,Start(p),far)) continue;
                longest=distance;
                from=Start(p);
                to=far;
            }
            bool bent=longest>=0 && trenchPaths.Plan(Map,from,to,guidePath);
            int count=bent ? s.People.Length : 0;
            System.Span<float> start=stackalloc float[count], finish=stackalloc float[count];
            if (bent)
                foreach (var p in s.People)
                    if (Eligible(p))
                    {
                        start[p.Slot]=AlongTrench(from,Start(p));
                        finish[p.Slot]=AlongTrench(from,End(p));
                    }
            // A file shifting along the floor cannot pass. A few diggers
            // already in the ditch must not reorder the whole arriving squad.
            bool linked=bent || file && longest<0;
            bool swapped;
            do
            {
                swapped=false;
                for (int i=0;i<s.People.Length;i++)
                {
                    var a=s.People[i];
                    if (!Eligible(a) || !linked && (a==guide || Specialist(a))) continue;
                    for (int j=i+1;j<s.People.Length;j++)
                    {
                        var b=s.People[j];
                        if (!Eligible(b) || !linked && (b==guide || Specialist(b))) continue;
                        float order=bent ? (start[i]-start[j])*(finish[i]-finish[j]) :
                            Vector2.Dot(Start(a)-Start(b),End(a)-End(b));
                        if (order>=-.01f) continue;
                        if (bent) (finish[i],finish[j])=(finish[j],finish[i]);
                        if (preview!=null) (preview.Men[i].Goal,preview.Men[j].Goal)=(End(b),End(a));
                        else
                        {
                            (a.MarchGoal,b.MarchGoal)=(b.MarchGoal,a.MarchGoal);
                            (a.MarchOffset,b.MarchOffset)=(b.MarchOffset,a.MarchOffset);
                        }
                        swapped=true;
                    }
                }
            } while (swapped);
        }

        readonly Dictionary<Group,(int cuts,int foot,int leader,Vector2 from,bool covered)> trenchCourses=new();
        // Courses are drawn between ticks on one machine only. The army's own searches pay for every new sight line,
        // so the lines traced for a drawing are kept apart.
        KnownFire drawnFire;
        int drawnSide;

        KnownFire DrawnFire(int side)
        {
            if (drawnFire==null || drawnSide!=side) (drawnFire,drawnSide)=(new(Map,Of(side),Desk(side),sides),side);
            return drawnFire;
        }

        // Project a plan using only the company's own report and public terrain.
        public void UpdateCourse(Group record)
        {
            if (sought.unit!=record) sought=default;
            entering.Begun=aiding.Begun=false;
            if (FollowsNoRoad(record,out bool covered)) return;
            if (WayDue(record))
                for (int work=Routes.Budget;!LookForWay(record,ref covered,ref work);work=Routes.Budget) {}
            PassBends(record,covered);
        }

        // Once a picture, for the units whose way it shows. Following a way costs next to nothing. Looking for one gets the
        // same small piece of work in every picture, however many are waiting: first whoever has none to show, then
        // whoever was looked at longest ago.
        internal const int WayWork=256;
        [LanLocal("Units whose way this picture shows")] readonly List<(Group unit,bool covered)> marching=new();
        internal void UpdateCourses(List<Group> shown)
        {
            if (!shown.Contains(sought.unit)) sought=default;
            marching.Clear();
            foreach (var unit in shown) if (!FollowsNoRoad(unit,out bool covered)) marching.Add((unit,covered));
            for (int work=LookForPointed() && LookForAid() ? WayWork : 0;work>0;)
            {
                int turn=-1;
                for (int i=0;i<marching.Count;i++)
                {
                    var waiting=marching[i].unit;
                    if (waiting==sought.unit) { turn=i; break; }
                    if (WayDue(waiting) && (turn<0 || WaitsLonger(waiting,marching[turn].unit))) turn=i;
                }
                if (turn<0) break;
                var (unit,covered)=marching[turn];
                if (!LookForWay(unit,ref covered,ref work)) break;
                marching[turn]=(unit,covered);
            }
            foreach (var (unit,covered) in marching) PassBends(unit,covered);

            static bool WaitsLonger(Group a,Group b) =>
                a.CourseRevision<0 != b.CourseRevision<0 ? a.CourseRevision<0 : a.CourseReview<b.CourseReview;
        }

        // The way the first of a selection would take to a house or to the ground ordered: how long until it is there, into a
        // house until its last man is, and which pieces of it the reported weapons see.
        internal sealed class WayIn
        {
            internal Group Unit;
            // Null on open ground.
            internal Structure House;
            internal Vector2 To;
            internal readonly List<Vector2> Road=new();
            internal readonly List<(Vector2 from,Vector2 to)> UnderFire=new();
            // Negative until the way is known.
            internal float Seconds=-1;
            internal int Revision, Review;
            // A search that goes on in the next picture.
            internal KnownFire Fire;
            internal Vector2 From;
            internal bool Begun;
        }
        [LanLocal("The way one player points at")] readonly WayIn entering=new();
        [LanLocal("Search for the way one player points at")] readonly List<Vector2> doorWay=new();

        // Asked anew for every picture. No unit where there is nothing to show.
        internal WayIn Entering(Group unit,Structure house,Vector2 ground=default)
        {
            var way=entering;
            var to=house?.Door ?? ground;
            if (way.Unit!=unit || way.House!=house)
            {
                (way.Unit,way.House,way.To,way.Seconds,way.Review,way.Begun)=(unit,house,to,-1,0,false);
                way.Road.Clear();
                way.UnderFire.Clear();
            }
            // One search for each cell of the map of danger. The old way stays until the new one is found.
            else if (!way.Begun && KnownFire.Cell(way.To)!=KnownFire.Cell(to))
                (way.To,way.Review)=(to,0);
            return way;
        }

        // The player waits for this one, so it comes before the other ways and gets four times their work. False while it goes on.
        bool LookForPointed()
        {
            var way=entering;
            if (way.Unit==null || !way.Begun && way.Revision==Map.Routes.Revision && Ticks<way.Review) return true;
            var unit=way.Unit;
            var stats=unit.Stats;
            var hull=stats.VehicleFor(unit.Equipment);
            bool resume=way.Begun;
            sought=default;
            aiding.Begun=false;
            if (!resume)
            {
                way.From=Departure(unit);
                var seen=unit.HasReports ? unit.Reports[0] : default;
                way.Fire=DrawnFire(unit.Side).For(stats,unit.Equipment,seen.Injuries,seen.Crew.CabHits,default,way.From,way.To,
                    unit:unit.Id,sneaks:Stealthy(unit));
            }
            int work=4*WayWork;
            bool? found=Map.Routes.PlanShown(way.From,way.To,stats.Travel,doorWay,false,way.Fire,hull,resume,ref work);
            way.Begun=!found.HasValue;
            if (way.Begun) return false;
            (way.Revision,way.Review)=(Map.Routes.Revision,Ticks+Production.TicksPerSecond);
            way.Road.Clear();
            way.UnderFire.Clear();
            way.Seconds=-1;
            if (found==false || doorWay.Count==0) return true;
            // Over a low wall where the men would climb it.
            var men=Team(unit);
            if (stats.Human && men.Leader.CanClimb && way.Fire?.Quiet(way.From,doorWay[^1])!=false)
                Map.Routes.Climbs(men.Leader,way.From,doorWay[^1],doorWay);
            way.Road.Add(way.From);
            way.Road.AddRange(doorWay);
            var (length,first,last)=FireOn(way.From,doorWay,hull,way.Fire,way.UnderFire);
            float wait=Siltline.Radio.OrderDelay(Of(unit.Side),unit.Position,unit)*Step;
            if (hull!=null) { way.Seconds=wait+hull.DriveTime(length); return true; }
            // They run from the first piece under fire to the last, as Section.PlanDash has it.
            float dash=men.Tempo==Tempo.Fast ? length : first<0 ? 0 : last-first;
            way.Seconds=wait+Laws.WalkTime(stats.Speed,length-dash,unit.Tired)+
                Laws.WalkTime(men.Leader.ReliefPace(Condition.Fit,unit.Tired),dash,unit.Tired)+
                (way.House==null ? 0 : Laws.DoorTime(unit.Present,2*way.House.DoorHalfWidth));
            return true;
        }

        // Marks the pieces of a road that the reported weapons see, and says how long it is and where along it the first of them
        // begins and the last ends. Level metres: up a bank or over rubble they are as slow as they will really be.
        (float length,float first,float last) FireOn(Vector2 at,List<Vector2> road,VehicleSpec hull,KnownFire fire,
            List<(Vector2 from,Vector2 to)> seen)
        {
            float length=0, first=-1, last=0;
            seen.Clear();
            fire?.Allow(-1);
            foreach (var corner in road)
                while (at!=corner)
                {
                    var next=Vector2.MoveTowards(at,corner,LocalReach);
                    float start=length;
                    length+=Map.Routes.Ride(at,next,hull);
                    if (fire?.Quiet(at,next)==false)
                    {
                        seen.Add((at,next));
                        if (first<0) first=start;
                        last=length;
                    }
                    at=next;
                }
            return (length,first,last);
        }

        bool WayDue(Group record) => record.CourseRevision!=Map.Routes.Revision || Ticks>=record.CourseReview;

        // The way somebody waits for on the picture: first whether the old one will do, then, where a new one is wanted, the
        // search for that. Bare is whoever has none to show meanwhile.
        [LanLocal("Search for a way on the picture")] (Group unit,Vector2 from,Vector2 to,KnownFire fire,bool bare,bool wanted) sought;
        [LanLocal("Search for a way on the picture")] readonly List<Vector2> soughtWay=new();

        // A roll call counts a dash for shelter as movement. It has no road back to the last order.
        static bool OnlyTakingCover(Group record)
        {
            if (record.Pending || !record.EnRoute) return false;
            bool dashing=false;
            foreach (var p in record.Reports)
                if (p.EnRoute)
                {
                    if (p.Duty!=Duty.SeekingShelter) return false;
                    dashing=true;
                }
            return dashing;
        }

        // Whoever stands, flies or goes along a trench needs nobody to look for a road.
        bool FollowsNoRoad(Group record,out bool covered)
        {
            covered=false;
            if (!record.ActiveOrder || record.Party>=0 || Halts(record.Order) || OnlyTakingCover(record))
            {
                if (trenchCourses.Count>0) trenchCourses.Remove(record);
                if (record.CourseRevision!=-1 || record.Course.Count!=0) record.ClearCourse();
                return true;
            }
            if (record.Stats.Helicopter)
            {
                record.ClearCourse();
                record.Course.Add(record.Destination);
                record.CourseRevision=Map.Routes.Revision;
                return true;
            }
            // Only a bend can still need clipping on an unchanged approach.
            if (record.TrenchPosts!=null && record.Course.Count<=1 && record.CourseRevision==Map.Routes.Revision &&
                trenchCourses.TryGetValue(record,out var saved) && saved.cuts==Map.Cuts.Count &&
                saved.leader==record.LeaderSlot && saved.from.Equals(record.Position)) return true;
            if (record.TrenchPosts!=null && Map.CutWeight(record.Position)>=Battlefield.TrenchFloor)
            {
                // A roll call can put a new guide on the floor. A fresh cut
                // can join two runs without changing the foot navigation grid.
                int foot=Map.Routes.RevisionOf(Travel.Foot);
                bool cached=trenchCourses.TryGetValue(record,out var prior);
                covered=prior.covered;
                bool moved=prior.from!=record.Position;
                if (!cached || record.CourseRevision<0 || prior.leader!=record.LeaderSlot || prior.foot!=foot ||
                    (covered && record.Course.Count>0
                        ? moved && !TrenchWalk.Open(Map,record.Position,record.Course[0])
                        : prior.cuts!=Map.Cuts.Count || moved && !TrenchWalk.Open(Map,prior.from,record.Position)))
                {
                    // A blocked run keeps an empty course until the way reopens.
                    record.ClearCourse();
                    covered=trenchPaths.PassageTo(Map,record.Position,record.Destination,record.Course)!=TrenchWalk.Passage.Separate;
                    trenchCourses[record]=(Map.Cuts.Count,foot,record.LeaderSlot,record.Position,covered);
                }
                else if (moved) trenchCourses[record]=(prior.cuts,foot,prior.leader,record.Position,covered);
                if (covered) record.CourseRevision=Map.Routes.Revision;
            }
            else if (trenchCourses.Count>0 && trenchCourses.Remove(record)) record.ClearCourse();
            return false;
        }

        // False while there is more to look at than the work given. Until then the old way stays, or the shortest
        // road where there is none.
        bool LookForWay(Group record,ref bool covered,ref int work)
        {
            var hull=record.Stats.VehicleFor(record.Equipment);
            bool resume=sought.unit==record && sought.to==record.Destination;
            if (!resume)
                sought=(record,record.Position,record.Destination,DrawnFire(record.Side).For(record.Stats,record.Equipment,
                    record.Reports[0].Injuries,record.Reports[0].Crew.CabHits,record.Details,record.Position,record.Destination,unit:record.Id,sneaks:Stealthy(record)),false,false);
            if (!sought.wanted)
            {
                var fire=sought.fire;
                bool open=record.CourseRevision>=0 && record.Course.Count>0;
                var from=record.Position;
                for (int i=0;open && i<record.Course.Count;i++)
                {
                    open=Map.Routes.OpenSegment(from,record.Course[i],record.Stats.Travel,tracked:hull?.Tracked==true);
                    from=record.Course[i];
                }
                sought.bare=!open;
                if (open)
                {
                    int traced=fire?.Traced ?? 0;
                    fire?.Allow(Mathf.Max(0,work)/Routes.SightCost);
                    float cost=fire?.Way(record.Position,record.Course,0) ?? Map.Routes.Ride(record.Position,record.Course,0,hull);
                    bool straight=record.Stats.Human && record.Course.Count>1 &&
                        KnownFire.StraightWalk(Map.Routes,record.Position,record.Course[^1],fire,cost);
                    work-=Routes.SightCost*((fire?.Traced ?? 0)-traced);
                    bool told=fire?.Short!=true;
                    fire?.Allow(-1);
                    if (!told) return false;
                    open=!KnownFire.Worse(ref record.CourseCost,cost) && !straight;
                }
                work-=WayWork/16;
                if (open) return Settle(covered);
                if (record.Stats.Human && record.Purpose==MovePurpose.Direct && Map.CutWeight(record.Position)>0 &&
                    trenchPaths.RunnerPath(Map,record.Position,record.Destination,record.Course,out _,record.Side))
                {
                    covered=true;
                    record.CourseCost=0;
                    return Settle(covered);
                }
                sought.wanted=true;
                resume=false;
            }
            bool? found=Map.Routes.PlanShown(sought.from,sought.to,record.Stats.Travel,soughtWay,record.TrenchPosts!=null,
                sought.fire,hull,resume,ref work);
            if (found.HasValue || sought.bare && soughtWay.Count>0)
            {
                record.Course.Clear();
                record.Course.AddRange(soughtWay);
            }
            if (!found.HasValue) return false;
            record.CourseCost=0;
            return Settle(covered);

            bool Settle(bool hidden)
            {
                // A runner's trench hides him.
                if (hidden) record.CourseFire.Clear();
                else FireOn(record.Position,record.Course,hull,sought.fire,record.CourseFire);
                sought=default;
                record.CourseRevision=Map.Routes.Revision;
                record.CourseReview=Ticks+Production.TicksPerSecond;
                return true;
            }
        }

        void PassBends(Group record,bool covered)
        {
            int passed=0;
            while (passed+1<record.Course.Count && (record.Position-record.Course[passed]).sqrMagnitude<12 &&
                (covered ? TrenchWalk.Open(Map,record.Position,record.Course[passed+1]) :
                    Map.Routes.OpenSegment(record.Position,record.Course[passed+1],record.Stats.Travel)))
                ++passed;
            if (passed>0) record.Course.RemoveRange(0,passed);
        }

        // Vehicles ordered in file should take the same street to the next
        // bend. A separate shortest path to each parking spot splits the file.
        readonly List<Section> column=new();
        readonly List<Vector2> bends=new();
        List<Vector2> Column(Section team,Vector2 goal)
        {
            var start=team.Position;
            if (team.Supply!=null || team.Leader.Backing || (goal-start).sqrMagnitude<24*24 ||
                !Map.Routes.Free(goal,Travel.Wheel)) return null;
            var axis=(goal-start).normalized;
            var desk=Desk(team.Side);
            var roads=Map.Routes;
            int issued=desk.Units[team.Id].OrderedAt;
            column.Clear();
            column.Add(team);
            Section Next(Section current,bool forward)
            {
                var at=current.Position;
                var destination=desk.Units[current.Id].Destination;
                float best=20*20;
                Section choice=null;
                foreach (var other in Teams(team.Side))
                {
                    if (other==current || other.Wiped || other.Safe || other.Stats.Travel!=Travel.Wheel) continue;
                    var order=desk.Units[other.Id];
                    if (order.OrderedAt!=issued || order.Order!=Intent.Move || order.Purpose!=MovePurpose.Direct) continue;
                    var gap=forward ? other.Position-at : at-other.Position;
                    if (gap.sqrMagnitude>=best || column.Contains(other) ||
                        Vector2.Dot(gap,forward ? current.Leader.Facing : other.Leader.Facing)<gap.magnitude*.8f ||
                        (order.Destination-destination).sqrMagnitude>20*20 ||
                        Vector2.Dot(order.Destination-other.Position,axis)<24) continue;
                    best=gap.sqrMagnitude;
                    choice=other;
                }
                if (choice!=null) column.Add(choice);
                return choice;
            }
            guidePath.Clear();
            var front=team;
            while (Next(front,true) is { } ahead)
            {
                guidePath.Add(ahead.Position);
                front=ahead;
            }
            int approach=guidePath.Count;
            guidePath.Add(goal);
            var tail=team;
            while (Next(tail,false) is { } behind)
            {
                guidePath.Insert(approach,desk.Units[behind.Id].Destination);
                tail=behind;
            }
            if (guidePath.Count<2 || !roads.OpenSegment(front.Position,guidePath[approach],Travel.Wheel,true) ||
                // Round a gun every driver finds his own way.
                team.Leader.Fears(goal)?.Quiet(front.Position,guidePath[approach])==false) return null;
            var from=start;
            for (int i=0;i<guidePath.Count;i++)
            {
                var to=guidePath[i];
                if (!roads.OpenSegment(from,to,Travel.Wheel,true))
                {
                    if (!roads.Spare || !roads.Plan(from,to,Travel.Wheel,bends,true,null,hull:team.Vehicle)) return null;
                    guidePath.RemoveAt(i);
                    guidePath.InsertRange(i,bends);
                    i+=bends.Count-1;
                }
                from=to;
            }
            float widest=0;
            foreach (var unit in column) widest=Mathf.Max(widest,Routes.WreckSize(unit).y);
            roads.KeepRight(Map,start,guidePath,widest);
            return guidePath;
        }

        // How much ground a squad on foot takes up around its middle. Six people are about seven metres wide.
        internal static float Camp(Profile squad) => squad.Members>=6 ? 3.5f : 2.6f;
        // Room to walk between two parked hulls, and to steer out from behind one.
        const float Between=1;

        // Whether one of ours stands there already, or will when he arrives. Hulls count with their outlines, squads with
        // their circles. A squad has no outline of its own: its people find their places round a hull.
        // Those who are being sent off together leave their places, and count where this order puts them, once it has.
        // Without the others only these count.
        internal bool Taken(Section s,in Routes.Strip body,List<MovePlace> together=null,bool others=true)
        {
            bool human=s.Stats.Human;
            var area=body;
            if (together!=null)
                foreach (var p in placed)
                    if (Meets(p.Unit.Stats,p.Unit.Vehicle,p.Point,p.Facing==default ? area.Axis : p.Facing)) return true;
            if (!others) return false;
            if (!human && s.Company.Inbound.Reserved(s.Role,body.Center)) return true;
            if (together!=null)
            {
                foreach (var (other,at,facing) in bystanders)
                    if (!With(other) && Meets(other.Stats,other.Vehicle,at,facing)) return true;
                return false;
            }
            foreach (var other in Teams(s.Side))
                if (!With(other) && Stands(other,out var at,out var facing) && Meets(other.Stats,other.Vehicle,at,facing)) return true;
            return false;

            // A fully seated squad reports its carrier's position. It takes up no room beside it.
            bool With(Section other) => other==s || other.Pickup==s || other.Riding==s && !other.Dismounting;

            bool Meets(Profile other,VehicleSpec vehicle,Vector2 at,Vector2 facing)
            {
                if (!other.Human) return area.Gap(at,facing,Routes.WreckSize(other,vehicle))<(human ? BodyGap : Between);
                float room=Camp(other)+(human ? Camp(s.Stats) : 0);
                return area.Away(at)<room*room;
            }
        }

        // Where it takes up room, if it does.
        bool Stands(Section team,out Vector2 at,out Vector2 facing)
        {
            at=facing=default;
            // One man on his own is no squad. The others find their places round him.
            if (team.Wiped || team.Safe || team.Isolated || team.Stats.Unarmed) return false;
            // Sent somewhere else, it counts where it is going, also while the word is still on the radio.
            var order=Desk(team.Side).Units[team.Id];
            var sent=team.AwaitingOrder(order) ? order.PendingMove : null;
            if (sent==null && (team.Garrison!=null || team.Work!=null)) return false;
            bool parked=!team.Stats.Human && sent==null && Parked(team);
            var heading=sent?.heading ?? team.Heading;
            at=parked ? team.Position : sent!=null ? order.Destination : team.Destination;
            facing=parked || heading==Vector2.zero ? team.Leader.Facing : heading;
            return true;
        }

        // A squad sent where another of ours stands or is heading forms up at the nearest free place.
        Vector2 Alongside(Section s,Vector2 at)
        {
            bool Room(Vector2 p) => !Taken(s,new Routes.Strip(p,Vector2.right,Vector2.zero));
            if (!s.Stats.Human || Room(at)) return at;
            // Beside the squad already there, as seen by whoever comes: its file may still lie along the way in, and nobody runs through it.
            var toward=Desk(s.Side).Units[s.Id].Position-at;
            toward=toward.sqrMagnitude>0 ? toward.normalized : Vector2.right;
            var across=Vector2.Perpendicular(toward);
            for (float ring=1;ring<=32;ring++)
                for (int k=0;k<16;k++)
                {
                    var turn=Routes.Around(Production.Spread(k));
                    var p=at+(across*turn.x-toward*turn.y)*ring;
                    if (Map.Size.Inside(p,2) && Map.Routes.Free(p,s.Stats.Travel) && Room(p)) return p;
                }
            return at;
        }

        public static int Price(Works type, float length = 0)
        {
            var plan = Blueprint.Of(type);
            return plan.Line ? Mathf.CeilToInt(length)*plan.Cost : plan.Cost;
        }

        // Use the same crew as Book. Selecting a squad is not an order to help an excavator.
        public (int alone,int squad) BuildTimes(Works type,float length,Group squad,Vector2 at,Structure host=null,float yaw=0,
            List<Group> diggers=null,List<Vector2> path=null)
        {
            int alone=BuildSeconds(type,length,null,at,host,yaw:yaw);
            bool placed=Map.Size.Inside(at);
            var machine=!placed ? null : squad?.Role==Role.Mole ? Team(squad) : Excavator(quote).team;
            if (machine!=null && (quote.Plan.Placeable || !Manned(quote)))
            {
                var driver=Desk(machine.Side).Units[machine.Id];
                if (quote.Line && path is { Count:>1 })
                {
                    quote.Path.AddRange(path);
                    quote.Measure();
                    quote.BeginNear(machine.Position);
                }
                if ((!quote.Line || quote.Path.Count>1) && WorkPad(quote,machine,WorkFace(quote),out var pad))
                    alone=WorkEta(quote,driver,DispatchTime(driver,pad),null,0);
                else alone+=DispatchTime(driver,at);
                quote.Start=at;
            }
            if (!BuildsByHand(type,squad)) return (alone,alone);
            int arrival=placed ? DispatchTime(squad,at) : 0;
            if (type==Works.Trench)
            {
                // The diggers spread along the cut. Their average station is halfway along it.
                if (placed) arrival+=Mathf.CeilToInt(Laws.MarchTime(squad.Stats.Speed,length*.5f,squad.Tired));
                if (diggers is { Count:>1 })
                {
                    int people=0;
                    float hands=0;
                    foreach (var g in diggers)
                        if (BuildsByHand(type,g)) hands+=DiggingHands(length,g,ref people);
                    if (people>0) return (alone,arrival+quote.SecondsLeft(CrewSeconds(Of(squad.Side),quote,hands,0,0)));
                }
            }
            return (alone,WorkEta(quote,squad,arrival,null,0));
        }

        int DispatchTime(Group crew,Vector2 at) => WaySeconds(crew,at)+
            Mathf.CeilToInt(Siltline.Radio.OrderDelay(Of(crew.Side),crew.Position,crew)*Step);

        internal int WaySeconds(Group crew,Vector2 at)
        {
            if (!Map.Size.Inside(at)) return 0;
            var truck=Team(crew).Vehicle;
            float distance=crew.EnRoute && crew.Destination==at && crew.Course.Count>0 ?
                Map.Routes.Ride(crew.Position,crew.Course,0,truck) : Map.Routes.Ride(crew.Position,at,truck);
            if (crew.Stats.Human) return Mathf.CeilToInt(Laws.MarchTime(crew.Stats.Speed,distance,crew.Tired));
            // Ride already charges for soil and grade. Starts and turns cost a share of
            // the ordinary drive, not of the extra time spent pulling through mud.
            float travel=distance/truck.Speed;
            float cruise=Mathf.Min(travel,Vector2.Distance(crew.Position,at)/truck.OffRoadSpeed);
            return Mathf.CeilToInt(travel+cruise*(1/Laws.Underway-1));
        }

        // The same work as an order booked now for a squad or one excavator, on a building that stands already, and
        // with one more squad that helps.
        readonly Assignment quote=new();
        public int BuildSeconds(Works type,float length,Group crew,Vector2 at,Structure host=null,Group helpers=null,float yaw=0)
        {
            quote.Path.Clear();
            quote.Type=type;
            quote.Side=crew?.Side ?? Own.Side;
            quote.Start=at;
            quote.Yaw=yaw;
            quote.Length=length;
            quote.Building=host;
            quote.Staff=quote.StaffNeeded;
            quote.Builders=BuildsByHand(type,crew) ? Team(crew) : null;
            return WorkSeconds(quote,helpers,crew?.Role==Role.Mole ? Team(crew) : null);
        }

        public string BuildError(Works type) => CheckBuild(Own,type).Error;
        // A squad can do this in the excavator's place, not only beside it. It comes out of a house for it, but not to sandbag another.
        internal bool BuildsByHand(Works type,Group crew) =>
            crew!=null && crew.Role!=Role.Mole && Blueprint.Of(type).CanLead(crew.Role) && Able(crew) &&
            crew.Boarding==null && (Blueprint.Of(type).Placeable || Team(crew).Garrison==null) && !Engineering.Working(crew);

        // A line card quotes a single metre. CheckLine prices the resolved path.
        internal OrderCheck CheckBuild(Force f,Works type)
        {
            var plan=Blueprint.Of(type);
            if (Winner!=0) return new OrderCheck("Battle over");
            return plan.Placeable ? f.Payable(plan.Cost,plan.Staff) : new OrderCheck("Choose a building to fortify");
        }

        // A building at a point, or a straight line from a to b.
        public string CheckWork(Works type, Vector2 a, Vector2 b, float yaw = 0)
        {
            if (Blueprint.Of(type).Line) return CheckPath(type,Endpoints(a,b));
            return BuildError(type) ?? Placement(Own,type,a,yaw);
        }

        // Validate the resolved path, including any joins.
        public string CheckPath(Works type, List<Vector2> path)
        {
            string error = CheckBuild(Own,type).Error;
            if (error != null) return error;
            return PlanLine(Own,type,path,out _,out _,out _,type==Works.Trench ? staffAccess : null);
        }

        static bool InRect(Vector2 p, Vector2 at, float yaw, float width, float depth, float gap)
        {
            float hw=width*.5f+gap, hd=depth*.5f+gap;
            float reach=hw+hd;
            if (DistanceSquared(p,at)>reach*reach) return false;
            var local = Footprint.ToLocal(p,at,yaw);
            return Mathf.Abs(local.x)<=hw && Mathf.Abs(local.y)<=hd;
        }

        // The ground a base, depot or outpost holds, and a unit in the field.
        public static float BaseReach(Site site) => site.MainYard ? 60 : site.Plan.BaseReach;
        public const float PresenceReach = 30;
        // An armed enemy this close stops the work: a crew putting up a building stands in the open, one at its own cover does not.
        internal const float BuildingStandoff = 25, DefenceStandoff = 8;

        static Person WorkLeader(Section team) =>
            !team.Stats.Unarmed && !team.Isolated && !team.Wiped && team.Leader is { Mobile:true, Crew:{ Disabled:false } } leader ? leader : null;

        static bool CanSupportWork(Section team) => WorkLeader(team)!=null;

        // Only recent reports can hold up construction or turn a new gun.
        internal bool NearestThreat(Force f, Vector2 p, float within, out Vector2 threat,bool nearest=true)
        {
            threat = p;
            float best = within*within;
            bool found = false;
            foreach (var c in Desk(f.Side).Contacts.Values)
            {
                float d = DistanceSquared(c.Position,p);
                if (d<best && c.Located(Ticks))
                {
                    threat=c.Position;
                    if (!nearest) return true;
                    best=d;
                    found=true;
                }
            }
            return found;
        }


        // What a crew there has to reckon with: the nearest armed enemy on record who can hit it from where he was seen.
        internal string Danger(Force f,Vector2 at)
        {
            float best=float.PositiveInfinity;
            foreach (var c in Desk(f.Side).Contacts.Values)
                if (Commander.Armed(c) && c.Located(Ticks) && Vector2.Distance(c.Position,at) is var d && d<best && d<=c.Coverage) best=d;
            return best<float.PositiveInfinity ? $"Enemy reported {Mathf.RoundToInt(best)} m away" : null;
        }

        // The most height a footprint may span: buildings a fifth of their
        // length, dug-in defences nearly a third, never less than 70 cm.
        static float Size(Blueprint plan) => plan.Line ? 2 : Mathf.Max(plan.Width,plan.Depth);
        static float Grade(Blueprint plan) => Mathf.Max(.7f/Size(plan),plan.Defence ? .3f : .2f);
        static float Steepness(Blueprint plan) => Grade(plan)*Size(plan);

        // Why a point of ground can't take work: a building or scenery.
        readonly string[] defenceBlocks=new string[Blueprint.Catalog.Length];
        // The refusal is asked for every frame the pointer rests on a blocked spot.
        static readonly Dictionary<string,string> blockedBy=new();
        static string BlockedBy(string name) =>
            blockedBy.TryGetValue(name,out var text) ? text : blockedBy[name]="Blocked by "+name;
        string Blocker(Force f,Vector2 p)
        {
            if (Map.Routes.Crossing(p)!=null) return "This would block the bridge";
            foreach (var b in Map.Structures)
                if (b.Contains(p,.3f)) return BlockedBy(KnownSiteName(b.Service,f.Side) ?? b.Name);
            foreach (var line in Map.Defences)
                if (Battlefield.DistanceToLine(p,line.a,line.b)<JoinReach) return defenceBlocks[(int)line.type]??="Blocked by "+Blueprint.Of(line.type).Name.ToLowerInvariant();
            return "Blocked by rocks or fences";
        }

        // Whether one point of ground could take this kind of work: the tint
        // under the build tool. The full footprint is checked by Placement.
        public string GroundAt(Works type, Vector2 p)
        {
            var plan = Blueprint.Of(type);
            var f = Own;
            if (!Map.Size.Inside(p,1)) return "Too close to the edge";
            if (!plan.Line && Map.OnRoad(p)) return "On a road";
            if (!Map.Routes.Buildable(p) && !(plan.Line && type!=Works.Trench && OnDefence(f.Side,p,out _))) return Blocker(f,p);
            if (type != Works.Trench && Map.CutWeight(p) > .45f) return "A trench is in the way";
            if (DeliveryLane(p,.2f)) return "This would block the supply road";
            const float span = 1.5f;
            float h = Map.Natural(p);
            float rise = Mathf.Max(Mathf.Abs(Map.Natural(p+new Vector2(span,0))-h),Mathf.Abs(Map.Natural(p+new Vector2(0,span))-h));
            return rise > Grade(plan)*span ? "Too steep" : null;
        }

        readonly string[] plannedBlocks=new string[Blueprint.Catalog.Length];
        string PlannedBlock(Blueprint plan) =>
            plannedBlocks[(int)plan.Type]??="Blocked by planned "+plan.Name.ToLowerInvariant();

        // Whether a building fits: open, fairly level ground, off the roads and clear of other buildings, planned work,
        // trenches and the delivery lanes. People standing on the spot are no
        // obstacle; they step aside when the work is placed.
        internal string Placement(Force f, Works type, Vector2 at, float yaw,bool clearGrowth=true,bool finishing=false,Structure nest=null)
        {
            var plan = Blueprint.Of(type);
            float radius=plan.Radius;
            if (!Map.Size.Inside(at,radius+1)) return "Too close to the edge";
            if (plan.Pad) return Helicopters.PadError(f,at,finishing,yaw);
            return PlotError(f,plan,at,yaw,clearGrowth,finishing,nest);
        }

        internal const string TrenchInWay="A trench is in the way";
        [LanLocal("Worked out anew for every order")] readonly List<Vector2> gunWay=new(7);
        string PlotError(Force f,Blueprint plan,Vector2 at,float yaw,bool clearGrowth,bool finishing,Structure nest)
        {
            var type=plan.Type;
            float radius=plan.Radius;
            bool Overlaps(Vector2 center,float angle,Blueprint other)
            {
                if (other.Pad)
                {
                    if ((center-at).magnitude<Landing.PadRadius+radius) return true;
                    center=Landing.Bay(center,angle);
                    other=Blueprint.PadBay;
                }
                const float gap=Blueprint.Gap;
                // Both rectangles grow on both axes. Bound their corners before rotating either.
                float reach=radius+(other.Width+other.Depth)*.5f+2*gap;
                return DistanceSquared(at,center)<=reach*reach &&
                    Footprint.Overlap(at,yaw,plan.Width,plan.Depth,center,angle,other.Width,other.Depth,gap);
            }
            // Only interactive placement needs a blocker name. Search and completion just test eligibility.
            bool explain=clearGrowth && !finishing;
            foreach (var side in sides)
                foreach (var site in side.Sites)
                    if (!site.Gone && Overlaps(site.Position,site.Yaw,site.Plan))
                        return explain ? BlockedBy(KnownSiteName(site,f.Side) ?? "another building") : "Obstructed";
            bool gun=plan.Gun;
            Assignment through=null;
            bool inLine=gun && clearGrowth && InLine(f,plan,at,yaw,gunWay,out through);
            if (gun && !inLine && Map.CutWeight(at)>.45f) return TrenchInWay;
            bool linked=nest is { LinkedEntrance:true };
            var lip=linked ? new TrenchHub(Blueprint.Of(Works.MGNest),at,yaw,f.Side).GunCutEnd : default;
            float hw = plan.Width*.5f+.4f, hd = plan.Depth*.5f+.4f;
            var right=Footprint.ToWorld(Vector2.right,Vector2.zero,yaw);
            var forward=Vector2.Perpendicular(right);
            float low = float.MaxValue, high = float.MinValue;
            for (float z = -hd; z <= hd+.01f; z += .9f)
            for (float x = -hw; x <= hw+.01f; x += .9f)
            {
                var p = at+(right*x+forward*z);
                bool inner = Mathf.Abs(x) <= hw-.4f && Mathf.Abs(z) <= hd-.4f;
                if (inner && Map.OnRoad(p)) return "On a road";
                if (clearGrowth ? !Map.Routes.Buildable(p) : !Map.Routes.Free(p,Travel.Foot))
                {
                    // Only the cells already reserved by this gun may be reused.
                    if (nest==null || !nest.OwnsCell(p)) return explain ? Blocker(f,p) : "Obstructed";
                }
                // Only the exterior padding at the rear doorway may overlap an existing apron.
                bool entrance=gun && z<-plan.Depth*.5f && Mathf.Abs(x)<=TrenchBanks.StepWidth;
                // The dug passage has sloping banks wider than the doorway. Reuse
                // its full brush, but reject any deeper cut from another trench.
                if (!entrance && !inLine)
                {
                    float cut=Map.CutWeight(p);
                    if (cut>.45f && (!linked || cut>Battlefield.CutDepth(p,nest.Door,lip)+.001f)) return TrenchInWay;
                }
                if (DeliveryLane(p,.2f)) return "This would block the supply road";
                float h = Map.Natural(p);
                if (h < low) low = h;
                if (h > high) high = h;
            }
            if (high-low > Steepness(plan)) return "Too steep";
            if (finishing) return null;
            if (inLine && PathError(f,Works.Trench,gunWay,true,new TrenchHub(plan,at,yaw,f.Side)) is string blocked) return blocked;
            foreach (var job in f.Works)
            {
                if (job==through) continue;
                if (!job.Line)
                {
                    if (Overlaps(job.Start,job.Yaw,job.Plan)) return PlannedBlock(job.Plan);
                    continue;
                }
                float pad=job.Plan.Width*.5f;
                float reach=job.Length+radius+pad*2;
                if ((job.Start-at).sqrMagnitude>reach*reach) continue;
                // Test each full segment in footprint space, including its final
                // fraction of a metre. Don't walk the whole path for each sample.
                Vector2 Local(Vector2 p) => new(Vector2.Dot(p-at,right),Vector2.Dot(p-at,forward));
                var a=Local(job.Start);
                float dx=plan.Width*.5f+pad, dz=plan.Depth*.5f+pad;
                for (int i=1;i<job.Path.Count;i++)
                {
                    var b=Local(job.Path[i]);
                    var mid=(a+b)*.5f;
                    var half=(b-a)*.5f;
                    if (Mathf.Abs(mid.x)<=dx+Mathf.Abs(half.x) && Mathf.Abs(mid.y)<=dz+Mathf.Abs(half.y) &&
                        Mathf.Abs(mid.x*half.y-mid.y*half.x)<=dx*Mathf.Abs(half.y)+dz*Mathf.Abs(half.x))
                        return PlannedBlock(job.Plan);
                    a=b;
                }
            }
            return null;
        }

        // The free-standing orientation when the player hasn't turned the model.
        float DefaultYaw(Works type, Vector2 at, float fallback)
        {
            var plan = Blueprint.Of(type);
            var f = Own;
            if (!plan.Garrison) return fallback;
            var toward=NearestThreat(f,at,150,out var seen) ? seen-at : Map.Outward(f.Side,at);
            // A gun pit's front and a bunker's slit face +z.
            return toward.sqrMagnitude > .01f ? BattleMath.Atan2(toward.x,toward.y)*Mathf.Rad2Deg : fallback;
        }

        // Bound generated bends and validation work, allowing a stroke across both map axes.
        int LineLimit => Map.Width+Map.Height;
        const string LineTooLong="Split this line into shorter orders";
        static float MinimumLine(Works type,bool linked=false) => type==Works.Trench && !linked ? 3 : .5f;

        // A hit on leg i is the first rejected sample from route[i-1] to route[i]. Length errors have no hit.
        public string InspectLine(Works type,List<Vector2> route,List<bool> validSegments,
            List<(int leg,Vector2 point)> obstructions=null)
        {
            validSegments.Clear();
            obstructions?.Clear();
            if (route==null || route.Count<2) return "Drag a line";
            if (!Blueprint.Of(type).Line)
            {
                for (int i=1;i<route.Count;i++) validSegments.Add(false);
                return "Choose a line";
            }
            bool link=type==Works.Trench && Join(Own,route,false).Attached && Join(Own,route,true).Attached;
            string error=PathError(Own,type,route,link,valid:validSegments,obstructions:obstructions);
            if (error!=null || !link || !Covered(Own,route)) return error;
            for (int i=0;i<validSegments.Count;i++) validSegments[i]=false;
            return "Already connected";
        }

        string PathError(Force f,Works type,List<Vector2> path,bool link=false,TrenchHub? draft=null,List<bool> valid=null,
            List<(int leg,Vector2 point)> obstructions=null)
        {
            float length=Assignment.PathLength(path);
            float minimum=MinimumLine(type,link);
            bool tooShort=length<minimum;
            string first=!float.IsFinite(length) ? "Invalid line" :
                tooShort ? (minimum<1 ? "Drag at least 0.5 m" : "Drag at least 3 m") :
                length>LineLimit ? LineTooLong : null;
            if (first!=null && valid==null) return first;
            float walked=0;
            for (int i=1;i<path.Count;i++)
            {
                var a=path[i-1];
                var b=path[i];
                float leg=Vector2.Distance(a,b);
                walked+=leg;
                string error;
                if (!float.IsFinite(leg) || walked>LineLimit || tooShort) error=first;
                else
                {
                    error=SegmentError(f,type,a,b,leg,draft,out var point);
                    if (error!=null) obstructions?.Add((i,point));
                }
                if (valid==null && error!=null) return error;
                valid?.Add(error==null);
                first??=error;
            }
            return first;
        }

        // Keep site and queue order for overlapping blockers. A rotated corner can
        // reach the plan radius plus padding on both axes.
        readonly List<(Vector2 at,float yaw,Blueprint plan,float gap,Site site)> lineBlocks=new(8);
        void CollectLineBlocks(Force f,Vector2 a,Vector2 b,Blueprint plan,Site entrance)
        {
            lineBlocks.Clear();
            var low=Vector2.Min(a,b);
            var high=Vector2.Max(a,b);
            void Consider(Vector2 at,float yaw,Blueprint other,Site site=null)
            {
                float gap=plan.Type==Works.Trench ? plan.Width*.5f : site!=null ? .6f : .4f;
                float reach=(other.Pad ? Landing.Reach : other.Radius)+2*gap;
                if (at.x<low.x-reach || at.x>high.x+reach || at.y<low.y-reach || at.y>high.y+reach) return;
                lineBlocks.Add((at,yaw,other,gap,site));
            }
            foreach (var side in sides)
                foreach (var site in side.Sites)
                    if (site!=entrance && !site.Gone) Consider(site.Position,site.Yaw,site.Plan,site);
            foreach (var job in f.Works)
                if (!job.Line && (job.Building==null || job.Hardening)) Consider(job.Start,job.Yaw,job.Plan);
        }

        // A line of defences that ends on one of our own finished ones. They become one wall.
        const float JoinReach=1.7f;
        bool OnDefence(int side,Vector2 at,out bool wire)
        {
            wire=false;
            foreach (var line in Map.Defences)
            {
                if (line.side!=side || DistanceSquared(at,Battlefield.NearestOnLine(at,line.a,line.b))>.0025f) continue;
                wire=line.type==Works.Wire;
                return true;
            }
            return false;
        }

        internal static int LineSteps(float leg) => Mathf.Max(1,Mathf.CeilToInt(leg/.8f));

        string SegmentError(Force f,Works type,Vector2 a,Vector2 b,float leg,TrenchHub? draft,out Vector2 p)
        {
            var plan=Blueprint.Of(type);
            bool cut=type==Works.Trench;
            bool wireA=false,wireB=false;
            bool joinA=!cut && OnDefence(f.Side,a,out wireA), joinB=!cut && OnDefence(f.Side,b,out wireB);
            bool Joined(Vector2 q) =>
                joinA && DistanceSquared(q,a)<JoinReach*JoinReach && Map.Routes.BuildableAtWall(q,wireA) && (!wireA || Map.StructureAt(q,.3f)==null) ||
                joinB && DistanceSquared(q,b)<JoinReach*JoinReach && Map.Routes.BuildableAtWall(q,wireB) && (!wireB || Map.StructureAt(q,.3f)==null);
            var entrance=cut && Map.CutWeight(a)>=Battlefield.TrenchFloor ? RingSpur(f,a,b) : null;
            int steps=LineSteps(leg);
            for (int k=0;k<=steps;k++)
            {
                p=Vector2.Lerp(a,b,(float)k/steps);
                if (!Map.Size.Inside(p,1)) return "Too close to the edge";
                if (!Map.Routes.Buildable(p) && !Joined(p)) return Blocker(f,p);
                if (!cut && Map.CutWeight(p)>.45f) return TrenchInWay;
                if (draft.HasValue && draft.Value.Contains(p,plan.Width*.5f)) return "Blocked by new building";
                if (DeliveryLane(p,0)) return "This would block the supply road";
                if (k==0) CollectLineBlocks(f,a,b,plan,entrance);
                foreach (var block in lineBlocks)
                    if (block.plan.Pad ? (p-block.at).magnitude<=Landing.PadRadius+block.gap ||
                        Landing.InBay(p,block.at,block.yaw,block.gap) :
                        InRect(p,block.at,block.yaw,block.plan.Width,block.plan.Depth,block.gap))
                        return block.site==null ? PlannedBlock(block.plan) :
                            BlockedBy(KnownSiteName(block.site,f.Side) ?? "another building");
            }
            p=default;
            return null;
        }

        // Player placement at a point, or along a straight line (hotkeys and checks).
        readonly Group[] singleBuilder=new Group[1];
        public string Commission(Works type, Vector2 a, Vector2 b, Group selected = null, float yaw = 0)
        {
            var path=Blueprint.Of(type).Line ? Endpoints(a,b) : null;
            singleBuilder[0]=selected;
            return Commission(type,a,path,yaw,selected==null ? null : singleBuilder);
        }

        // Selections and shift never replace a unit's field orders.
        public string Commission(Works type,Vector2 at,List<Vector2> path,float yaw,IList<Group> builders=null,bool queue=false,
            int side=1,TrenchShape shape=TrenchShape.Drawn) =>
            Commission(Of(side),type,at,path,yaw,builders,queue,shape).Error;

        internal OrderCheck Commission(Force f,Works type,Vector2 at,List<Vector2> path,float yaw,IList<Group> crews=null,
            bool queue=false,TrenchShape shape=TrenchShape.Drawn,bool joined=false)
        {
            var plan=Blueprint.Of(type);
            bool cutting=type==Works.Trench;
            var result=CheckBuild(f,type);
            if (!result.Success) return result;
            List<Vector2> route=null;
            if (plan.Line)
            {
                // Walls borrow the input. Resolved cuts can reuse the access preview until copied below.
                result=CheckLine(f,type,path,out route,out _,out _,cutting ? staffAccess : null,shape:shape);
                if (!result.Success) return result;
            }
            else
            {
                var error=Placement(f,type,at,yaw);
                if (error!=null) return new OrderCheck(error);
                // Without the way round behind it, a nest would only cut the trench in two.
                if (!joined && InLine(f,plan,at,yaw,gunWay,out _)) return new OrderCheck(TrenchInWay);
                if (plan.Pad && Helicopters.ParkedAircraft(f,at)) return new OrderCheck(Landing.Occupied);
            }
            var job = new Assignment { Type = type, Side = f.Side, Yaw = yaw, Start = at, End = at };
            if (plan.Line)
            {
                job.Path.AddRange(route);
                job.Measure();
            }
            Book(f,job,crews,queue);
            return new OrderCheck(null,warning:Danger(f,job.Focus));
        }

        // The squad that will do this by hand. Everybody who is selected digs a trench, and the first of them leads.
        Group HandCrew(Force f,Works type,IList<Group> selection)
        {
            if (selection==null || type!=Works.Trench && selection.Count!=1) return null;
            foreach (var g in selection)
                if (g?.Side==f.Side && BuildsByHand(type,g)) return g;
            return null;
        }

        void Book(Force f,Assignment job,IList<Group> selection=null,bool queue=false)
        {
            job.Paid = job.Building!=null ? job.Plan.ConversionCost : Price(job.Type,job.Length);
            job.Staff = job.StaffNeeded;
            job.Funded = job.Paid==0 && job.Staff==0;
            f.AddWork(job);
            PayOrders(f);
            if (job.Building==null) Clear(f,job);
            // One selected crew that knows the work leads it. Other squads join only on an explicit help order, but a trench
            // has room for more.
            if (HandCrew(f,job.Type,selection) is Group lead) job.Builders=Team(lead);
            if (job.Builders!=null || selection is { Count:1 } && job.Plan.CanLead(selection[0].Role)) Help(job,selection,queue);
            if (job.Builders==null) DispatchExcavator(job);
        }

        // A bunker upgrade replaces the nest's footprint. Repairs and conversions keep it.
        static Structure ExistingFootprint(Assignment job) => job.Hardening ? null : job.Building;

        public Assignment WorkAt(Vector2 p)
        {
            foreach (var job in Own.Works)
                if (ExistingFootprint(job) is Structure host ? host.Contains(p,.4f) : job.AwayFromRest(p) < (job.Line ? 1.4f : .3f)) return job;
            return null;
        }

        // Carry the bay spacing across drag samples. Shift a whole span together
        // so a bend within it survives and the two returns stay parallel.
        void TrenchBays(List<Vector2> path,List<Vector2> result)
        {
            const float span=4, depth=1.5f;
            float length=Assignment.PathLength(path);
            result.Clear();
            if (length>LineLimit || length<2*span)
            {
                result.AddRange(path);
                return;
            }
            result.Add(path[0]);
            int edges=2*Mathf.FloorToInt(length/(2*span)), first=-1;
            float walked=0, next=span*.5f;
            for (int i=1;i<path.Count;i++)
            {
                var delta=path[i]-path[i-1];
                float leg=delta.magnitude;
                while (edges>0 && next<=walked+leg)
                {
                    var point=path[i-1]+delta*((next-walked)/leg);
                    result.Add(point);
                    if (first<0)
                    {
                        first=result.Count;
                        result.Add(point);
                    }
                    else
                    {
                        var shift=Vector2.Perpendicular(point-result[first]).normalized*depth;
                        for (int j=first;j<result.Count;j++) result[j]+=shift;
                        result.Add(point);
                        first=-1;
                    }
                    next+=span;
                    edges--;
                }
                walked+=leg;
                if (!result[result.Count-1].Equals(path[i])) result.Add(path[i]);
            }
        }

        // Fighting trenches zigzag, so nobody can fire straight down their length.
        // Each line gets its own uneven rhythm from where it starts: bays of 3.4 to
        // 5.8 m, set 0.75 to 1.7 m off the drawn line, mostly alternating sides.
        // The two ends stay on the drawn line, and the same drag always gives the
        // same trench.
        void Zigzag(List<Vector2> path,List<Vector2> result,bool mirror=false)
        {
            float length=Assignment.PathLength(path);
            result.Clear();
            if (!float.IsFinite(length) || length>LineLimit)
            {
                result.AddRange(path);
                return;
            }
            result.Add(path[0]);
            uint seed = (uint)(Mathf.RoundToInt(path[0].x*8)*73856093 ^ Mathf.RoundToInt(path[0].y*8)*19349663) | 1;
            float Next() => Dice.Roll(ref seed);
            int side = Next() < .5f ? 1 : -1;
            if (mirror) side=-side;
            // Sample in order so long freehand paths only traverse each leg once.
            float walked=0, next=Mathf.Lerp(3.4f,5.8f,Next());
            for (int i=1;i<path.Count && next<length-2.2f;i++)
            {
                var delta=path[i]-path[i-1];
                float leg=delta.magnitude;
                if (leg==0) continue;
                var tangent=delta/leg;
                while (next<=walked+leg && next<length-2.2f)
                {
                    var p=path[i-1]+tangent*(next-walked);
                    result.Add(p+Vector2.Perpendicular(tangent)*side*Mathf.Lerp(.75f,1.7f,Next()));
                    if (Next()>.2f) side=-side;
                    next+=Mathf.Lerp(3.4f,5.8f,Next());
                }
                walked+=leg;
            }
            result.Add(path[path.Count-1]);
        }

        static float SiteReachSquared(Assignment job,float margin)
        {
            float reach=(job.Line ? job.Length : job.Plan.Radius)+2*margin;
            return reach*reach;
        }

        // People standing on a new site step aside. While it goes up, anyone who
        // stops on it is moved off too; people passing through keep walking.
        // A trench is dug past people, but a parked vehicle leaves the digger room to work, once whoever is on the way
        // to it has boarded.
        void Clear(Force f, Assignment job)
        {
            float margin = job.Line ? job.Plan.Width*.5f+.4f : .9f;
            foreach (var team in Teams(f.Side))
            {
                bool foot=team.Stats.Travel==Travel.Foot;
                if (team.Safe || team.Isolated || foot && job.Type==Works.Trench || team.Expects(Ticks)) continue;
                // A vehicle stands on the site as soon as its nose does.
                var hull=foot ? Vector2.zero : Routes.WreckSize(team);
                float reachSquared=SiteReachSquared(job,margin+hull.x), clearance=foot ? 2 : hull.x+(job.Type==Works.Trench ? 6 : 1.5f);
                var leader=team.Leader;
                // Everyone takes their own shortest way off, so the leader moves
                // last: before it walks, nobody follows its path across the site.
                for (int i = team.People.Length-1; i >= -1; --i)
                {
                    var p = i >= 0 ? team.People[i] : leader;
                    if (i>=0 && p==leader || DistanceSquared(p.Position,job.Start)>reachSquared || !p.CanStepAside(Ticks) ||
                        job.Away(p.Position,out var nearest)-Reach(hull,p,nearest)>margin) continue;
                    p.Accept(Map,Aside(job,p.Position,nearest,team.Stats.Travel,clearance),p.LastOrder);
                }
            }
        }

        // How far a hull sticks out towards a point.
        static float Reach(Vector2 hull,Person p,Vector2 to)
        {
            var way=(to-p.Position).normalized;
            return hull.x*Mathf.Abs(Vector2.Dot(way,p.Facing))+hull.y*Mathf.Abs(Vector2.Dot(way,Vector2.Perpendicular(p.Facing)));
        }

        // Keep sites clear while they are built.
        void ClearSites(Force f)
        {
            if (Ticks%40 != 13) return;
            foreach (var job in f.Works)
                if (!job.Stalled && job.Building==null) Clear(f,job);
        }

        Vector2 Aside(Assignment job, Vector2 p, Vector2 nearest, Travel travel, float clearance)
        {
            Vector2 target;
            if (job.Line)
            {
                var away = p-nearest;
                if (away.sqrMagnitude < .01f) away = Vector2.Perpendicular(job.End-job.Start);
                target = nearest+away.normalized*(job.Plan.Width*.5f+clearance);
            }
            else
            {
                var local = Footprint.ToLocal(p,job.Start,job.Yaw);
                float hw = job.Plan.Width*.5f+clearance, hd = job.Plan.Depth*.5f+clearance;
                if (hw-Mathf.Abs(local.x) < hd-Mathf.Abs(local.y)) local.x = (local.x < 0 ? -1 : 1)*hw;
                else local.y = (local.y < 0 ? -1 : 1)*hd;
                target = Footprint.ToWorld(local,job.Start,job.Yaw);
            }
            return Map.Routes.Nearest(target,travel,out var free,5) ? free : target;
        }

        // Ground planned for work, so new units don't muster on it.
        bool Underfoot(Force f, Vector2 at, float radius)
        {
            foreach (var job in f.Works) if (job.Away(at) < radius+.5f) return true;
            return false;
        }

        internal const float ExcavatorReach=7.5f;

        // Our people in the building this is done on. They lend a hand from their posts while they have no enemy.
        internal static bool Manned(Assignment job) => job.Building is { Inside:>0 } house && house.Side==job.Side;

        int Indoors(Assignment job,out float hands)
        {
            int people=0;
            hands=0;
            if (Manned(job))
                foreach (var p in job.Building.Holders)
                {
                    if (p is not { AtPost:true, Mobile:true, Pinned:false, Target:null } || p.UnderFire(Ticks)) continue;
                    ++people;
                    hands+=Laws.Hands(p.Team.Role);
                }
            return people;
        }

        internal Group AssignedExcavator(Assignment job)
        {
            Group squad=null;
            foreach (var g in Desk(job.Side).Units)
                if (job.Plan.CanLead(g.Role) && g.Ready && !g.Disabled && (g.PendingWork==job || Team(g).Work==job))
                {
                    if (g.Role==Role.Mole) return g;
                    squad??=g;
                }
            return squad;
        }

        internal string ExcavatorStatus(Assignment job)
        {
            if (job.Excavating) return "Working";
            if (job.RetryAt>Ticks) return RoadRefusal(job);
            if (AssignedExcavator(job) is Group g) return g.Role switch
            {
                Role.Mole => g.WorkBlocked ? "Digger blocked" : "Digger en route",
                Role.Engineer => g.WorkBlocked ? "Engineers blocked" : "Engineers en route",
                _ => g.WorkBlocked ? "Squad blocked" : "Squad en route"
            };
            if (job.Builders!=null) return "Next for "+job.Builders.Call;
            if (!job.Plan.Placeable && Manned(job)) return "Squad in combat";
            return HasExcavator(Of(job.Side)) ? "Waiting for the digger" : job.Plan.CanLead(Role.Line) ? "Needs a squad" :
                job.Plan.CanLead(Role.Engineer) ? "Needs engineers" : "Recruit digger";
        }

        // How far off the work a machine stands, and how far ahead of the face of a line. Helpers walk round the work, so the
        // hull leaves them two metres. An arm on the tail turns behind the hull, so that stands farther ahead.
        const float Backing=1.5f;
        static float WorkStand(VehicleSpec machine) => machine.DigsAft ? 5.5f : Mathf.Max(4.35f,Routes.WreckSize(Profile.Roster[(int)Role.Mole],machine).x+2);
        // Beside a line it can swing its whole length round past the people who dig there.
        static float LineStand(VehicleSpec machine) => Mathf.Max(4.35f,Routes.WreckSize(Profile.Roster[(int)Role.Mole],machine).magnitude+1);
        // Along a line the arm turns so far behind the middle of a hull that has come round to it.
        static Vector2 Tail(Assignment job,VehicleSpec machine) => !job.Line ? Vector2.zero :
            (job.Along(Mathf.Min(job.Metres+1,job.Length))-job.Along(Mathf.Min(job.Metres,job.Length-1))).normalized*machine.Backhoe;
        static float WorkLead(VehicleSpec machine) => machine.DigsAft ? machine.Backhoe+1.5f : 2.5f;

        static Vector2 WorkFace(Assignment job) => job.Line ? job.Along(job.Metres) : job.Start;

        static float FaceDistance(Assignment job,Vector2 at,Vector2 face) => job==null || job.Line ?
            Vector2.Distance(at,face) : job.Away(at)-(ExistingFootprint(job)?.Radius ?? 0);

        // A reachable tile can still put the wheels on a guard or across a parked truck.
        // Only use friendly positions when choosing a shoulder, never unseen enemies.
        bool ClearWorkLane(Section machine,Vector2 pad,bool vehiclesOnly=false)
        {
            // Along a line only the place itself has to be free: the driver goes round whoever is parked on the way there.
            var start=vehiclesOnly ? pad : Vector2.MoveTowards(pad,machine.Position,12);
            foreach (var team in Teams(machine.Side))
            {
                if (team==machine || team.Safe || vehiclesOnly && team.Stats.Human) continue;
                foreach (var person in team.People)
                {
                    // A driver who has come no farther for three seconds stands in the way like one who has parked.
                    if (!person.Mobile || person.Inside || person.Walking && person.Driver is not { Still:>=60 }) continue;
                    float distance=DistanceSquared(pad,person.Position);
                    if (distance>18*18) continue;
                    if (distance<3*3) return false;
                    float room=team.Stats.Human ? 2 : Routes.WreckSize(team).x+2;
                    if (Battlefield.DistanceToLine(person.Position,start,pad)<room) return false;
                }
            }
            return true;
        }

        // Open ground on every side for an excavator's corners as it swings round.
        bool RoomToTurn(Vector2 at) => Map.Routes.OpenSegment(at-Vector2.right*1.5f,at+Vector2.right*1.5f,Travel.Wheel) &&
            Map.Routes.OpenSegment(at-Vector2.up*1.5f,at+Vector2.up*1.5f,Travel.Wheel);

        // Park off the footprint. For a moving cut, reach a few metres ahead
        // along its shoulder, going round obstructions on the normal wheel map.
        // Elsewhere: it stands at its last place and can't work from there.
        bool WorkPad(Assignment job,Section machine,Vector2 face,out Vector2 pad,bool elsewhere=false)
        {
            bool line=job?.Line==true;
            var from=machine.Position;
            var target=face;
            var direction=from-target;
            float lead=WorkLead(machine.Vehicle), stand=line ? LineStand(machine.Vehicle) : WorkStand(machine.Vehicle);
            if (line)
            {
                // Before the end of the line it stands as far past it.
                float past=job.Metres+lead-job.Length;
                target=past>0 ? job.Along(job.Length)+(job.Along(job.Length)-job.Along(job.Length-1)).normalized*past : job.Along(job.Metres+lead);
                direction=Vector2.Perpendicular(target-face);
                if (Vector2.Dot(direction,from-face)<0) direction=-direction;
            }
            if (direction.sqrMagnitude<.01f) direction=Vector2.right;
            direction.Normalize();
            // Of the two sides of a line it takes the one it can keep to farther, without standing in a bend with the line all round it.
            if (line && Follows(-direction)>Follows(direction)) direction=-direction;
            var across=Vector2.Perpendicular(direction);
            Vector2? tight=null, taken=null;
            var hull=Routes.WreckSize(machine);
            float radius=job==null || line ? 0 : ExistingFootprint(job)?.Radius ?? job.Plan.Radius;
            // Backing round can take a driver that much farther off.
            float farthest=ExcavatorReach-(machine.Vehicle.DigsAft && !line ? Backing : .4f);
            // A parked machine would block the guards of a trench.
            var tail=line ? Tail(job,machine.Vehicle) : default;
            bool InReach(Vector2 at) => FaceDistance(job,at-tail,face) is var off && off>=(line ? 2.8f : stand-1.55f) && off<=farthest &&
                (!line || job.Away(at)>=2.6f && ArmReaches(at)) && !Map.Routes.InTrench(at);
            // Once the hull lies along the line, an arm on the tail reaches only what is behind it.
            bool ArmReaches(Vector2 at) => !machine.Vehicle.DigsAft ||
                Vector2.Dot(at-face,tail.normalized)>=machine.Vehicle.Backhoe-job.Plan.Width*.5f;
            // Nobody is in the way there, and neither is the machine: a delivery would wait for it on its lane, and it for the delivery.
            // People would wait for it where another trench or building is still to come.
            bool Unclaimed(Vector2 at) => ClearWorkLane(machine,at,line) && !DeliveryLane(at,hull.magnitude) &&
                !Of(machine.Side).Works.Exists(other=>other!=job && other.AwayFromRest(at)<hull.magnitude);
            // Along a line the hull has to lie the way that goes. One that does already needs no room to swing round.
            bool lies=line && Vector2.Dot(machine.Leader.Facing,tail)>=machine.Vehicle.Backhoe*BattleMath.Cos(10*Mathf.Deg2Rad);
            // It stands well already.
            pad=from;
            if (!elsewhere && !line && InReach(from) && Unclaimed(from)) return true;
            // An arm on the tail reaches back and to the sides. Its driver goes by the work and stops with it beside him, so that
            // he has nothing left to turn: that is where a straight way in grazes the ring he stands on, and a little farther.
            bool passes=machine.Vehicle.DigsAft && !line;
            float graze=passes ? BattleMath.Acos(Mathf.Min(1,(radius+stand)/Mathf.Max(.1f,Vector2.Distance(from,target))))+Mathf.PI/12 : 0;
            // A roomier place is worth a few metres, not the drive round to the far side.
            for (int i=0;i<12 && (i<7 || !tight.HasValue);i++)
            {
                float angle=passes ? (i%2==0 ? 1 : -1)*(graze+i/2*Mathf.PI/6) : Production.Spread(i)*Mathf.PI/6;
                var axis=direction*BattleMath.Cos(angle)+across*BattleMath.Sin(angle);
                var ideal=target+axis*(radius+stand);
                // Beside a parked truck there is often room a step nearer. People helping with a line stand along it, and the machine works past them.
                if (!Map.Routes.NearestReachable(from,ideal,Travel.Wheel,out pad,3,at=>Serves(at) && Unclaimed(at)))
                {
                    if (!taken.HasValue && Map.Routes.NearestReachable(from,ideal,Travel.Wheel,out pad,3,Serves)) taken=pad;
                }
                // A grid detour can leave the backhoe facing across the line. Try the other shoulders first.
                else if (lies || (!line || pad==ideal) && Map.Routes.Open(pad,hull.magnitude)) return true;
                else tight??=pad;

                bool Serves(Vector2 at) => InReach(at) && (!elsewhere || (at-machine.Leader.Asked).sqrMagnitude>=hull.x*hull.x) &&
                    job?.Tried.Exists(stood=>(at-stood).sqrMagnitude<hull.x*hull.x)!=true &&
                    // On wheels nobody gets a step to one side.
                    (line || (at-from).sqrMagnitude>=4*4) && Map.Routes.HasRoom(at,hull) &&
                    !HullBlocked(hull,at,at,line || passes ? across : axis,wrecksOnly:true);
            }
            // In a crowded yard the normal traffic solver can still find a way round.
            tight??=taken;
            pad=tight??from;
            return tight.HasValue;

            float Follows(Vector2 side)
            {
                float end=job.Metres==0 ? job.Length : Mathf.Min(job.Length,job.Metres+WorkFrontage), hand=0;
                for (float along=job.Metres+lead;along<end+1;along++)
                {
                    var here=job.Along(Mathf.Min(along,job.Length));
                    var abreast=Vector2.Perpendicular(here-job.Along(Mathf.Min(along,job.Length)-1)).normalized*stand;
                    if (hand==0) hand=Mathf.Sign(Vector2.Dot(abreast,side));
                    var at=here+abreast*hand;
                    if (!Map.Routes.Free(at,Travel.Wheel) || Map.Routes.InTrench(at) || job.Away(at)<2.6f) return along;
                }
                return end+1;
            }
        }

        // A bank or a wreck edge is a single working face, without a building footprint.
        bool Reposition(Section team,Vector2 face,Assignment job=null)
        {
            if (!WorkApproach(job,team,face,out var pad,elsewhere:true) || (pad-team.Leader.Position).sqrMagnitude<=Person.AtPostSquared ||
                !team.Leader.Accept(Map,pad,team.LastOrder)) return false;
            team.Destination=pad;
            return true;
        }

        // Some hands build ahead of the front and others top out the courses just behind it.
        const float WorkFrontage=8, TopOut=2;
        static float BagStand => Battlefield.WallHalfWidth(Works.Sandbags)+.47f;
        const float BagTolerance=.1f;

        // How far a member stands from the stretch being worked on by so many hands.
        static float FrontDistance(Assignment job,Vector2 p,int hands,out Vector2 nearest)
        {
            bool bags=job.Type==Works.Sandbags;
            float from=bags ? job.Stretch(hands) : Mathf.Max(0,job.Metres-TopOut);
            float best=float.MaxValue, end=Mathf.Min(job.Length,bags ? from+hands : job.Metres+WorkFrontage);
            nearest=default;
            for (float at=from;at<end+1;at++)
            {
                var q=job.Along(Mathf.Min(at,end));
                float d=(q-p).sqrMagnitude;
                if (d<best) { best=d; nearest=q; }
            }
            return Mathf.Sqrt(best);
        }

        // The side of a line that its hands stand on, and their stock lies.
        internal Vector2 WorkSide(Works type,Vector2 at,Vector2 along)
        {
            var side=Vector2.Perpendicular(along);
            return type==Works.Sandbags && !Map.Routes.Free(at+side*BagStand,Travel.Foot) ? -side : side;
        }

        Vector2 HelperSpot(Assignment job,Person member,int index)
        {
            if (job.FaceOf(member) is Face face) return DiggingStand(job,face,member);
            int n=member.Team.People.Length;
            Vector2 point;
            if (job.Line)
            {
                // Hands stay close to the end that is going up.
                float along=job.Type==Works.Sandbags ? job.Stand(index,n) :
                    Mathf.Lerp(job.Metres,Mathf.Min(job.Length,job.Metres+WorkFrontage),(index+.5f)/n);
                point=job.Along(along);
                var axis=job.Along(along+.6f)-job.Along(along-.6f);
                float stand=job.Type==Works.Sandbags ? BagStand : job.Plan.Width*.5f+.55f;
                point+=WorkSide(job.Type,point,axis.normalized)*stand;
            }
            else
            {
                float angle=(index+.5f)*2*Mathf.PI/n;
                var axis=new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle));
                point=ExistingFootprint(job) is Structure host ? job.Start+axis*(host.Radius+1.25f) :
                    Footprint.ToWorld(Vector2.Scale(axis,new Vector2(job.Plan.Width,job.Plan.Depth)*.5f+
                        Vector2.one*1.5f)/Mathf.Max(Mathf.Abs(axis.x),Mathf.Abs(axis.y)),job.Start,job.Yaw);
            }
            return Map.Routes.NearestReachable(member.Position,point,Travel.Foot,out var open,3) ? open : point;
        }

        static void StopWork(Section crew)
        {
            if (crew.Work==null) return;
            foreach (var face in crew.Work.Faces)
                if (face.Hand?.Team==crew) face.Hand=null;
            crew.Work=null;
            foreach (var p in crew.People)
                if (p.Duty==Duty.Working) p.Duty=p.Inside ? Duty.Holding : p.Walking ? Duty.Moving : Duty.Waiting;
        }

        // Only an explicit order can take people off their current assignment.
        internal const string AlreadyAssigned="Crew assigned";
        internal string HelpError(Assignment job,IList<Group> selection) => Help(job,selection,preview:true);

        internal string Help(Assignment job,IList<Group> selection,bool queue=false,bool preview=false)
        {
            if (job==null || !Of(job.Side).Works.Contains(job)) return "Work no longer available";
            if (selection==null) return "Select a crew";
            bool sent=false;
            string refused=null;
            for (int i=0;i<selection.Count;i++)
            {
                var g=selection[i];
                if (!Able(g) || g.Side!=job.Side || g.Role!=Role.Mole && !g.Stats.Human) continue;
                var crew=Team(g);
                if (crew.Work==job || g.PendingWork==job || job.Building!=null && crew.Garrison==job.Building) { sent=true; continue; }
                if ((queue || crew==job.Builders) && (crew.Work!=null || g.PendingWork!=null))
                {
                    if (queue && selection.Count==1 && g.Role==Role.Mole) job.Builders=crew;
                    sent|=crew==job.Builders;
                    continue;
                }
                if (preview) return null;
                if (g.Role==Role.Mole)
                {
                    refused=DispatchExcavator(job,crew,manual:true);
                    sent|=refused==null;
                }
                else
                {
                    Transmit(crew,Intent.Work,job.Focus,(crew!=job.Builders ? "Help with " : job.Type==Works.Trench ? "Dig " : "Build ")+job.Name,work:job);
                    sent=true;
                }
            }
            // A new helper returns early in preview. Repeating a received order is still a successful no-op.
            if (sent) return preview ? AlreadyAssigned : null;
            return refused ?? "Select available infantry or a digger";
        }

        // The excavator for a job: the one that has it, else the nearest, and a free one before one that is busy.
        (Section team,bool free,bool has) Excavator(Assignment job,System.Predicate<Section> approach=null)
        {
            (Section team,bool free,bool has) best=default;
            float distance=0;
            foreach (var team in Teams(job.Side))
            {
                if (team.Role!=Role.Mole || WorkLeader(team) is not Person driver) continue;
                var g=Desk(job.Side).Units[team.Id];
                if (g.PendingWork==job || team.Work==job) return (team,false,true);
                bool free=team.Work==null && g.PendingWork==null && g.AllowsDispatch && !team.InboundOrder && !team.Bridging &&
                    driver.Duty!=Duty.Working && !driver.TravelPending && !Engineering.Working(g);
                float d=DistanceSquared(driver.Position,job.Start);
                if (best.team!=null && (free==best.free ? d>=distance : best.free)) continue;
                if (free && approach?.Invoke(team)==false) continue;
                best=(team,free,false);
                distance=d;
            }
            return best;
        }

        // The work ticket stays with the driver at the bend. Operate asks for the next leg on arrival.
        bool WorkApproach(Assignment job,Section team,Vector2 face,out Vector2 pad,bool elsewhere=false)
        {
            if (!WorkPad(job,team,face,out pad,elsewhere)) return false;
            if (job==null || Planner(Of(job.Side)) is not Commander planner) return true;
            var crew=Desk(job.Side).Units[team.Id];
            if (!planner.Heard(crew)) return false;
            if (planner.Road(team.Leader.Position,pad) is Vector2 leg)
            {
                pad=leg;
                return true;
            }
            job.RoadWatched=true;
            return false;
        }

        static string RoadRefusal(Assignment job) => job.RoadWatched ? "Enemy watches the road" : "Approach blocked";

        // Null once a machine is on its way, otherwise why none is.
        internal string DispatchExcavator(Assignment job,Section selected=null,bool manual=false)
        {
            // A crew leading its own work manages without a machine. Helpers carry on until it arrives.
            if (selected==null && (job.Builders!=null || !job.Plan.Placeable && Manned(job) ||
                job.Type!=Works.Trench && AssignedExcavator(job) is { Stats:{ Human:true } })) return AlreadyAssigned;
            var (best,free,has)=Excavator(job);
            if (has) return AlreadyAssigned;
            if (selected==null && !free) return "No digger free";
            best=selected ?? best;
            // Check the road from the actual driver to the working face. Another crew can have a clear road.
            bool watched=job.RoadWatched;
            job.RoadWatched=false;
            bool reversed=job.BeginNear(best.Position);
            var face=WorkFace(job);
            Vector2 pad=default;
            bool Approach(Section team)
            {
                if (!WorkApproach(job,team,face,out var leg)) return false;
                pad=leg;
                return true;
            }
            if (!Approach(best))
            {
                if (selected!=null || Excavator(job,Approach) is not { free:true, team:var spare })
                {
                    string refusal=RoadRefusal(job);
                    if (manual)
                    {
                        // A refused order never reaches the other players.
                        if (reversed) { job.Path.Reverse(); job.Measure(); }
                        job.RoadWatched=watched;
                    }
                    else job.RetryAt=Ticks+5*Production.TicksPerSecond;
                    return refusal;
                }
                best=spare;
            }
            job.RoadWatched=false;
            job.RetryAt=0;
            Transmit(best,Intent.Work,pad,job.Type==Works.Trench ? "Dig trench" : "Build "+job.Name,work:job);
            return null;
        }

        bool Operate(Section team,Assignment job)
        {
            var p=team.Leader;
            if (!p.Mobile || team.Isolated || team.Wiped || !p.HasTeamOrder || team.PausedFor!=OrderPause.None) return false;
            var face=WorkFace(job);
            // Along a line it digs from where the arm turns. Until it has come round, where the arm will be then says as much.
            float reach=FaceDistance(job,job.Line ? p.Position-p.Facing*team.Vehicle.Backhoe : p.Position,face);
            bool near=reach is >=2.5f and <=ExcavatorReach || FaceDistance(job,p.Position-Tail(job,team.Vehicle),face) is >=2.5f and <=ExcavatorReach, halted=job.Stalled || job.FirstFace is { Contested:true } || p.UnderFire(Ticks);
            // It works a short line, or the last of a long one, from where it stands. The hours for the rest count moving up. Once the face draws level or is farther off than from the next stand, the
            // machine creeps there, unless the line itself is in the way or it could not turn there. It digs on the way whenever its arm reaches the face.
            // The bucket need not land on the face itself: the cut is round it by half its width.
            float room=job.Plan.Width*.5f;
            var end=job.Along(job.Length)-p.Position;
            bool rolls=job.Line && (end.sqrMagnitude>ExcavatorReach*ExcavatorReach || !p.ArmReaches(end,room*.5f));
            // Once out of reach it starts again a little inside, not on the very edge.
            bool working=p.Duty==Duty.Working, digs=near && !halted && job.Line && job.Metres>0 &&
                reach>=2.5f && (working ? reach<=ExcavatorReach && p.ArmReaches(face-p.Position,room) : reach<=ExcavatorReach-.5f && p.ArmReaches(face-p.Position,room*.5f));
            if (digs && rolls && Ticks%5==0 && FaceDistance(job,p.Goal,face)-new Vector2(LineStand(team.Vehicle),WorkLead(team.Vehicle)).magnitude is <-.4f or >.2f && WorkPad(job,team,face,out var next) &&
                DistanceSquared(next,p.Goal)>Person.AtPostSquared && RollsOn(next) &&
                RoomToTurn(next) && job.Away((p.Position+next)*.5f)>=2.6f && p.Accept(Map,next,team.LastOrder))
                team.Destination=next;
            if (near && !halted && job.Fronted==Ticks-1) job.Fronted=Ticks;
            if (p.TravelPending && !digs)
            {
                if (p.Duty==Duty.Working) p.Duty=Duty.Moving;
                // A squad can arrive after dispatch. Change the approach without moving it.
                if (Ticks%Production.TicksPerSecond==0 && p.Driver is { Still:>=60 } &&
                    DistanceSquared(p.Position,p.Goal)<18*18 && !ClearWorkLane(team,p.Goal,job.Line) &&
                    WorkPad(job,team,face,out var other) && DistanceSquared(other,p.Goal)>1 &&
                    p.Accept(Map,other,team.LastOrder)) team.Destination=other;
                return false;
            }
            if (halted)
            {
                if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                return false;
            }
            if (!near)
            {
                Approach();
                return false;
            }
            // Advance along the cut as above. For a pad behind us, turn the arm here first.
            if (!digs && rolls && job.Metres>0 && Ticks%5==0 && WorkPad(job,team,face,out var place) &&
                Vector2.Dot(place-p.Position,job.Along(job.Metres+1)-face)>0 && DistanceSquared(place,p.Goal)>1 &&
                p.Accept(Map,place,team.LastOrder))
            {
                team.Destination=place;
                p.Duty=Duty.Moving;
                return false;
            }
            if (!digs && !p.FaceWork(face-p.Position,out bool stuck,job.Metres==0 && rolls ? p.AlongLine(job,p.Facing) : default,job.Line ? 60 : 90))
            {
                if (stuck) Approach();
                return false;
            }
            p.Duty=Duty.Working;
            job.Fronted=Ticks;
            return true;

            // A stand beside it would take a change of gear, and the arm still reaches: it digs on until one lies ahead.
            bool RollsOn(Vector2 to)
            {
                var on=job.Along(job.Metres+1)-face;
                return Vector2.Dot(to-p.Position,on)>0 &&
                    (p.Tracked || !WheelSteer.OffLock(p.Position,Vector2.Dot(p.Facing,on)<0 ? -p.Facing : p.Facing,to,p.Axles));
            }

            void Approach()
            {
                job.Tried.Add(p.Asked);
                if (Reposition(team,face,job)) return;
                job.Tried.Clear();
                EndApproach(team);
                team.Respond(job.RoadWatched ? "Enemy watches the road" : "No clear digger approach",OrderReply.Unreachable);
                job.RetryAt=Ticks+5*Production.TicksPerSecond;
                team.NextReport=Ticks;
            }
        }

        bool FitForWork(Person p) => p.Mobile && p.HasTeamOrder && !p.Inside && !p.UnderFire(Ticks) && !p.Pinned &&
            p.DiveUntil<=Ticks && !p.InCare;
        // Everybody in the squad who can work at this moment, or only those who are at it already.
        internal float HandsReady(Section team,bool arrived=false)
        {
            float hands=0;
            foreach (var p in team.People)
                if (FitForWork(p) && (!arrived || p.Duty==Duty.Working)) hands+=Laws.Hands(team.Role);
            return hands;
        }
        // How long they need for so many man-hours. An excavator does as much as `machine` hands.
        float FieldSeconds(float manHours,Section team,float machine=1,bool arrived=false) =>
            Laws.WorkSeconds(0,manHours,0,HandsReady(team,arrived)*(team.Stats.Human ? 1 : machine));
        bool ReadyForWork(Person p,bool turning=false) => FitForWork(p) && (!p.TravelPending || turning && p.Aligning) &&
            p.Duty is Duty.Waiting or Duty.Working;

        // Five feet from one digger to the next.
        const float DiggingRoom=1.52f;
        static int DiggingStations(float length) => Mathf.Max(1,Mathf.FloorToInt(length/DiggingRoom));
        // What a squad adds on a line of that length beside the people who dig there already.
        static float DiggingHands(float length,Group g,ref int people)
        {
            int more=Mathf.Clamp(DiggingStations(length)-people,0,Mathf.Max(1,g.Present));
            people+=more;
            return more*Laws.Hands(g.Role);
        }
        static bool DigsFromPost(Section s,Assignment work) => work?.Type==Works.Trench &&
            s.Garrison?.Service is { Plan: { Ring:true }, Lost:false } post && post.Side==s.Side && !s.Garrison.Collapsed;
        static bool FitToDig(Person p) => p.Mobile && p.Health==Condition.Fit && !p.InCare;
        // On the floor of what he has dug, or where he is to begin.
        Vector2 DiggingStand(Assignment job,Face face,Person digger)
        {
            float at=Mathf.Max(face.From,face.Open-.45f);
            var post=job.Along(at);
            if (RoomToDig(post)) return post;
            // He digs on from beside a comrade who fell there, or a rock that is still to go, on the side he comes from.
            for (float aside=.25f;aside<=ProneRear+BodyGap;aside+=.25f)
            {
                Vector2 back=job.Along(Mathf.Max(at-aside,0)), on=job.Along(Mathf.Min(at+aside,job.Length));
                if (DistanceSquared(on,digger.Position)<DistanceSquared(back,digger.Position)) (back,on)=(on,back);
                if (RoomToDig(back)) return back;
                if (RoomToDig(on)) return on;
            }
            return post;
        }
        bool RoomToDig(Vector2 at)
        {
            if (!Map.Routes.Free(at,Travel.Foot)) return false;
            foreach (var p in PeopleNear(at,ProneRear+BodyGap))
                if (p.LiesOn(at)) return false;
            return true;
        }

        // Everybody gets his stretch, in the order in which they stand along the line. Once somebody has begun, whoever
        // comes later looks for his own.
        readonly List<(float along,float away,Person person)> diggers=new(16);
        void ShareOut(Assignment job)
        {
            if (job.Completed>0) return;
            diggers.Clear();
            foreach (var team in Teams(job.Side))
                if (team.Work==job && team.Stats.Human)
                    foreach (var p in team.People)
                        if (FitToDig(p)) diggers.Add((0,job.Away(p.Position),p));
            int count=Mathf.Min(diggers.Count,DiggingStations(job.Length));
            if (count==0) return;
            // The nearest have a place. Nobody's way crosses another's.
            static int Order(float a,float b,Person p,Person q) => a!=b ? a.CompareTo(b) : p.Key.CompareTo(q.Key);
            diggers.Sort(static (a,b)=>Order(a.away,b.away,a.person,b.person));
            diggers.RemoveRange(count,diggers.Count-count);
            for (int i=0;i<count;i++)
            {
                var p=diggers[i].person.Position;
                float along=0,best=float.MaxValue;
                for (float at=0;at<=job.Length;at+=.5f)
                {
                    float d=DistanceSquared(job.Along(at),p);
                    if (d<best) (best,along)=(d,at);
                }
                diggers[i]=(along,0,diggers[i].person);
            }
            diggers.Sort(static (a,b)=>Order(a.along,b.along,a.person,b.person));
            foreach (var team in Teams(job.Side)) if (team.Work==job) SettleDiggers(team,job);
            job.Faces.Clear();
            // Whoever gets along faster has the longer one, so they finish together, but nobody has less than his five feet.
            float paces=0, over=0, from=0;
            foreach (var d in diggers) paces+=Laws.DigPace(d.person.ScanTurn);
            float Over(int i) => Mathf.Max(0,job.Length*Laws.DigPace(diggers[i].person.ScanTurn)/paces-DiggingRoom);
            for (int i=0;i<count;i++) over+=Over(i);
            for (int i=0;i<count;i++)
            {
                float to=i+1==count ? job.Length : from+DiggingRoom+(job.Length-count*DiggingRoom)*Over(i)/Mathf.Max(over,.001f);
                job.Faces.Add(new Face { From=from,To=to,Open=from,Hand=diggers[i].person });
                from=to;
            }
        }

        // A squad digs in the order in which it will man the line (AssignPosts): its leader in its middle, a gunner where he will
        // see most. Afterwards nobody has to squeeze past another in the cut.
        void SettleDiggers(Section team,Assignment job)
        {
            int own=0, middle=-1;
            foreach (var d in diggers) if (d.person.Team==team) ++own;
            for (int i=0,n=0;i<diggers.Count;i++)
                if (diggers[i].person.Team==team && n++==own/2) middle=i;
            void Settle(int from,int to)
            {
                var person=diggers[from].person;
                diggers[from]=(0,0,diggers[to].person);
                // Whoever has his place keeps it.
                diggers[to]=(0,1,person);
            }
            int lead=diggers.FindIndex(d=>d.person==team.Leader);
            if (lead>=0) Settle(lead,middle);
            foreach (var p in team.People)
            {
                int stands=!Specialist(p) || p==team.Leader ? -1 : diggers.FindIndex(d=>d.person==p), best=stands;
                if (stands<0) continue;
                int Lanes(int i)
                {
                    Vector2 a=job.Along(job.Length*i/diggers.Count), b=job.Along(job.Length*(i+1)/diggers.Count);
                    var front=Vector2.Perpendicular(b-a).normalized*Map.Front(a,b,job.Side);
                    return FiringLanes(Map,p,(a+b)*.5f,front,null,planned:true);
                }
                int most=Lanes(stands);
                for (int i=0;i<diggers.Count;i++)
                    if (diggers[i].person.Team==team && diggers[i].away==0 && Lanes(i) is var lanes && lanes>most) (best,most)=(i,lanes);
                Settle(stands,best);
            }
        }

        // Whoever finishes a stretch just ahead of an excavator makes its front jump away from it. It clears those that end within
        // its frontage alone, or in the nearer half of what is left, and people dig farther along.
        bool Fronted(Assignment job,float end) => job.Fronted==Ticks && job.Metres is var front &&
            end<front+Mathf.Min(WorkFrontage,.5f*(job.Length-front));

        // The nearest stretch nobody is at, unless a comrade without one is closer to it, or else the far half of the longest.
        Face TakeFace(Assignment job,Person p)
        {
            Face free=null,longest=null;
            float near=float.MaxValue,rest=0;
            foreach (var face in job.Faces)
            {
                if (job.Finished(face) || face.RetryAt>Ticks || Fronted(job,face.To)) continue;
                if (face.Hand!=null) continue;
                var stand=DiggingStand(job,face,p);
                float d=DistanceSquared(stand,p.Position);
                if (d<near && !Closer(stand,d)) (free,near)=(face,d);
            }
            bool Closer(Vector2 stand,float d)
            {
                foreach (var team in Teams(job.Side))
                {
                    if (team.Work!=job || !team.Stats.Human) continue;
                    foreach (var other in team.People)
                        if (other!=p && DistanceSquared(stand,other.Position)<d && !other.Short && !other.Stalled && FitToDig(other) &&
                            FitForWork(other) && job.FaceOf(other)==null) return true;
                }
                return false;
            }
            if (free==null)
            {
                foreach (var face in job.Faces)
                    if (!job.Finished(face) && !Fronted(job,.5f*(face.From+job.Dig(face)+face.To)) && face.To-face.From-job.Dig(face) is var left && left>rest) (longest,rest)=(face,left);
                if (longest==null) return null;
                float middle=longest.To-rest*.5f;
                if (rest<2*DiggingRoom || middle<longest.Open+1) return null;
                free=new Face { From=middle,To=longest.To,Open=middle };
                longest.To=middle;
                job.Faces.Insert(job.Faces.IndexOf(longest)+1,free);
            }
            free.Hand=p;
            return free;
        }

        // Every fit man digs a stretch of his own and stands in what he has opened. Under fire he keeps it and comes back.
        void Dig(Section team,Assignment job)
        {
            if (team.Wiped || team.Isolated || team.Safe)
            {
                StopWork(team);
                return;
            }
            if (job.Faces.Count==0) ShareOut(job);
            bool blocked=false;
            foreach (var p in team.People)
            {
                if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                var face=job.FaceOf(p);
                if (!FitToDig(p) || face!=null && (job.Finished(face) || Fronted(job,face.To)))
                {
                    if (face!=null) face.Hand=null;
                    face=null;
                    if (!FitToDig(p)) continue;
                }
                if (job.Stalled || !FitForWork(p))
                {
                    // Pinned down on his way there, he leaves it to whoever is closer. Until the word reaches him it stays his.
                    if (face!=null && !job.Stalled && p.HasTeamOrder && DistanceSquared(DiggingStand(job,face,p),p.Position)>4) face.Hand=null;
                    continue;
                }
                face??=TakeFace(job,p);
                if (face==null || face.Contested) continue;
                var stand=DiggingStand(job,face,p);
                bool cut=Map.CutWeight(stand)>=Battlefield.TrenchFloor;
                if (DistanceSquared(p.Position,stand)>.7f*.7f || cut && !p.StandsAt(stand) && !TrenchWalk.OnFloor(Map,p.Position,stand))
                {
                    // No way to it. Somebody else may get there, or he does later.
                    bool stuck=p.Goal==stand && (p.Short || p.Stalled);
                    if (p.Duty is not (Duty.Waiting or Duty.Moving) || !stuck && p.Goal==stand &&
                        (p.TravelPending || Ticks%Production.TicksPerSecond!=0)) continue;
                    if (!stuck && p.Accept(Map,stand,team.LastOrder)) continue;
                    face.Hand=null;
                    face.RetryAt=Ticks+10*Production.TicksPerSecond;
                    blocked=true;
                    continue;
                }
                // Near enough when something keeps him from the last step.
                if (p.Stalled || p.Short) p.Accept(Map,p.Position,team.LastOrder);
                if (!ReadyForWork(p)) continue;
                p.Duty=Duty.Working;
                p.TurnOnFoot(job.Along(Mathf.Min(face.To,face.Open+.5f))-p.Position);
                ++job.Helpers;
                float hands=Laws.Hands(team.Role);
                job.Hands+=hands;
                // Together they dig as much as ever, but not in step.
                face.Rate=Laws.DigRate(0,hands)*Laws.DigPace(p.ScanTurn);
                job.Excavating=true;
            }
            // While all of them are wounded, or nobody gets to what is left, an excavator is called too. They keep the job: whoever
            // is patched up or finds a way digs on, and they man it in the end.
            blocked&=!job.Faces.Exists(static face=>face.Hand!=null);
            if (job.Builders==team && (blocked || !System.Array.Exists(team.People,static p=>p.Mobile && p.Health is Condition.Fit or Condition.Exhausted)))
                job.Builders=null;
            if (!blocked || job.Completed>0) return;
            LeaveDigging(team);
            team.Respond("There is no way to the trench",OrderReply.Unreachable);
            if (job.Builders==team) job.Builders=null;
        }

        // A garrison goes back to its posts.
        void LeaveDigging(Section team)
        {
            if (!DigsFromPost(team,team.Work))
            {
                EndApproach(team);
                return;
            }
            var ring=team.Garrison;
            StopWork(team);
            team.Accepted.Kind=Intent.Garrison;
            team.Destination=ring.Door;
            foreach (var p in team.People)
                if (p.Mobile && !p.Inside) p.Hold(Map,ring,team.LastOrder);
        }

        // Whoever dug a trench mans it, as if ordered to.
        readonly List<Group> manning=new(4);
        readonly List<Vector2> manningPosts=new(16);
        void ManTrench(Assignment job)
        {
            if (manning.Count>0 && PlanOccupation(manning,job.Along(job.Length*.5f),manningPosts)>0)
                OccupyTrench(manning,manningPosts,false);
            manning.Clear();
        }

        void Assist(Section team,Assignment w)
        {
            // CanLead decides who can book the work. Anyone sent to help can start once it is funded.
            bool bags=w.Type==Works.Sandbags;
            // Whoever lays bags finishes the metre before him first.
            float reach=bags ? BagStand+.5f : w.Line ? w.Plan.Width*.5f+2.2f : 3+(ExistingFootprint(w)?.Radius ?? 0);
            for (int i=0;i<team.People.Length;i++)
            {
                var p=team.People[i];
                bool ready=ReadyForWork(p);
                if (w.Stalled || !FitForWork(p))
                {
                    if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                    continue;
                }
                // The frontage moves along the job. Bags also have to be within reach of the wall face.
                float gap=w.Line ? FrontDistance(w,p.Position,team.People.Length,out var look) : w.Away(p.Position,out look);
                if (!ready || gap>reach || bags && Mathf.Abs(w.Away(p.Position,out look)-BagStand)>BagTolerance)
                {
                    if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                    if (!w.Line) continue;
                    // The work has moved on along the line. Close up, a few at a time.
                    if (ready && (Ticks+p.ScanTurn*7)%Production.TicksPerSecond==0)
                    {
                        var spot=HelperSpot(w,p,i);
                        if (bags ? (spot-p.Position).sqrMagnitude>BagTolerance*BagTolerance : (spot-p.Goal).sqrMagnitude>1)
                            p.Accept(Map,spot,team.LastOrder);
                    }
                    // The hours for a line count that, once somebody has begun it.
                    if (w.Completed==0 || gap>WorkFrontage) continue;
                }
                else
                {
                    p.Duty=Duty.Working;
                    if ((look-p.Position).sqrMagnitude>.01f) p.TurnOnFoot(look-p.Position);
                }
                w.Excavating=true;
                ++w.Helpers;
                w.Hands+=Laws.Hands(team.Role);
            }
        }

        void EndApproach(Section s)
        {
            StopWork(s);
            foreach (var member in s.People) member.EndApproach(Map);
            s.Garrison=null;
            s.Accepted.Building=null;
            s.Destination=s.Position;
        }

        bool Release(Assignment job,bool completed)
        {
            if (!Of(job.Side).Works.Remove(job)) return false;
            if (!completed && job.Plan.Pad) DropPad(Of(job.Side),job);
            var units=Desk(job.Side).Units;
            string reply=null;
            foreach (var team in Teams(job.Side))
            {
                var group=units[team.Id];
                if (group.PendingWork==job) group.PendingWork=null;
                if (team.Work!=job) continue;
                if (job.Type==Works.Trench && team.Stats.Human)
                {
                    // On to the next line, back to the outpost or into the new trench.
                    if (completed && !DigsFromPost(team,job) && !Of(job.Side).Works.Exists(next=>next.Builders==team)) manning.Add(group);
                    LeaveDigging(team);
                }
                else EndApproach(team);
                team.Respond(reply??=completed ? job.Name+" complete" : "Job cancelled");
                team.NextReport=Ticks;
            }
            if (!completed && job.Laid>0) LayWall(job,job.Laid,true);
            // Less than one whole piece has nothing to leave standing.
            else if (!completed && job.Type is Works.Wire or Works.TankTraps && job.Metres>=Battlefield.SegmentLength(job.Type))
                FenceLine(job,job.Metres);
            Map.Banks?.Settle(job);
            if (job.AccessFor!=null) job.AccessFor.Access=null;
            if (job.Access!=null) job.Access.AccessFor=null;
            job.AccessFor=job.Access=null;
            if (job.Front is { Lost:false } site) RaiseFront(Of(job.Side),site);
            ManTrench(job);
            return true;
        }

        internal bool CanTakeDown(Force owner,Structure gun,Site site)
        {
            if (Winner!=0 || (gun==null)==(site==null)) return false;
            if (gun!=null)
                return gun.HasFixedGun && gun.BuiltBy==owner.Side && (uint)gun.Id<Structures.Count &&
                    Structures[gun.Id]==gun && !gun.Contested && CanWorkOn(owner,gun);
            return site.Side==owner.Side && !site.MainYard && site.Plan.Removable && !site.Lost && !site.Gone &&
                owner.Sites.IndexOf(site)>0 && (site.Host==null ? site.CoverIndex>=0 : site.Host.Service==site &&
                    !site.Host.Contested && CanWorkOn(owner,site.Host));
        }

        internal string TakeDown(Force owner,Structure gun,Site site)
        {
            if (!CanTakeDown(owner,gun,site)) return BattleOrder.Stale;
            if (site!=null)
            {
                Fall(owner,owner.Sites.IndexOf(site));
                site.TakenDown=true;
                site.Ammo=0;
                owner.Personnel+=site.Host==null ? site.Plan.Staff : site.Plan.ConversionStaff;
                foreach (var team in Teams(owner.Side))
                    if (team.Supply is SupplyLine line && (line.Source==site || line.Destination==site))
                        CancelSupply(line.Truck);
                site.Truck=null;
                if (site.Courier!=null) SupplyNetwork.ReleaseRunner(owner,site);
                Link(owner);
            }
            var house=gun ?? site.Host;
            if (house==null) Map.RemoveService(site);
            else if (house.CrewWork)
            {
                house.Integrity=0;
                Collapse(house,takenDown:true);
            }
            else house.Service=null; // A converted depot leaves its original building intact.
            Map.RemoveHub(gun,site);
            return null;
        }

        public void Cancel(Assignment job,bool notice=true,string why=null)
        {
            if (job==null || !Rules.HasSide(job.Side)) return;
            var access=job.Access;
            var (refund,staff)=Returned(job);
            if (!Release(job,false)) return;
            if (access!=null) Release(access,false);
            var f = Of(job.Side);
            f.Supplies += refund;
            f.Personnel += staff;
            if (!notice) return;
            var desk=Desk(job.Side);
            string words=job.Plan.Name+" cancelled"+(why==null ? "" : " / "+why)+(job.Funded ? $" / {refund} supplies, {staff} people returned" : "");
            desk.Notice?.Invoke(words);
            // The battle called it off, not the player: the line stays in the log with its place.
            if (why!=null) desk.LogAt(Ticks,DeskUpdate.Interrupted,words,true,job.Start);
        }

        // Work pauses for what our people know: an armed enemy seen a moment ago who is probably still close enough to
        // threaten it. Under fire each of them stops for himself.
        bool UnderAttack(Force f,Assignment w)
        {
            if (Ticks<w.ResumeAt || w.Building is { Contested:true } or { PendingDamage:>0 }) return true;
            if (w.Faces.Count==0) return UnderAttack(f,w,WorkFace(w));
            // Each stretch of a trench stops for itself.
            bool all=true;
            foreach (var face in w.Faces)
            {
                face.Contested=!w.Finished(face) && UnderAttack(f,w,w.Along(face.From+w.Dig(face)));
                all&=face.Contested || w.Finished(face) || face.Hand?.UnderFire(Ticks)==true;
            }
            return all;
        }

        bool UnderAttack(Force f,Assignment w,Vector2 at)
        {
            float near=w.Plan.Defence || w.Conversion ? DefenceStandoff : BuildingStandoff;
            foreach (var c in Desk(f.Side).Contacts.Values)
                if (Commander.Armed(c) && c.CloseTo(at,Ticks,near)) return true;
            return false;
        }

        void AdvanceWork(Force f)
        {
            if (f.Works.Count==0) return;
            for (int i=0;i<f.Works.Count;)
            {
                var w=f.Works[i];
                bool lost=w.Building!=null && !CanWorkOn(f,w.Building);
                w.Contested=UnderAttack(f,w);
                w.Excavating=false;
                w.Helpers=0;
                w.Bucket=w.Drivers=0;
                foreach (var face in w.Faces) face.Rate=0;
                w.Hands=w.Staff;
                if (lost)
                {
                    Planner(f)?.AvoidPlot(w,Ticks);
                    Cancel(w,why:"building lost");
                    continue;
                }
                i++;
            }

            if (f.Works.Count==0) return;
            var teams=Teams(f.Side);
            int firstHelper=teams.Count,lastHelper=-1;
            for (int i=0;i<teams.Count;i++)
            {
                var team=teams[i];
                if (team.Work is not Assignment job) continue;
                if (team.Stats.Human)
                {
                    if (lastHelper<0) firstHelper=i;
                    lastHelper=i;
                }
                if (team.Role==Role.Mole)
                {
                    long start=Timings.Now;
                    if (Operate(team,job))
                    {
                        job.Excavating=true;
                        job.Bucket+=team.Vehicle.Bucket;
                        job.Drivers+=job.Plan.Driver;
                        if (job.Type==Works.Trench && job.Faces.Count==0) job.Faces.Add(new Face { To=job.Length });
                    }
                    Timings.Lap(Timings.Part.WorkOperate,start);
                }
            }
            // People find their places once every machine has taken its own.
            for (int i=firstHelper;i<=lastHelper;i++)
            {
                var team=teams[i];
                if (team.Work is not Assignment job || !team.Stats.Human) continue;
                if (job.Type==Works.Trench) Dig(team,job);
                else Assist(team,job);
            }
            bool dispatch=Ticks%Production.TicksPerSecond==0;
            for (int i=0;i<f.Works.Count;)
            {
                var w=f.Works[i];
                if (!w.Stalled && (w.Excavating || !w.Plan.Placeable) && Indoors(w,out float hands) is >0 and int people)
                {
                    w.Excavating=true;
                    w.Helpers+=people;
                    w.Hands+=hands;
                }
                // Hand work must not strand a queued machine or prevent a replacement.
                if (dispatch && w.Bucket==0 && !w.Contested && w.RetryAt<=Ticks && (!w.Excavating || w.Builders?.Stats.Human!=true))
                {
                    if (w.Builders==null) DispatchExcavator(w);
                    else SendBuilders(w);
                }
                if (w.Excavating) AdvanceWork(f,w);
                if (i<f.Works.Count && f.Works[i]==w) i++;
            }
        }

        // Release a queued machine to ordinary dispatch if it is lost or given another order.
        void SendBuilders(Assignment w)
        {
            var crew=w.Builders;
            var unit=Desk(w.Side).Units[crew.Id];
            if (crew.Role==Role.Mole)
            {
                bool available=unit.Order==Intent.Work && CanSupportWork(crew) && Able(unit);
                if (available && (unit.PendingWork!=null || crew.Work!=null)) return;
                w.Builders=null;
                DispatchExcavator(w,available ? crew : null);
                return;
            }
            if (unit.PendingWork!=null || crew.Work!=null) return;
            if (unit.Order!=Intent.Work || !BuildsByHand(w.Type,unit))
            {
                w.Builders=null;
                return;
            }
            if (Ticks-w.BuildersSent<10*Production.TicksPerSecond) return;
            w.BuildersSent=Ticks;
            Transmit(crew,Intent.Work,w.Focus,"Build "+w.Name,work:w);
        }

        // The whole work, for whoever is at it now or else for the crew it is booked for or the excavator that will come.
        double CrewSeconds(Force f,Assignment w,Group helpers=null,Section machine=null)
        {
            var (bucket,drivers,hands)=(w.Bucket,w.Drivers,w.Hands);
            int people=w.Helpers;
            if (!w.Excavating)
            {
                people=Indoors(w,out hands);
                hands+=w.Staff;
                if (w.Builders is { Stats:{ Human:true } } crew)
                    hands+=w.Type==Works.Trench ? DiggingHands(w.Length,Desk(f.Side).Units[crew.Id],ref people) : Desk(f.Side).Units[crew.Id].Hands;
                else if (w.Plan.Placeable || people==0)
                {
                    var digger=(machine ?? w.Builders ?? Excavator(w).team)?.Vehicle ?? f.Excavator;
                    (bucket,drivers)=(digger.Bucket,w.Plan.Driver);
                }
            }
            if (helpers!=null) hands+=w.Type==Works.Trench ? DiggingHands(w.Length,helpers,ref people) : helpers.Hands;
            return CrewSeconds(f,w,hands,bucket,drivers);
        }

        double CrewSeconds(Force f,Assignment w,float hands,float bucket,float drivers)
        {
            var effort=w.Plan.Effort(w.Length,w.Building);
            // A pad is levelled up to the highest point of its ground.
            if (w.Plan.Pad && Map.Size.Inside(w.Start)) Map.PadHeight(w.Plan,w.Start,w.Yaw,out effort.earth);
            return CrewSeconds(f,w.Start,effort,hands,bucket,drivers);
        }

        // The same for any hands, with or without a machine. The computer plans with it. Everybody gets along
        // a line at a fast walk, a machine stretch by stretch with its arm at work.
        internal static float CrewSeconds(Force f,Vector2 at,(float earth,float manHours,float way) effort,float hands,
            float bucket=0,float drivers=0) =>
            Laws.WorkSeconds(effort.earth,effort.manHours/Workshop(f,at),bucket,hands,drivers,effort.way/Laws.RunTransition);

        // What is left of it, also with one more squad that helps.
        internal int WorkSeconds(Assignment job,Group helpers=null,Section machine=null) =>
            AlongCut(job,job.SecondsLeft(CrewSeconds(Of(job.Side),job,helpers,machine)));

        // Spades can clear most of the earth without shortening the machine's run between the remaining gaps.
        static int AlongCut(Assignment job,int seconds)
        {
            if (job.Bucket<=0 || job.Faces.Count<2) return seconds;
            for (int i=job.Faces.Count-1;i>=0;i--)
                if (!job.Finished(job.Faces[i]))
                    return Mathf.Max(seconds,Mathf.CeilToInt((job.Faces[i].To-job.Metres)/Laws.RunTransition));
            return seconds;
        }

        // Work already booked. Count only the hands present in each interval between arrivals.
        internal int? WorkEta(Assignment job,Group help=null)
        {
            var crew=job.Bucket==0 ? AssignedExcavator(job) : null;
            if (crew!=null && (crew.WorkBlocked || crew.WorkPaused || job.Excavating && crew.Stats.Human)) crew=null;
            if (crew==null && help==null) return job.Excavating ? WorkSeconds(job) : null;
            return WorkEta(job,crew,crew==null ? 0 : WaySeconds(crew,crew.Destination),
                help,help==null ? 0 : WaySeconds(help,job.Focus));
        }

        int WorkEta(Assignment job,Group crew,int first,Group help,int second)
        {
            var force=Of(job.Side);
            double left=1-job.Completed;
            float hands=job.Excavating ? job.Hands : job.Staff, bucket=job.Bucket;
            int people=job.Helpers, elapsed=0;
            if (!job.Excavating)
            {
                people=Indoors(job,out float residents);
                hands+=residents;
            }
            double duration=job.Excavating ? CrewSeconds(force,job) : double.PositiveInfinity;
            if (second<first) { (first,second)=(second,first); (crew,help)=(help,crew); }
            Arrive(crew,first);
            Arrive(help,second);
            return AlongCut(job,elapsed+(int)System.Math.Ceiling(left*duration));

            void Arrive(Group group,int time)
            {
                if (group==null || time-elapsed>=left*duration) return;
                left-=(time-elapsed)/duration;
                elapsed=time;
                if (group.Role==Role.Mole) bucket=Team(group).Vehicle.Bucket;
                else hands+=job.Type==Works.Trench ? DiggingHands(job.Length,group,ref people) : group.Hands;
                duration=CrewSeconds(force,job,hands,bucket,bucket>0 ? job.Plan.Driver : 0);
            }
        }

        void AdvanceWork(Force f,Assignment w)
        {
            w.LastWorkTick=Ticks;
            if (w.Building?.Fire!=null) return; // They put the fire out first.
            bool trench=w.Type==Works.Trench;
            if (w.Done==0 && !trench) Map.ClearGrowth(w,Ticks);
            bool complete=trench ? DigFaces(w,CrewSeconds(f,w)) : w.Advance(CrewSeconds(f,w));
            if (Battlefield.Solid(w.Type) && !complete)
            {
                float length=Mathf.Floor(w.Metres*2)*.5f;
                if (length>w.Laid) LayWall(w,length,false);
            }
            if (!complete) return;
            long finishingAt=Timings.Now;
            // Two armies can reserve the same unseen ground. Only the first footprint can stand.
            if (!w.Line && ExistingFootprint(w)==null &&
                Placement(f,w.Type,w.Start,w.Yaw,finishing:true,nest:w.Building)!=null)
            {
                // Somebody else was first. All of it goes back.
                w.Completed=0;
                Cancel(w,why:"ground already built on");
                Timings.Lap(Timings.Part.WorkFinish,finishingAt);
                return;
            }
            w.Done=1;
            Finish(w);
            Timings.Lap(Timings.Part.WorkFinish,finishingAt);
        }

        // One tick of digging for a crew that would need so long for all of it. Everybody's share goes into his own stretch,
        // and the machine clears the first ones. True once the last one is done.
        bool DigFaces(Assignment w,double crewSeconds)
        {
            float machine=Laws.DigRate(w.Bucket,0), rate=machine;
            foreach (var face in w.Faces) rate+=face.Rate;
            double share=1/(crewSeconds*Production.TicksPerSecond);
            foreach (var face in w.Faces)
                if (face.Rate>0)
                {
                    w.Dig(face,share*(face.Rate/rate));
                    Open(w,face,byHand:true);
                }
            for (double rest=share*(machine/rate);rest>0 && w.FirstFace is Face face;)
            {
                rest=w.Dig(face,rest);
                Open(w,face,byHand:false);
            }
            w.Completed=0;
            float opened=0;
            foreach (var face in w.Faces)
            {
                w.Completed+=face.Share;
                opened+=face.Open-face.From;
            }
            bool complete=w.FirstFace==null;
            w.Dug=complete ? Mathf.CeilToInt(w.Length) : Mathf.FloorToInt(opened);
            return complete;
        }

        // The ground opens by the metre. People take the next one down layer by layer.
        void Open(Assignment w,Face face,bool byHand)
        {
            float dug=w.Dig(face);
            bool finished=w.Finished(face);
            float open=finished ? face.To : face.From+Mathf.Floor(dug);
            if (open>face.Open)
            {
                Excavate(w,face.Open,open,byHand);
                face.Open=open;
                face.Layer=0;
            }
            float next=Mathf.Min(face.To,face.Open+1);
            if (finished || !byHand) return;
            float part=(face.From+dug-face.Open)/(next-face.Open);
            int layer=face.Layer;
            while (layer<Battlefield.Layers-1 && part>=Battlefield.LayerShare(layer+1)) ++layer;
            if (layer==face.Layer) return;
            face.Layer=layer;
            Trace(w,face.Open,next);
            for (int i=1;i<excavation.Path.Count;i++) Map.Scrape(excavation.Path[i-1],excavation.Path[i],layer);
        }

        const float StraightOn=1;
        // A metre can cross several short legs. Never cut the chord across a bend.
        readonly Assignment excavation=new() { Type=Works.Trench };
        void Trace(Assignment w,float from,float to)
        {
            float along=0;
            excavation.Path.Clear();
            excavation.Path.Add(w.Along(from));
            for (int i=1;i<w.Path.Count;i++)
            {
                along+=Vector2.Distance(w.Path[i-1],w.Path[i]);
                if (along>=to) break;
                // A drawn line has a point every 30 cm. Where it runs straight on it stays one piece.
                if (along>from && BattleMath.Angle(w.Path[i]-excavation.Path[^1],w.Path[i+1]-w.Path[i])>StraightOn) excavation.Path.Add(w.Path[i]);
            }
            excavation.Path.Add(to>=w.Length ? w.End : w.Along(to));
            excavation.Measure();
            Map.ClearGrowth(excavation,Ticks);
        }

        // Everybody lines what he has opened. The banks of two stretches become one run where they meet.
        void Excavate(Assignment w,float from,float to,bool byHand)
        {
            Trace(w,from,to);
            float along=from;
            for (int i=1;i<excavation.Path.Count;i++)
            {
                var (a,b)=(excavation.Path[i-1],excavation.Path[i]);
                if (a==b) continue;
                w.Origin??=Map.Banks?.Origin(w.Start,w.Path[1]-w.Start) ?? new TrenchBanks.Look(TrenchBanks.Hash(w.Start),0,0,0,true);
                w.Spits.Add((from,to,Map.Cuts.Count));
                float end=along+(b-a).magnitude;
                Map.Excavate(a,b,w.Side,new TrenchBanks.Dug { Job=w,Look=LookAt(w,from,along),ByHand=byHand,Tick=Ticks,
                    Behind=w.Faces.Count>1 && along>0,Ahead=w.Faces.Count>1 && b!=w.End });
                along=end;
            }
        }

        // As if the line had been dug in one go from its start.
        static TrenchBanks.Look LookAt(Assignment w,float metre,float along)
        {
            const float same=.001f;
            var first=w.Origin.Value;
            int key=first.Key+Mathf.RoundToInt(metre), bay=first.Bay;
            float corner=-first.Along, at=0;
            bool turn=first.Turn && along<same;
            for (int i=1;i<w.Path.Count-1;i++)
            {
                at+=Vector2.Distance(w.Path[i-1],w.Path[i]);
                if (at>along+same) break;
                key++;
                if (BattleMath.Angle(w.Path[i]-w.Path[i-1],w.Path[i+1]-w.Path[i])<=TrenchBanks.BayTurn) continue;
                bay++;
                corner=at;
                turn=along-at<same;
            }
            return new TrenchBanks.Look(first.Seed,key,bay,turn ? 0 : along-corner,turn);
        }

        void Finish(Assignment w)
        {
            var b=w.Building;
            bool placed=w.Plan.Placeable, nest=b?.Nest==true;
            if (!placed || w.Conversion)
            {
                b.Integrity=1;
                b.LastStage=0;
            }
            if (!placed && !nest) b.Fortification=Mathf.Min(Structure.Fortified,b.Fortification+1);
            if (placed && w.Type!=Works.Trench) Complete(w);
            string response=w.Hardening ? b.Name+" ready" : w.Conversion ? w.Plan.Name+" open at "+b.Name : placed ? w.Plan.Name+" complete" :
                b.Name+(nest ? " repaired" : b.Fortification==Structure.Fortified ? " bunkered" : " sandbagged");
            Release(w,true);
            // Retire the winning job before refunding competing plans.
            if (w.Conversion || w.Hardening) CancelInvalidWork(w.Building);
            Desk(w.Side).LogAt(Ticks,DeskUpdate.Built,response,position:w.Start);
            if (!w.Line) Desk(w.Side).Reported?.Invoke(DeskUpdate.Built,w.Start);
            if (w.Hardening) Desk(w.Side).Notice?.Invoke(response);
        }
    }
}
