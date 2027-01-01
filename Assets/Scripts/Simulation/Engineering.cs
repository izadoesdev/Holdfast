using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        internal Vector2? RepairPoint;
        // The kit stays unpacked for a minute. The repair itself stays on the hull.
        internal int Repairer, Prepared, LastRepair, RepairSize;
        internal int Setup(int id,int tick) => id==Repairer && tick-LastRepair<=60*Production.TicksPerSecond ? Prepared : 0;
        internal bool WatchedAt(Vector2 at) =>
            Team.Company?.Known?.For(Team.Stats,Team.Equipment,0,0,default,Position,at,squad:Team)?.Reaches(at)!=null;

        internal bool TryRepairPlace(Battlefield map,Section vehicle,Vector2 at,Vector2 contact)
        {
            if (!TryDoor(map,vehicle,at)) return false;
            localHome??=(Position,OwnStep.None);
            RepairPoint=contact;
            return true;
        }

        internal void LeaveRepair(int order)
        {
            RepairPoint=null;
            if (!HasTeamOrder || LastOrder!=order || !Mobile) return;
            if (Duty==Duty.Moving || Stalled) StopAidRoute();
            if (Duty is Duty.Moving or Duty.Working) Duty=Duty.Waiting;
        }
    }

    public sealed partial class Skirmish
    {
        // No more people than this find room to work at one hull.
        internal const int Fitters=2;

        internal readonly FieldEngineering Engineering;

        bool EngineeringContact(Person p) =>
            p.Pinned || p.UnderFire(Ticks) || Ticks<p.FireUntil || Ticks<p.ThrowUntil || Ticks<p.DiveUntil;

        // Taking cover, seeing to a wounded man and the walk back are one interruption. A replacement order still wins.
        bool AwayFromWork(Person p) => EngineeringContact(p) || p.InCare ||
            p.Duty is Duty.SeekingShelter or Duty.Resting or Duty.Moving or Duty.Returning || p.Walking;

        OrderPause OffWork(Person p) => p.InCare && !EngineeringContact(p) ? OrderPause.Helping : OrderPause.UnderFire;

        bool WaitForWork(Section crew,Vector2? returnTo=null)
        {
            var lead=crew.Leader;
            if (EngineeringContact(lead) || lead.InCare)
            {
                // Contact on the crew itself counts before whatever else it was waiting for.
                var waits=crew.PausedFor==OrderPause.VehicleBusy ? OrderPause.VehicleBusy : OrderPause.Supplies;
                if (!crew.WorkPaused && !crew.PauseOrder(OffWork(lead),Ticks,after:waits)) return false;
                if (lead.Duty==Duty.Working) lead.Duty=Duty.Waiting;
                return true;
            }
            if (!crew.WorkPaused) return false;
            if (AwayFromWork(lead)) return true;
            if (returnTo is Vector2 at && !lead.Short && !lead.Stalled && lead.Goal!=at &&
                lead.HasTeamOrder && lead.Accept(Map,at,crew.LastOrder) && lead.Walking) return true;
            return !crew.ResumeOrder(crew.PausedFor,Ticks);
        }

        [LanState]
        internal sealed class FieldWork : Workplace
        {
            internal override string Name => Vehicle==null ? "clearance" : "repair";
            // Nobody, while a place that is partly cleared waits for the next squad.
            internal Group Unit;
            internal Group Vehicle;
            internal int Side, Order, VehicleOrder, Price, Elapsed;
            internal Vector2 At;
            internal Structure Rubble;
            internal (Works type,Vector2 a,Vector2 b,int side) Fence;

            internal void State(ref LanHash h)
            {
                h.Add(Side); h.Add(Unit?.Id ?? -1); h.Add(Order); h.Add(Vehicle?.Id ?? -1);
                h.Add(VehicleOrder); h.Add(Price); h.Add(Elapsed); h.Exact(Completed);
                h.Exact(At); h.Add(Rubble?.Id ?? -1); h.Add((int)Fence.type); h.Add(Fence.side);
                h.Exact(Fence.a); h.Exact(Fence.b);
            }
        }

        internal sealed class FieldEngineering
        {
            internal const int CutWireCost=5, ClearSteelCost=15, ClearRubbleCost=25;
            const string Cancelled="Field work cancelled";
            internal const string Interrupted="Field work interrupted";

            [LanLocal("Owning battle")] readonly Skirmish game;
            internal readonly List<FieldWork> Jobs=new();
            internal readonly List<(int side,Vector2 at,Vector2 along,Travel mode,int until)> Passages=new();
            int passageRevision;

            internal FieldEngineering(Skirmish game) => this.game=game;

            internal bool Working(Group g)
            {
                if (g==null) return false;
                foreach (var work in Jobs)
                    if (work.Unit==g || work.Vehicle==g) return true;
                return false;
            }

            internal bool Repairing(Section vehicle)
            {
                foreach (var work in Jobs)
                    if (work.Vehicle!=null && work.Elapsed>0 && game.Team(work.Vehicle)==vehicle) return true;
                return false;
            }

            bool ApproachHull(Person p,Section vehicle,ref bool watched)
            {
                const float reach=.55f;
                System.Span<(Vector2 at,Vector2 contact,float distance)> places=stackalloc (Vector2,Vector2,float)[12];
                int count=0;
                for (int face=0;face<4;face++)
                {
                    var edge=HullEdge(vehicle,face,reach,out var normal,out float span);
                    var along=Vector2.Perpendicular(normal);
                    span-=RoadUser.Shoulder;
                    float center=Mathf.Clamp(Vector2.Dot(p.Position-edge,along),-span,span);
                    for (int file=0;file<3;file++)
                    {
                        float offset=center+Production.Spread(file)*1.5f;
                        if (Mathf.Abs(offset)>span) continue;
                        var at=edge+along*offset;
                        var distance=DistanceSquared(p.Position,at);
                        int i=count++;
                        while (i>0 && places[i-1].distance>distance) { places[i]=places[i-1]; --i; }
                        places[i]=(at,at-normal*reach,distance);
                    }
                }
                for (int i=0;i<count && game.Map.Routes.DetourSpare;i++)
                {
                    var (at,contact,_)=places[i];
                    if (!game.Map.RoomFor(p,at) || !game.TransportClear(vehicle,at)) continue;
                    if (p.WatchedAt(at)) { watched=true; continue; }
                    if (p.TryRepairPlace(game.Map,vehicle,at,contact))
                        return true;
                }
                return false;
            }

            // The squad holds its ground. Only the hands at the hull count towards repair.
            string WorkAtHull(Section crew,Section vehicle,FieldWork work)
            {
                int hands=0;
                bool working=false, watched=false;
                foreach (var p in crew.People)
                {
                    if (p.RepairPoint is not Vector2 contact) continue;
                    if (!p.Mobile || !p.HasTeamOrder || p.Health!=Condition.Fit || p.InCare || game.EngineeringContact(p) ||
                        p.Stalled || p.Short || !p.Walking && (!game.ReadyForWork(p) || (p.Position-contact).sqrMagnitude>.75f*.75f))
                    {
                        p.LeaveRepair(work.Order);
                        continue;
                    }
                    if (p.WatchedAt(p.Walking ? p.Goal : p.Position))
                    {
                        p.LeaveRepair(work.Order);
                        watched=true;
                        continue;
                    }
                    hands++;
                    if (p.Walking) continue;
                    var toward=contact-p.Position;
                    p.TurnOnFoot(toward);
                    if (Vector2.Dot(p.Facing,toward.normalized)<.95f) continue;
                    p.Duty=Duty.Working;
                    working=true;
                }
                if (hands<Fitters)
                    foreach (var p in crew.People)
                    {
                        if (p.RepairPoint.HasValue || !game.ReadyForWork(p) || p.Health!=Condition.Fit || p.InCare || game.EngineeringContact(p)) continue;
                        if (ApproachHull(p,vehicle,ref watched) && ++hands==Fitters) break;
                    }
                if (hands==0 && watched)
                {
                    work.Elapsed=0;
                    crew.PauseOrder(OrderPause.Watched,game.Ticks);
                    return null;
                }
                if (crew.PausedFor==OrderPause.Watched) crew.ResumeOrder(OrderPause.Watched,game.Ticks);
                if (hands==0)
                {
                    // One man failing to find a spot cannot cancel the other fitters' walk back.
                    foreach (var p in crew.People)
                        if (p.Mobile && p.Health==Condition.Fit && p.HasTeamOrder && game.AwayFromWork(p) &&
                            (crew.WorkPaused || crew.PauseOrder(game.OffWork(p),game.Ticks,after:OrderPause.Supplies))) return null;
                    if (game.Map.Routes.DetourSpare) return "No one can reach the hull";
                }
                if (crew.WorkPaused && (!working || !crew.ResumeOrder(crew.PausedFor,game.Ticks)))
                    return null;
                if (!working) work.Elapsed=0;
                else if (++work.Elapsed==1) crew.NextReport=game.Ticks+1;
                return null;
            }

            string Refusal(Group unit,Vector2 at,bool clearance=false)
            {
                if (!game.Able(unit) || !unit.Stats.FieldRepairs && !(clearance && unit.Role==Role.Line))
                    return clearance ? "Select engineers, riflemen or a digger" : "Select engineers or a digger";
                if (!game.Map.Size.Inside(at)) return "Choose a point on the field";
                return null;
            }

            // Whether the crew can begin at that place now.
            string Beginning(Group unit,Vector2 at,Structure building=null,Person hull=null)
            {
                var crew=game.Team(unit);
                if (Working(unit) || crew.AwaitingOrder(unit) || crew.Garrison!=null || unit.Boarding!=null || crew.Supply!=null ||
                    crew.Work!=null || crew.InboundOrder || crew.Wiped || crew.Isolated || !crew.Leader.Mobile ||
                    crew.Leader.InCare || crew.Leader.Inside || !Parked(crew)) return Occupied;
                return OutOfReach(crew,at,building,hull) ?? (game.EngineeringContact(crew.Leader) ? UnderFire : null);
            }

            bool Repairable(Section vehicle) => game.RepairReady(vehicle) && !vehicle.Leader.TurningHull;

            string OutOfReach(Section crew,Vector2 at,Structure building=null,Person hull=null)
            {
                var from=crew.Position;
                if (hull!=null) at=WreckEdge(hull,from);
                else at=Edge(building,at,from);
                return Reach(game.Map,from,crew.Leader.EyeHeight(game.Map,game.Ticks),at,building);
            }

            internal static Vector2 Edge(Structure building,Vector2 at,Vector2 from)
            {
                if (building==null) return at;
                var edge=building.Half+Vector2.one*building.Toe;
                return building.ToWorld(Vector2.Max(-edge,Vector2.Min(edge,building.ToLocal(from))));
            }

            // Too far away, or something stands in between: closer or further round it can be done.
            internal static string Reach(Battlefield map,Vector2 from,float height,Vector2 at,Structure building=null)
            {
                if (DistanceSquared(from,at)>ExcavatorReach*ExcavatorReach) return Distant;
                float eye=map.SightBase(from,null)+height, end=map.SightBase(at,building)+1.7f;
                return map.ClearViewAt(from,eye,at,end,into:building) && map.ClearSmoke(from.World(eye),at.World(end),dust:false) ?
                    null : Distant;
            }

            internal string Reinforce(Group unit,Vector2 at,bool apply)
            {
                if (Refusal(unit,at) is string error) return error;
                var b=game.Map.StructureAt(at);
                if (b==null || b.Collapsed) return "Choose a standing building";
                return (apply ? game.Refit(b,Works.Fortify,new[]{unit},side:unit.Side) :
                    game.RefitQuote(game.Of(unit.Side),b,Works.Fortify)).Error;
            }

            internal const string NoVehicle="Choose another friendly vehicle";

            internal Group RepairTarget(Group unit,Vector2 at,int assigned=-1)
            {
                Group target=null;
                float best=Production.VehicleRadius*Production.VehicleRadius;
                foreach (var g in game.Desk(unit.Side).Units)
                {
                    if (g==unit || g.Stats.Human || assigned>=0 && g.Id!=assigned) continue;
                    float d=DistanceSquared(g.Position,at);
                    if (d>best || !game.Able(g,allowDisabled:true)) continue;
                    target=g;
                    best=d;
                }
                return target;
            }

            internal string Repair(Group unit,Vector2 at,bool apply,int assigned=-1) =>
                Refusal(unit,at) ?? Repair(unit,RepairTarget(unit,at,assigned),apply);

            internal string Repair(Group unit,Group target,bool apply)
            {
                if (target==null || !game.Able(target,allowDisabled:true)) return NoVehicle;
                var vehicle=game.Team(target);
                if (vehicle.Leader.RepairPoints<=0) return "Hull undamaged";
                foreach (var work in Jobs)
                    if (work.Vehicle==target) return Tended;
                // A digger at its own work has to leave it first.
                if (Working(target) || vehicle.AwaitingOrder(target) || vehicle.InboundOrder || vehicle.Work!=null || vehicle.Leader.Airborne ||
                    vehicle.Leader.TurningHull || !Parked(vehicle)) return Rolling;
                if (!game.RepairReady(vehicle)) return UnderFire;
                if (Beginning(unit,vehicle.Position,hull:vehicle.Leader) is string reach) return reach;
                int price=vehicle.RepairCost;
                if (apply) Begin(unit,new FieldWork { Vehicle=target,VehicleOrder=target.Issued,
                    At=vehicle.Position,Price=price },$"Repair {target.Call} / {price} per point");
                return null;
            }

            static bool Barrier(Works type) => type!=Works.Trench;

            internal string Clear(Group unit,Vector2 at,bool apply)
            {
                if (Refusal(unit,at,true) is string error) return error;
                if (game.Deployed.Begun(unit.Side,at) is { Builder:null } half)
                {
                    if (Beginning(unit,half.At) is string away) return away;
                    if (apply) game.Deployed.Remove(game.Deployed.All.IndexOf(half));
                    return null;
                }
                (Works type,Vector2 a,Vector2 b,int side) fence=default;
                var nearest=at;
                float best=2.5f*2.5f;
                foreach (var line in game.Map.Defences)
                {
                    if (!Barrier(line.type)) continue;
                    var point=Battlefield.NearestOnLine(at,line.a,line.b);
                    float d=DistanceSquared(at,point);
                    if (d>=best) continue;
                    best=d;
                    nearest=point;
                    fence=line;
                }
                bool barrier=Barrier(fence.type);
                var rubble=barrier ? null : game.Map.StructureAt(at,1);
                if (barrier) at=nearest;
                else if (rubble is { Rubble:true, Cleared:false }) at=rubble.Center;
                else
                {
                    rubble=null;
                    if (game.Decks.Site(at) is { } span && game.Decks.At(span,unit.Side) is { Crew:null } deck)
                    {
                        if (Beginning(unit,deck.Bank) is string away) return away;
                        if (apply) game.Decks.Cancel(deck);
                        return null;
                    }
                    if (!game.Deployed.ClearRoadblock(unit,at,false)) return "Choose a wall, wire, tank traps, a roadblock or collapsed building";
                }
                if (rubble is { Inside:>0 } && rubble.Side==unit.Side) return "Your people are fighting from these ruins";
                var work=Jobs.Count==0 ? null : PartlyCleared(unit.Side,at,fence.type,rubble);
                if (work?.Unit!=null) return Workplace.Taken;
                if (work!=null) at=work.At;
                if (Beginning(unit,at,rubble) is string reach) return reach;
                var force=game.Of(unit.Side);
                bool wire=fence.type==Works.Wire;
                int price=wire ? CutWireCost : rubble!=null ? ClearRubbleCost : ClearSteelCost;
                if (force.Wants(price) is string shortage) return shortage;
                if (!apply) return null;
                string name=wire ? "Cut wire" : rubble!=null ? "Clear rubble" : barrier ? "Clear "+Blueprint.Of(fence.type).Name.ToLowerInvariant() : "Clear roadblock";
                work??=new FieldWork { At=at,Rubble=rubble };
                work.Fence=fence;
                work.Price=price;
                Begin(unit,work,$"{name} / {price} supplies");
                return null;
            }

            // Another cut can have split the line since, so the place counts and not the ends of the line. An enemy at work
            // here stays unknown.
            FieldWork PartlyCleared(int side,Vector2 at,Works type,Structure rubble)
            {
                foreach (var work in Jobs)
                    if (work.Vehicle==null && work.Fence.type==type && work.Rubble==rubble &&
                        (work.Unit==null || work.Side==side) &&
                        (rubble!=null || DistanceSquared(at,work.At)<=2.5f*2.5f)) return work;
                return null;
            }

            bool StillThere(FieldWork work)
            {
                if (work.Rubble!=null) return !work.Rubble.Cleared;
                if (Barrier(work.Fence.type))
                {
                    foreach (var line in game.Map.Defences)
                        if (line.type==work.Fence.type &&
                            DistanceSquared(work.At,Battlefield.NearestOnLine(work.At,line.a,line.b))<.01f) return true;
                    return false;
                }
                foreach (var item in game.Deployed.All)
                    if (item.Kind==FieldOp.Roadblock && item.Ready &&
                        DistanceSquared(work.At,item.Nearest(work.At))<=2.5f*2.5f) return true;
                return false;
            }

            // Rubble is carried off by the cubic metre. Nothing published times the rest, so its man-hours are game choices. It
            // is more work without the engineers' tools and less with the Union's. An excavator does as much as three engineers.
            internal const float WithoutTools=8/3f, ClearMachine=4.5f;
            float ClearSeconds(FieldWork work,Section crew) => work.Rubble is { } ruin ?
                Laws.WorkSeconds(ruin.Debris,0,crew.Vehicle?.Bucket ?? 0,game.HandsReady(crew)) :
                game.FieldSeconds((work.Fence.type==Works.Wire ? 2.4f : 4.8f)*
                    (crew.Role==Role.Line ? WithoutTools : 1)*(crew.Company.Faction==Faction.Union ? .8f : 1),crew,ClearMachine);

            void Begin(Group unit,FieldWork work,string label)
            {
                var crew=game.Team(unit);
                game.Transmit(crew,Intent.SupplyWait,crew.Position,label);
                work.Unit=unit;
                work.Side=unit.Side;
                work.Order=unit.Issued;
                work.Elapsed=0;
                if (!Jobs.Contains(work)) Jobs.Add(work);
            }

            internal void MarkPassage(int side,Vector2 at,Vector2 along,Travel mode=Travel.Foot)
            {
                var axis=along==Vector2.zero ? Vector2.up : along.normalized;
                if (game.Map.Routes.OpenSegment(at-axis*3,at+axis*3,mode))
                    Passages.Add((side,at,axis,mode,game.Ticks+60*Production.TicksPerSecond));
            }

            string FinishClearing(FieldWork work,Section crew)
            {
                var along=work.At-crew.Position;
                Travel mode=Travel.Wheel;
                if (Barrier(work.Fence.type))
                {
                    int index=game.Map.Defences.IndexOf(work.Fence);
                    if (index<0) return "Obstacle already cleared";
                    game.Map.ClearDefence(index,work.At);
                    along=Vector2.Perpendicular(work.Fence.b-work.Fence.a);
                    if (work.Fence.type==Works.Wire) mode=Travel.Foot;
                }
                else if (work.Rubble!=null)
                {
                    if (work.Rubble.Cleared) return "Rubble already cleared";
                    if (work.Rubble.Inside>0) return "Somebody is still in the ruins";
                    game.Map.ClearRubble(work.Rubble);
                }
                else if (!game.Deployed.ClearRoadblock(work.Unit,work.At,true)) return "Roadblock no longer in sight";
                game.Of(crew.Side).Supplies-=work.Price;
                int before=Passages.Count;
                MarkPassage(crew.Side,work.At,along,mode);
                return Passages.Count>before ? "Passage marked" : "Obstacle removed / The way is still blocked";
            }

            internal void Step()
            {
                // Each lane was open when appended. Only a route change can close it before expiry.
                int expired=0;
                while (expired<Passages.Count && game.Ticks>=Passages[expired].until) ++expired;
                if (expired>0) Passages.RemoveRange(0,expired);
                if (passageRevision!=game.Map.Routes.Revision)
                {
                    passageRevision=game.Map.Routes.Revision;
                    for (int i=Passages.Count-1;i>=0;--i)
                    {
                        var lane=Passages[i];
                        if (!game.Map.Routes.OpenSegment(lane.at-lane.along*3,lane.at+lane.along*3,lane.mode))
                            Passages.RemoveAt(i);
                    }
                    for (int i=Jobs.Count-1;i>=0;--i)
                        if (Jobs[i].Unit==null && !StillThere(Jobs[i])) Jobs.RemoveAt(i);
                }
                for (int i=Jobs.Count-1;i>=0;--i)
                {
                    var work=Jobs[i];
                    if (work.Unit==null) continue;
                    var crew=game.Team(work.Unit);
                    var lead=crew.Leader;
                    var vehicle=work.Vehicle==null ? null : game.Team(work.Vehicle);
                    bool onFoot=vehicle!=null && crew.Stats.Human;
                    string result=null;
                    if (crew.LastReceived>work.Order || !game.Able(work.Unit) || crew.Wiped || crew.Isolated || !lead.Mobile)
                        result=Cancelled;
                    else if (crew.LastReceived<work.Order) continue;
                    else if (crew.LastOrder!=work.Order || crew.Work!=null) result=Interrupted;
                    else if (work.Vehicle is { LostAt:>=0 } lost) result=RepairLost(lost);
                    else if (!onFoot && game.WaitForWork(crew)) continue;
                    else if (!onFoot && (!lead.HasTeamOrder || !Parked(crew) || lead.Inside ||
                        lead.Duty is not (Duty.Waiting or Duty.Working)))
                        result=Interrupted;
                    else if (vehicle==null)
                        result=OrderCheck.Cost(crew.Company,work.Price).Error ?? OutOfReach(crew,work.At,work.Rubble);
                    else if (vehicle.Leader.RepairPoints==0) result="Hull repaired";
                    else if (vehicle.LastReceived!=work.VehicleOrder || vehicle.Wiped || vehicle.Isolated || !vehicle.Leader.Mobile ||
                        DistanceSquared(vehicle.Position,work.At)>Production.VehicleRadius*Production.VehicleRadius)
                        result="The vehicle drove off or can't be repaired";
                    else if (!Repairable(vehicle))
                    {
                        // The job waits. Uncounted, it doesn't stop the hull backing out of the fire.
                        work.Elapsed=0;
                        if (onFoot)
                        {
                            foreach (var p in crew.People)
                                if (p.RepairPoint.HasValue) p.LeaveRepair(work.Order);
                            if (game.WaitForWork(crew)) continue;
                        }
                        else if (lead.Duty==Duty.Working) lead.Duty=Duty.Waiting;
                        crew.PauseOrder(OrderPause.VehicleBusy,game.Ticks,after:OrderPause.Supplies);
                        continue;
                    }
                    else if (crew.Company.Supplies<work.Price)
                    {
                        crew.PauseOrder(OrderPause.Supplies,game.Ticks,after:OrderPause.VehicleBusy);
                        continue;
                    }
                    else
                    {
                        crew.ResumeOrder(OrderPause.Supplies,game.Ticks);
                        crew.ResumeOrder(OrderPause.VehicleBusy,game.Ticks);
                        result=onFoot ? WorkAtHull(crew,vehicle,work) : OutOfReach(crew,work.At,hull:vehicle.Leader);
                    }

                    if (result==null)
                    {
                        if (!onFoot)
                        {
                            if (++work.Elapsed==1) crew.NextReport=game.Ticks+1;
                            lead.Duty=Duty.Working;
                            if (crew.Stats.Human) lead.TurnOnFoot(work.At-lead.Position);
                        }
                        if (vehicle!=null)
                        {
                            if (work.Elapsed>0 && crew.PausedFor==OrderPause.None)
                                game.MendHull(vehicle,crew,1);
                            work.Done=game.RepairShare(vehicle);
                            continue;
                        }
                        if (!work.Advance(ClearSeconds(work,crew))) continue;
                        result=FinishClearing(work,crew);
                    }
                    bool stays=vehicle==null && work.Completed>0 && StillThere(work);
                    if (stays) work.Unit=null;
                    else Jobs.RemoveAt(i);
                    if (onFoot)
                        foreach (var p in crew.People)
                            if (p.RepairPoint.HasValue) p.LeaveRepair(work.Order);
                    if (crew.LastOrder==work.Order && crew.Work==null)
                    {
                        foreach (var p in crew.People)
                            if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                        crew.Accepted=default;
                        crew.Respond(result);
                        crew.NextReport=game.Ticks+1;
                    }
                    if (stays && result is (Cancelled or Interrupted))
                        game.Desk(crew.Side).LogAt(game.Ticks,DeskUpdate.Interrupted,work.Left,position:work.At,unit:crew.Id);
                    else game.Desk(crew.Side).LogAt(game.Ticks,DeskUpdate.Info,$"{crew.Call} / {result}",position:work.At,unit:crew.Id);
                }
            }

            internal void State(ref LanHash h)
            {
                h.Add(Jobs.Count);
                foreach (var work in Jobs) work.State(ref h);
                foreach (var building in game.Map.Structures) h.Add(building.Cleared);
                h.Add(passageRevision);
                h.Add(Passages.Count);
                foreach (var lane in Passages)
                {
                    h.Add(lane.side); h.Exact(lane.at); h.Exact(lane.along); h.Add((int)lane.mode); h.Add(lane.until);
                }
            }
        }
    }
}
