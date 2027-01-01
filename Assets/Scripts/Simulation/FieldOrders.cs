using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum FieldOp
    {
        AP, AT, IED, Alarm, Decoy, Clear, Trigger,
        Smoke, SuppressArea, Illuminate, Recon, Jam, Phone, Capture, Recover, Salvage, Repair, ClearWorks,
        Reinforce, Demolish, Bridge, Roadblock, Observation, Camouflage
    }

    public sealed partial class Skirmish
    {
        // One row for every job a unit is given in the field: who can do it, what it costs, how it is called and the rule that
        // takes the order. The page of a unit shows them in this order.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        internal sealed class FieldJob
        {
            internal delegate string Rule(Skirmish game,Group unit,Vector2 at,bool apply);

            internal readonly FieldOp Op;
            internal readonly string Name, Help;
            // In supplies. What comes back is less than nothing.
            internal System.Func<Faction,int> Price { get; private set; }=static _=>0;
            // What a crew leaves in the field, and its man-hours for it.
            internal string Leaves { get; private set; }
            internal System.Func<Section,float> Hours { get; private set; }
            // The ground it works on, drawn round the pointer.
            internal float Radius { get; private set; }
            internal readonly System.Func<Skirmish,Group,bool> Offers;
            internal readonly Rule Does;

            FieldJob(FieldOp op,string name,string help,System.Func<Skirmish,Group,bool> offers,Rule does) =>
                (Op,Name,Help,Offers,Does)=(op,name,help,offers,does);

            static bool Fitters(Skirmish _,Group g) => g.Stats.FieldRepairs;
            static bool Sappers(Skirmish _,Group g) => g.Stats.LaysMines;

            static FieldJob Mine(FieldOp op,int price,string name,string help) =>
                new(op,name,help,Sappers,(game,g,at,apply)=>game.Mines.Order(g,op,at,apply))
                    { Price=army=>army==Faction.FreeTowns ? price*4/5 : price, Radius=op<FieldOp.Clear ? Minefields.Radius : 0 };

            static FieldJob Deploy(FieldOp op,System.Func<Faction,int> price,string leaves,System.Func<Section,float> hours,string name,string help) =>
                new(op,name,help,Sappers,(game,g,at,apply)=>game.Deployed.Order(g,at,op,apply)) { Price=price, Leaves=leaves, Hours=hours };

            internal static readonly FieldJob[] All=
            {
                new(FieldOp.Smoke,"Smoke","Throw a smoke grenade. Neither side can see through it.",
                    static (game,g)=>g.Stats.Human || game.SmokeBanks(g)>0,static (game,g,at,apply)=>game.SmokeOrder(g,at,apply)),
                new(FieldOp.SuppressArea,"Suppress","Keep firing at a spot or a house to keep heads down. Stops when a third of the ammunition is left.",
                    static (game,g)=>game.CanCover(g),static (game,g,at,apply)=>game.SuppressAreaOrder(g,at,apply)),
                new(FieldOp.Recon,"Observe","Stop here and watch one direction. Moving ends it.",
                    static (_,g)=>g.Stats.Recon,static (game,g,at,apply)=>game.ReconOrder(g,at,apply)),
                new(FieldOp.Illuminate,"Flare","Fire a flare that lights up the ground at night, for both sides.",
                    static (_,g)=>g.Role==Role.Line,static (game,g,at,apply)=>game.Light.Order(g,at,apply)) { Price=static _=>LightCost, Radius=LightRadius },
                new(FieldOp.Jam,"Jam","Jam enemy radios and drones while parked. Driving off ends it.",
                    static (game,g)=>g.Role==game.Of(g.Side).LightTransport,static (game,g,at,apply)=>game.Interference.Order(g,at,apply)) { Price=static _=>JamPrice, Radius=JamRadius },
                new(FieldOp.Phone,"Field phone","Lay a phone line between two of your bases or outposts. Nobody can jam it.",
                    static (_,g)=>g.Stats.PhoneCrew,static (game,g,at,apply)=>game.Phones.Order(g,at,apply)) { Price=static _=>PhonePrice },
                new(FieldOp.Capture,"Capture","Take over an abandoned vehicle. You pay for its new crew now.",
                    static (_,g)=>g.Stats.TakesVehicle,static (game,g,at,apply)=>game.CaptureOrder(g,at,apply)),
                new(FieldOp.Recover,"Tow vehicle","Pull a damaged vehicle closer. Both have to be parked and empty.",
                    static (_,g)=>g.Stats.Tows,static (game,g,at,apply)=>game.Towing.Order(g,at,apply)),
                new(FieldOp.Repair,"Repair","Repair a parked vehicle and treat its crew. You pay for what gets repaired.",
                    Fitters,static (game,g,at,apply)=>game.Engineering.Repair(g,at,apply)),
                new(FieldOp.Salvage,"Salvage","Take a wreck apart for supplies.",
                    Fitters,static (game,g,at,apply)=>game.Salvage.Order(g,at,apply)),
                new(FieldOp.Reinforce,"Reinforce","Reinforce a building and keep fire from spreading in it.",
                    Fitters,static (game,g,at,apply)=>game.Engineering.Reinforce(g,at,apply)) { Price=static _=>Structure.Price },
                new(FieldOp.ClearWorks,"Clear path","Clear wire, tank traps, a roadblock or rubble. You pay when it is done.",
                    static (_,g)=>g.Stats.FieldRepairs || g.Role==Role.Line,static (game,g,at,apply)=>game.Engineering.Clear(g,at,apply)),
                new(FieldOp.Bridge,"Build bridge","Build across a marked gap or a broken bridge. The enemy can use it too.",
                    Fitters,static (game,g,at,apply)=>game.Decks.Order(g,at,apply)) { Price=static _=>TemporaryBridges.Cost },
                new(FieldOp.Demolish,"Demolish","Blow up a bridge. Stand near it, click the bridge, then get away.",
                    static (_,g)=>g.Stats.LaysMines || g.Stats.Raid,static (game,g,at,apply)=>game.DemolishOrder(g,at,apply))
                    { Price=static _=>DemolitionCost },
                // Nothing published times the observation post. Its man-hours are a game choice.
                Deploy(FieldOp.Observation,static army=>army is Faction.FreeTowns or Faction.China ? 65 : 75,"observation post",
                    static crew=>4.8f*(crew.Stats.EngineeringTools ? 1 : FieldEngineering.WithoutTools),"Lookout","Infantry posted here see farther and report faster."),
                Deploy(FieldOp.Camouflage,static army=>army==Faction.FreeTowns ? 30 : 35,"camouflage net",static _=>Laws.NetHours,"Camouflage","Hides the units under it from the air, not from the ground."),
                Deploy(FieldOp.Roadblock,static army=>army==Faction.FreeTowns ? 45 : 55,"roadblock",static _=>Laws.RoadblockHours,"Roadblock","Stops all vehicles on this road. Soldiers can still cross."),
                Mine(FieldOp.Alarm,20,"Alarm","Warns you when enemies walk over it."),
                Mine(FieldOp.AP,45,"Infantry mines","Mines against soldiers. Your own walk around them unless you order them in."),
                Mine(FieldOp.AT,90,"Vehicle mines","Mines that break a track or a wheel. Your own vehicles can hit them too."),
                Mine(FieldOp.IED,65,"IED","Hide a bomb and set it off later with Trigger. Needs radio contact."),
                Mine(FieldOp.Decoy,15,"Decoy","Put up fake mine signs. The enemy may stop or go around."),
                Mine(FieldOp.Clear,0,"Clear field","Clear a minefield you know about. Engineers are faster."),
                Mine(FieldOp.Trigger,0,"Trigger","Set off one of your bombs. It hits anyone nearby.")
            };

            // An order without a row stops the game at its first use instead of quietly doing nothing.
            static readonly FieldJob[] byOp=System.Array.ConvertAll((FieldOp[])System.Enum.GetValues(typeof(FieldOp)),
                static op=>System.Array.Find(All,job=>job.Op==op) ?? throw new System.InvalidOperationException("No row for "+op));

            // The number comes from the other player, so it can be any.
            internal static FieldJob Of(FieldOp op) => (uint)op<(uint)byOp.Length ? byOp[(int)op] : null;
        }

        internal bool OffersField(Group g,FieldOp op) => g!=null && FieldJob.Of(op)?.Offers(this,g)==true;

        internal int FieldTicket(Group g,FieldOp op,Vector2 point) =>
            (uint)op<=(uint)FieldOp.Trigger ? Mines.Ticket(g,op,point) :
            op==FieldOp.Demolish && g.Role==Role.Specialist ? RaidTarget(g,point).ticket : g.Issued;

        // Time at the job, excluding the approach. Only offer a time for a target the order can identify.
        internal int FieldTime(Group g,FieldOp op,Vector2 at)
        {
            switch (op)
            {
                case FieldOp.Camouflage: case FieldOp.Observation: case FieldOp.Roadblock:
                    float full=FieldSeconds(FieldJob.Of(op).Hours(Team(g)),Team(g));
                    if (float.IsInfinity(full)) return 0;
                    return Deployed.Begun(g.Side,at)?.SecondsLeft(full) ?? Mathf.CeilToInt(full);
                case FieldOp.Jam: return Mathf.CeilToInt(JamDeploy*Step);
                case FieldOp.Bridge when Decks.Site(at) is BridgeSpan span:
                    float crossing=Decks.Seconds(Team(g),arrived:false);
                    if (float.IsInfinity(crossing)) return 0;
                    return Decks.At(span,g.Side)?.SecondsLeft(crossing) ?? Mathf.CeilToInt(crossing);
                case FieldOp.Phone: return Phones.Quote(g,at)?.seconds ?? 0;
                case FieldOp.Capture: return CaptureQuote(g,at)?.seconds ?? 0;
                case FieldOp.Repair when Engineering.RepairTarget(g,at) is Group vehicle: return RepairLeft(g,vehicle);
                case FieldOp.Recover when Towing.Target(g,at) is Group load: return Towing.Seconds(g,load);
                case FieldOp.Salvage: return Salvage.Quote(g,at)?.seconds ?? 0;
                default: return 0;
            }
        }

        // Hover and the receiving simulation use the same rules. Never bind a delayed click to a replacement field.
        internal string FieldOrder(Group g,FieldOp op,Vector2 at,bool apply,int ticket=0,List<Vector2> smoke=null)
        {
            smoke?.Clear();
            return Registered(g) ? FieldCommand(g,op,at,apply,ticket,smoke) : BattleOrder.Stale;
        }

        string FieldCommand(Group g,FieldOp op,Vector2 at,bool apply,int ticket,List<Vector2> smoke=null) =>
            FieldCommand(g,op,at,apply,ticket,out _,smoke);

        string FieldCommand(Group g,FieldOp op,Vector2 at,bool apply,int ticket,out Vector2? approach,List<Vector2> smoke=null)
        {
            approach=null;
            if (!Able(g) || !Map.Size.Inside(at) || !OffersField(g,op) ||
                apply && ticket!=FieldTicket(g,op,at)) return BattleOrder.Stale;
            bool busy=op!=FieldOp.Trigger && (Mines.Working(g) || Engineering.Working(g) || Deployed.Working(g) || Team(g).Bridging || Phones.Working(g) || Salvage.Working(g));
            var answer=op==FieldOp.Smoke && !apply && smoke!=null ? SmokePreview(g,at,smoke) :
                busy && apply ? Occupied : FieldJob.Of(op).Does(this,g,at,apply);
            if (busy) answer??=Occupied;
            if (apply && answer==null && KeepCrew(g)) g.Trip=new FieldTrip { Op=op, At=at, Started=true };
            if (!Later(answer)) return answer;
            var trip=new FieldTrip { Op=op, At=at, Ticket=ticket };
            if (op==FieldOp.Repair)
            {
                trip.Vehicle=Engineering.RepairTarget(g,at);
                if (trip.Vehicle==null) return FieldEngineering.NoVehicle;
            }
            if (!Approach(g,trip,apply)) return NoWay;
            approach=trip.Spot;
            return null;
        }

        // What a rule answers when the order is right and only the unit isn't ready for it yet. A player's order then stands:
        // the unit goes there, waits and begins by itself. A planner reads it as "not now".
        const string Distant="Goes there first", Occupied="Finishes other work first", UnderFire="Waiting for the fire to stop",
            Cooling="Jammer cooling down", NextFlare="Waiting for the next flare", NoWay="There is no way to a place to work from",
            Tended="Another crew is at work here", Rolling="Waiting for the vehicle to stop";

        static bool Later(string answer) => answer is Distant or Occupied or UnderFire or Tended or Rolling or Cooling or NextFlare or
            Force.NoSupplies or Force.NoPeople or Force.InLine;

        // A field order on its way: a new order to the unit ends it.
        [LanState]
        internal sealed class FieldTrip
        {
            internal FieldOp Op;
            // A gun's way to where it can hit the place, instead of a field job.
            internal bool Shells, Smoke, Started;
            internal Vector2 At, Spot;
            internal int Ticket;
            internal Group Vehicle;
            internal bool WaitingForStop => Vehicle!=null && (Vehicle.Pending || Vehicle.EnRoute);
            // Why it hasn't begun, once it stands there.
            internal string Waits;
            internal string Name => Shells ? Smoke ? "Smoke screen" : "Fire mission" : FieldJob.Of(Op).Name;

            internal void State(ref LanHash h)
            {
                h.Add((int)Op); h.Add(Shells); h.Add(Smoke); h.Add(Started); h.Exact(At); h.Exact(Spot); h.Add(Ticket); h.Add(Waits!=null);
                h.Add(Vehicle?.Id ?? -1);
            }
        }

        // Sends it to the nearest place on its side where the job can be done. False if there is none.
        bool Approach(Group g,FieldTrip trip,bool apply)
        {
            var team=Team(g);
            var (goal,fits)=trip.Shells ? GunPlace(g,trip.At) : WorkPlace(g,trip);
            trip.Spot=team.Position;
            bool stays=team.Garrison==null && g.Boarding==null && (fits==null || fits(team.Position));
            if (!stays)
            {
                if (fits==null) goal=team.Garrison?.Door ?? team.Position;
                if (!Map.Routes.NearestReachable(team.Position,goal,g.Stats.Travel,out trip.Spot,24,fits)) return false;
            }
            if (!apply) return true;
            var name=trip.Name;
            if (!stays) Transmit(team,Intent.Move,trip.Spot,name,purpose:MovePurpose.Service);
            else if (team.Work!=null || g.PendingWork!=null || g.ActiveOrder || g.Supply!=null || g.Staffing!=null || team.Bridging ||
                Mines.Working(g) || Engineering.Working(g) || Deployed.Working(g) || Phones.Working(g) || Salvage.Working(g))
                Transmit(team,Intent.Hold,team.Position,name);
            g.Trip=trip;
            return true;
        }

        // As near to where it stands as its shells allow, with a tenth of its range to spare.
        (Vector2 goal,System.Predicate<Vector2> fits) GunPlace(Group g,Vector2 at)
        {
            var from=Team(g).Position;
            var (min,max)=g.Stats.RangeFor(g.Equipment);
            var away=from==at ? Vector2.up : (from-at).normalized;
            return (at+away*Mathf.Clamp(Vector2.Distance(from,at),min*1.1f,max*.9f),
                p=>DistanceSquared(p,at)>=min*min && DistanceSquared(p,at)<=max*max);
        }

        // Where to stand for a job, and which places do. Nothing where the rule itself sends the crew or any place will do.
        (Vector2 goal,System.Predicate<Vector2> fits) WorkPlace(Group g,FieldTrip trip)
        {
            var op=trip.Op;
            var at=trip.At;
            var team=Team(g);
            var from=team.Position;
            float eye=g.Stats.Eye;
            (Vector2,System.Predicate<Vector2>) Within(float reach,System.Predicate<Vector2> clear=null,float room=0) =>
                (Vector2.MoveTowards(at,from,reach*.9f),
                    p=>DistanceSquared(p,at)<=reach*reach && DistanceSquared(p,at)>=room*room && (clear==null || clear(p)));
            bool Walks(Vector2 p) => Map.Routes.OpenSegment(p,at,Travel.Foot);
            switch (op)
            {
                case FieldOp.Repair:
                    var vehicle=trip.Vehicle;
                    // Wait for the stop report instead of chasing each position sent while braking.
                    if (trip.WaitingForStop) return default;
                    Vector2 Edge(Vector2 p) => NearEdge(Routes.WreckSize(vehicle),vehicle.Position,vehicle.Reports[0].Facing,p);
                    return (Vector2.MoveTowards(Edge(from),from,ExcavatorReach*.9f),p=>FieldEngineering.Reach(Map,p,eye,Edge(p))==null);
                case FieldOp.Salvage:
                case FieldOp.Recover:
                    var hull=Least(vehicles,at,p=>p!=team.Leader && (op==FieldOp.Salvage ? p.Health==Condition.Dead && p.HullPresent :
                        p.Team.Side==g.Side && !p.Team.Wiped && p.RepairPoints>0));
                    if (hull==null) return default;
                    if (op==FieldOp.Recover)
                    {
                        at=hull.Position;
                        var load=Desk(g.Side).Units[hull.Team.Id];
                        return Within(TowReach,p=>TowRoom(g,load,Vector2.Distance(p,at))>=1);
                    }
                    at=WreckEdge(hull,from);
                    float arm=g.Stats.Excavates ? ExcavatorReach : 1.5f;
                    return (Vector2.MoveTowards(at,from,arm*.9f),p=>
                        WreckEdge(hull,p) is var edge && DistanceSquared(p,edge)<=arm*arm && Map.Routes.OpenSegment(p,edge,Travel.Foot));
                case FieldOp.ClearWorks:
                    var rubble=Map.StructureAt(at,1) is { Rubble:true, Cleared:false } fallen ? fallen : null;
                    at=FieldEngineering.Edge(rubble,at,from);
                    return (Vector2.MoveTowards(at,from,ExcavatorReach*.9f),p=>FieldEngineering.Reach(Map,p,eye,FieldEngineering.Edge(rubble,at,p),rubble)==null);
                case FieldOp.Roadblock: case FieldOp.Observation: case FieldOp.Camouflage:
                    return Within(Deployments.CrewReach(op),Walks);
                case FieldOp.AP: case FieldOp.AT: case FieldOp.IED: case FieldOp.Alarm: case FieldOp.Decoy:
                    // The whole squad has to stand outside the marked ground.
                    return Within(Minefields.Reach,Walks,2*Minefields.Radius);
                case FieldOp.Clear: return Within(Minefields.Reach,Walks);
                case FieldOp.Phone: return Phones.Terminal(g,at) is PhoneEnd near ? (near.At,p=>near.Near(p)) : (at,static _=>false);
                case FieldOp.Jam: return Within(JamReach);
                case FieldOp.Illuminate: return Within(LightRange);
                case FieldOp.Smoke:
                    // From the man with the grenade, wherever he walks in the squad.
                    float ahead=0;
                    foreach (var p in team.People) if (p.Kit.Carried==Special.Smoke && p.Mobile) ahead=Vector2.Distance(p.Position,from);
                    return Within(Mathf.Max(SmokeRange*.5f,SmokeRange-ahead));
                case FieldOp.SuppressArea:
                    float range=0;
                    foreach (var p in team.People) if (p.WeaponAvailable) range=Mathf.Max(range,g.Stats.Human ? p.Range : RakeRange(p,includeHeld:true));
                    SurveyForSuppression(g.Side);
                    if (SuppressedHouse(at,g.Side) is { } house)
                    {
                        at=house.Center;
                        float window=Map.SightBase(at,house)+1;
                        return Within(range,p=>Map.ClearViewAt(p,Map.SightBase(p,null)+eye,at,window,into:house,survey:suppressionSurvey));
                    }
                    // He has to see the ground itself, from one knee, as far as the light lets him.
                    range=Mathf.Min(range,new Look(team.Leader,Ticks,true).SurveyReach(at));
                    float knee=g.Stats.Human ? Laws.KneelingEye : eye;
                    return Within(range,p=>Look.GroundView(Map,p,knee+Map.BoardLift(p),at,Map.BoardLift(at)+.08f,null,-1,suppressionSurvey,false,0));
                default: return default;
            }
        }

        static Person Least(List<Person> all,Vector2 at,System.Predicate<Person> fits)
        {
            Person best=null;
            foreach (var p in all)
                if (fits(p) && (best==null || DistanceSquared(p.Position,at)<DistanceSquared(best.Position,at))) best=p;
            return best;
        }

        void StepTrips()
        {
            if (Ticks%10!=0) return;
            foreach (var f in turns)
            {
                var units=Desk(f.Side).Units;
                for (int i=0;i<units.Count;i++) if (units[i].Trip is FieldTrip trip) Advance(units[i],trip);
            }
        }

        static string RepairLost(Group vehicle) => $"Repair cancelled / {vehicle.Call} {vehicle.Activity}";

        // Keep a crew off the dispatch list while the paid work is in progress. A new order still releases it.
        bool KeepCrew(Group g) => Rules.IsAI(g.Side) &&
            (Deployed.Working(g) || Phones.Working(g) || Salvage.Working(g) || Team(g).BridgeWork!=null || JammerOf(Team(g)) is Jammer jam && Ticks<jam.End);

        void Advance(Group g,FieldTrip trip)
        {
            if (trip.Started)
            {
                if (!KeepCrew(g)) g.Trip=null;
                return;
            }
            var team=Team(g);
            if (!Able(g)) { if (!g.Commandable || g.Party>=0 || team.Wiped) g.Trip=null; return; }
            if (trip.Vehicle is { LostAt:>=0 } lost)
            {
                Transmit(team,Intent.Hold,g.Position,RepairLost(lost));
                return;
            }
            // On the way, or the word hasn't reached everyone.
            if (trip.WaitingForStop || team.AwaitingOrder(g) || g.Pending || team.MembersInTransit || team.Leader.TravelPending) return;
            // The scout or the parked gun can leave while the crew is on its way.
            if (Planner(team.Company) is Commander ai &&
                (trip.Op==FieldOp.Jam && (!ai.HasScoutReport(Ticks) || DistanceSquared(ai.lastScout,trip.At)>JamRadius*JamRadius) ||
                 trip.Op==FieldOp.Camouflage && !StillParked(g.Side,trip.At)))
            {
                g.Trip=null;
                return;
            }
            // A mission counts from where the crew says it stands.
            if (trip.Shells && DistanceSquared(g.Position,team.Position)>1) { team.NextReport=Ticks+1; return; }
            // The field it was sent to clear is gone, and another may lie there now.
            string answer=trip.Shells ? OffRange(g,trip.At) ? Distant : FireMission(g,trip.At,trip.Smoke) :
                trip.Vehicle!=null ? Engineering.Repair(g,trip.Vehicle,true) :
                trip.Op==FieldOp.Clear && trip.Ticket!=FieldTicket(g,trip.Op,trip.At) ? BattleOrder.Stale :
                FieldJob.Of(trip.Op).Does(this,g,trip.At,true);
            if (answer==null)
            {
                if (KeepCrew(g)) trip.Started=true;
                else g.Trip=null;
                return;
            }
            // What it is to work on has moved, or it was stopped short.
            if (answer==Distant)
            {
                var last=trip.Spot;
                if (Approach(g,trip,false) && (trip.Spot-last).sqrMagnitude>1) { Approach(g,trip,true); return; }
                answer=NoWay;
            }
            if (answer==trip.Waits) return;
            bool waits=Later(answer);
            if (waits) trip.Waits=answer;
            else g.Trip=null;
            team.Respond(trip.Name+" / "+answer,waits ? OrderReply.HeldUp : OrderReply.Refused);
            team.NextReport=Ticks+1;
        }
    }
}
