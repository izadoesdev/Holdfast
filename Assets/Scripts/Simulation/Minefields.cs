using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Force
    {
        // A driver's private obstacles must never enter the shared route grid.
        internal readonly List<Skirmish.Minefield> MarkedFields=new();
        readonly Dictionary<Vector2Int,List<Skirmish.Minefield>> mineCells=new();

        internal void MarkField(Skirmish.Minefield field)
        {
            MarkedFields.Add(field);
            var cell=Skirmish.Minefields.Cell(field.Point);
            if (!mineCells.TryGetValue(cell,out var fields)) mineCells.Add(cell,fields=new());
            fields.Add(field);
        }

        internal void ForgetField(Skirmish.Minefield field)
        {
            if (!MarkedFields.Remove(field)) return;
            var cell=Skirmish.Minefields.Cell(field.Point);
            var fields=mineCells[cell];
            bool removed=fields.Remove(field);
            Debug.Assert(removed);
            if (fields.Count==0) mineCells.Remove(cell);
        }

        // Only the stop decision is unordered. Tickets and reports keep discovery order.
        internal bool ApproachingMine(Person p)
        {
            bool foot=p.Team.Stats.Human;
            float margin=foot ? .65f : p.Driver?.HalfLength ?? 2;
            var pad=Vector2.one*Mathf.Ceil(Skirmish.Minefields.Radius+margin);
            var low=Skirmish.Minefields.Cell(p.Position-pad);
            var high=Skirmish.Minefields.Cell(p.Position+pad);
            for (int y=low.y;y<=high.y;y++)
            for (int x=low.x;x<=high.x;x++)
            {
                if (!mineCells.TryGetValue(new Vector2Int(x,y),out var fields)) continue;
                foreach (var field in fields)
                    if (field.Threatens(foot,p.Team.Side) && !p.AcceptsRisk(field) &&
                        field.Approaching(p.Position,p.RoadTarget,margin)) return true;
            }
            return false;
        }
    }

    internal sealed partial class Section
    {
        internal int RiskOrder, RiskField;
    }

    internal sealed partial class Person
    {
        internal int SlowedUntil;
        // The field he is laying or clearing, for as long as it takes him.
        internal Skirmish.Minefield Mine;
        internal Labour FieldLabour => Mine==null || Duty!=Duty.Working ? Labour.None : Mine.Armed ? Labour.Probe : Labour.Mine;

        internal bool AcceptsRisk(Skirmish.Minefield field) =>
            Team.RiskField==field.Id && Team.RiskOrder==LastOrder && HasTeamOrder &&
            Duty==Duty.Moving && patient==null;

        internal bool BlockedByMines => Mobile && Walking && !Inside && !pendingFoot &&
            Team.Company is Force force && force.MarkedFields.Count!=0 && force.ApproachingMine(this);

        bool WaitingAtField(int tick)
        {
            if (!BlockedByMines) return false;
            if (HasTeamOrder && Team.PausedFor==OrderPause.None) Team.PauseOrder(OrderPause.Minefield,tick);
            // Keep the patient's claim and the current route through a clearance stop.
            if (patient!=null) aidProgressAt=tick;
            Velocity=Vector2.zero;
            return true;
        }
    }

    public sealed partial class Skirmish
    {
        internal readonly Minefields Mines;

        // Only an explicit destination inside a marked field overrides avoidance.
        internal string DirectedMove(Group unit,Vector2 point,bool run=false,Vector2 heading=default,int escort=0)
        {
            if (!Registered(unit)) return "This unit can't take orders";
            if (escort!=0 && (escort<1 || escort>Teams(unit.Side).Count ||
                Teams(unit.Side)[escort-1].Role is not (Role.IFV or Role.Tank) ||
                !unit.Stats.Human && unit.Id+1!=escort)) return "The vehicle they follow is gone";
            if (MoveOrder(unit,point,run,heading,null,escort) is string error) return error;
            var field=Mines.Marked(unit.Side,point);
            if (field!=null && field.Threatens(unit.Stats.Human,unit.Side))
            {
                var team=Team(unit);
                if (team.Departure is { } departure) departure.RiskField=field.Id;
                else (team.RiskOrder,team.RiskField)=(unit.Issued,field.Id);
            }
            return null;
        }

        [LanState]
        internal sealed class Minefield : Workplace
        {
            internal override string Name => Armed ? "clearance" : "field";
            internal int Id, Side, Known, Serial, Burst;
            // The seats of whoever laid it and their allies: a decoy is for the others.
            [LanLocal("follows from Side")] internal int Friends;
            // The side that last cleared part of it. Only that side knows how far it is.
            internal int Cleared;
            internal FieldOp Kind;
            // Where it lies, and where whoever works at it came from, always outside the ring.
            internal Vector2 Point, From;
            internal Group Worker;
            internal Person Hand, Layer;
            internal bool Armed, Removed, DecoyReported;
            internal readonly int[] Observed=new int[4];
            internal bool Uncertain(int side,int tick) => (Friends&SideBit(side))==0 && tick-Observed[MatchRules.IndexOf(side)]>=Minefields.Fresh;
            internal bool SeenBy(int side) => (Known&SideBit(side))!=0;
            internal bool Contains(Vector2 at) => DistanceSquared(at,Point)<=Minefields.Radius*Minefields.Radius;
            // He lays it from inside the ring and clears it from a step outside.
            internal Vector2 Spot => Point+(From-Point).normalized*(Armed ? Minefields.Radius+1 : Minefields.Radius/2);
            internal bool InHand => Armed ? DistanceSquared(Hand.Position,Point)<=(Minefields.Radius+1.5f)*(Minefields.Radius+1.5f) :
                Contains(Hand.Position);
            internal bool Approaching(Vector2 from,Vector2 to,float margin) =>
                DistanceSquared(from,Point)<=(Minefields.Radius+margin)*(Minefields.Radius+margin) &&
                Vector2.Dot(Point-from,to-from)>0 && Contains(Battlefield.NearestOnLine(Point,from,to));
            // Nothing is live before the last mine is laid and its layer has left. Then it is dangerous until the last one is out.
            internal bool Threatens(bool foot,int side) => Armed && (foot ?
                Kind==FieldOp.AP || Kind==FieldOp.Decoy && (Friends&SideBit(side))==0 : Kind==FieldOp.AT);

            internal void State(ref LanHash h)
            {
                h.Add(Id); h.Add(Side); h.Add((int)Kind); h.Exact(Point); h.Exact(From); h.Add(Known);
                h.Add(Armed); h.Add(Burst); h.Add(Worker?.Side ?? 0); h.Add(Worker?.Id ?? -1); h.Add(Hand?.Key ?? -1);
                h.Add(Layer?.Key ?? -1);
                h.Add(Serial); h.Exact(Completed); h.Add(Cleared); h.Add(DecoyReported);
            }
        }

        internal sealed class Minefields
        {
            internal const float Reach=18, Radius=4;
            internal static Vector2Int Cell(Vector2 point) => Vector2Int.FloorToInt(point/Sector);
            internal const int Fresh=10*Production.TicksPerSecond, Memory=60*Production.TicksPerSecond;

            [LanLocal("Owning battle")] readonly Skirmish game;
            internal readonly List<Minefield> All=new();
            // Order previews ask about the crew, including when most fields are already armed.
            [LanLocal("Index of active mine crews")] readonly HashSet<Group> crews=new();
            int last;

            internal Minefields(Skirmish game) => this.game=game;

            internal Minefield Marked(int side,Vector2 at)
            {
                foreach (var field in game.Of(side).MarkedFields)
                    if (field.Contains(at)) return field;
                return null;
            }

            internal int Ticket(Group unit,FieldOp order,Vector2 at) =>
                order is FieldOp.Clear or FieldOp.Trigger ? Marked(unit.Side,at)?.Id ?? 0 : unit.Issued;

            internal bool Danger(Group unit,Vector2 at) =>
                unit!=null && Marked(unit.Side,at) is { Kind:FieldOp.IED } field &&
                field.Side==unit.Side && game.Near(field.Point,unit.Side,BlastCharge.Grenade.PressureRadius);

            internal bool Working(Group g) => g!=null && crews.Contains(g);

            bool CanWork(Group g,Vector2 at,Person hand=null)
            {
                if (!game.Orderable(g)) return false;
                var team=game.Team(g);
                var lead=hand ?? team.Leader;
                return !team.Isolated && !team.Wiped && team.Garrison==null && team.Work==null &&
                    (hand==null ? lead.CanSetPosture && !lead.TravelPending :
                        lead.Unhindered && (lead.Duty is Duty.Working or Duty.Waiting or Duty.Moving || TakesCover(lead))) &&
                    DistanceSquared(lead.Position,at)<=Reach*Reach;
            }

            // Fire on the way sends him to cover first. He goes on from there.
            static bool TakesCover(Person hand) => hand is { Health:Condition.Fit, Duty:Duty.SeekingShelter or Duty.Resting };

            // A decoy is cleared like the AP field it looks like, or the time would give it away. The man-hours for
            // laying one, and for an IED or an alarm, are game choices.
            internal float Seconds(FieldOp kind,bool clear,Section team)
            {
                bool engineers=team.Stats.EngineeringTools;
                return game.FieldSeconds(kind is FieldOp.AP or FieldOp.AT || clear && kind==FieldOp.Decoy ?
                    clear ? Laws.MineClearHours(team.Role) : Laws.MineLayHours :
                    clear ? engineers ? 1.8f : 8 : engineers ? 2.4f : 3.2f,team);
            }

            // For the crew that is at it now. Nothing while nobody is, or its work is paused.
            internal int SecondsLeft(Minefield field) => field.Worker!=null && game.FitForWork(field.Hand) ?
                field.SecondsLeft(Seconds(field.Kind,field.Armed,game.Team(field.Worker))) : 0;

            internal string Order(Group unit,FieldOp order,Vector2 at,bool apply)
            {
                var field=order is FieldOp.Clear or FieldOp.Trigger ? Marked(unit.Side,at) : null;
                var team=game.Team(unit);
                var force=team.Company;
                if (order is FieldOp.Clear or FieldOp.Trigger)
                {
                    if (field==null || !field.Armed && (order!=FieldOp.Clear || field.Worker!=null || field.Side!=unit.Side)) return "Choose a marked field";
                    if (field.Burst!=0) return "IED already triggered";
                    at=field.Point;
                    if (order==FieldOp.Trigger)
                    {
                        if (field.Side!=unit.Side || field.Kind!=FieldOp.IED) return "Choose one of your IEDs";
                        if (team.Isolated || !team.Leader.Mobile || !game.Supported(team)) return "No radio contact to set it off";
                        if (!apply) return null;
                        field.Burst=game.Ticks+2*Production.TicksPerSecond;
                        Release(field);
                        foreach (var army in game.sides)
                            if (field.SeenBy(army.Side) || game.Near(at,army.Side,12))
                                Report(field,army.Side,DeskUpdate.Mine,"IED warning / Move clear");
                        return null;
                    }
                    if (field.Uncertain(unit.Side,game.Ticks)) return "Nobody has seen this minefield lately. Send someone to look";
                    if (field.Worker?.Side==unit.Side) return "Clearance already underway";
                }
                bool clear=order==FieldOp.Clear, begun=false;
                if (!clear && Marked(unit.Side,at) is { Armed:false } half && half.Side==unit.Side && half.Kind==order)
                {
                    // Somebody began it and left.
                    if (half.Worker!=null) return Workplace.Taken;
                    begun=true;
                    field=half;
                    at=half.Point;
                }
                int cost=FieldJob.Of(order).Price(force.Faction);
                if (!clear && !begun)
                {
                    if (game.ProtectedYard(force,at)) return YardNotice;
                    if (!game.Map.Size.Inside(at,Radius) || !game.Map.Routes.Free(at,Travel.Foot)) return "Choose open ground";
                    foreach (var other in force.MarkedFields)
                        if (DistanceSquared(other.Point,at)<=4*Radius*Radius)
                            return "Too close to another marked field";
                }
                if (unit.Pending || unit.Boarding!=null || unit.Busy || Working(unit) || team.Garrison!=null || team.Work!=null) return Occupied;
                if (!CanWork(unit,at) || !game.Map.Routes.OpenSegment(team.Position,at,Travel.Foot))
                    return team.Leader.CanSetPosture ? Distant : UnderFire;
                if (!clear && !begun)
                {
                    if (game.Near(at,unit.Side,Radius))
                        return DistanceSquared(team.Position,at)<4*Radius*Radius ? Distant : "Your own units are standing there";
                    if (force.Wants(cost) is string error) return error;
                }
                if (!apply) return null;
                if (clear && !field.Armed)
                {
                    // Nothing is live yet. What isn't laid goes back.
                    force.Supplies+=field.Unspent(FieldJob.Of(field.Kind).Price(force.Faction));
                    Remove(field);
                    return null;
                }
                if (!clear && !begun)
                {
                    force.Supplies-=cost;
                    field=new Minefield { Id=++last, Side=unit.Side, Point=at, Kind=order, Known=game.Friends(unit.Side), Friends=game.Friends(unit.Side) };
                    All.Add(field);
                    foreach (var other in game.sides) if (!game.Hostile(other.Side,unit.Side)) other.MarkField(field);
                }
                else if (field.Removed || field.Worker!=null) return "This minefield can't be cleared now";
                if (clear) field.Cleared=unit.Side;
                field.Worker=unit;
                crews.Add(unit);
                field.Hand=team.Leader;
                field.Hand.Mine=field;
                var off=team.Position-field.Point;
                field.From=!field.Contains(team.Position) ? team.Position :
                    field.Point+(off==Vector2.zero ? Vector2.up : off.normalized)*(Radius+2);
                field.Serial=unit.Issued;
                return null;
            }

            void Report(Minefield field,int side,DeskUpdate kind,string message)
            {
                foreach (var force in game.sides)
                {
                    if (game.Hostile(force.Side,side)) continue;
                    if (!field.SeenBy(force.Side)) force.MarkField(field);
                    field.Known|=SideBit(force.Side);
                    field.Observed[MatchRules.IndexOf(force.Side)]=game.Ticks;
                    game.Desk(force.Side).LogAt(game.Ticks,kind,message,true,field.Point);
                }
            }

            void Release(Minefield field)
            {
                if (field.Worker==null) return;
                crews.Remove(field.Worker);
                field.Worker=null;
                var hand=field.Hand;
                field.Hand=null;
                hand.Mine=null;
                if (hand.Duty==Duty.Working && hand.Team.Work==null) hand.Duty=Duty.Waiting;
                // Without a new order he goes back to his squad.
                if (hand.Mobile && hand.Team.LastReceived==field.Serial && hand.Goal!=field.From &&
                    hand.Duty is Duty.Waiting or Duty.Moving) Walk(hand,field.From);
            }

            bool Walk(Person hand,Vector2 to) => hand.Accept(game.Map,to,hand.Team.LastOrder);

            // The last mine is laid. He leaves the ring first, whatever he was told since, so it never goes live around him.
            bool Leaving(Minefield field)
            {
                var hand=field.Hand;
                if (hand.Health==Condition.Dead || !field.Contains(hand.Position)) return false;
                if (hand.Duty==Duty.Working) hand.Duty=Duty.Waiting;
                if (hand.Duty==Duty.Waiting && !hand.TravelPending && (game.Ticks+field.Id)%5==0) Walk(hand,field.From);
                return true;
            }

            // One man goes to it and works there, and his squad covers him. Hit, pinned, called away or without his squad he
            // stops, and the field stays as far as it got.
            bool Finish(Minefield field)
            {
                var worker=field.Worker;
                var hand=field.Hand;
                if (!field.Armed && field.Progress>=1)
                {
                    if (Leaving(field)) return false;
                    Release(field);
                    game.Desk(worker.Side).LogAt(game.Ticks,DeskUpdate.Info,"Field ready",position:field.Point,unit:worker.Id);
                    field.Layer=hand;
                    field.Armed=true;
                    field.Completed=0;
                    return false;
                }
                // A wounded man comes first. He goes on with it afterwards.
                if (hand.InCare && hand.Mobile && game.Team(worker).LastReceived==field.Serial) return false;
                bool stop=game.Team(worker).LastReceived!=field.Serial || !CanWork(worker,field.Point,hand);
                if (!stop && (hand.TravelPending || TakesCover(hand) || !field.InHand))
                {
                    // Somebody in his way keeps him for a while, but he still goes there.
                    if (hand.TravelPending || TakesCover(hand) || hand.StillBlocked(game.Map,game.Ticks) ||
                        (hand.Goal!=field.Spot || hand.Short) && Walk(hand,field.Spot)) return false;
                    stop=true;
                }
                if (!stop)
                {
                    // Under fire he takes up his rifle like the others, and goes on once it is quiet.
                    bool ready=game.FitForWork(hand);
                    hand.Duty=ready ? Duty.Working : Duty.Waiting;
                    if (!ready) return false;
                    hand.TurnOnFoot(field.Point-hand.Position);
                    if (!field.Advance(Seconds(field.Kind,field.Armed,game.Team(worker))) || !field.Armed) return false;
                }
                Release(field);
                if (stop || !game.Map.Routes.OpenSegment(game.Team(worker).Position,field.Point,Travel.Foot))
                {
                    bool untouched=!field.Armed && field.Completed==0;
                    if (untouched)
                    {
                        var force=game.Of(field.Side);
                        force.Supplies+=FieldJob.Of(field.Kind).Price(force.Faction);
                    }
                    game.Desk(worker.Side).LogAt(game.Ticks,DeskUpdate.Interrupted,field.Completed==0 ? "Field work interrupted" : field.Left,true,field.Point,unit:worker.Id);
                    return untouched;
                }
                game.Desk(worker.Side).LogAt(game.Ticks,DeskUpdate.Info,"Field cleared",position:field.Point,unit:worker.Id);
                if (game.Hostile(worker.Side,field.Side))
                    foreach (var force in game.sides) if (!game.Hostile(force.Side,worker.Side)) force.ForgetField(field);
                game.Engineering.MarkPassage(worker.Side,field.Point,(field.Point-game.Team(worker).Position).normalized);
                return true;
            }

            void Remove(Minefield field)
            {
                Release(field);
                field.Removed=true;
                foreach (var force in game.sides) if (!game.Hostile(force.Side,field.Side)) force.ForgetField(field);
                All.Remove(field);
            }

            internal void Step()
            {
                if (last==0) return;
                for (int i=All.Count-1;i>=0;--i)
                {
                    var field=All[i];
                    if (field.Worker!=null && Finish(field) || field.Armed && Check(field))
                        // A contact can trigger the field before its clearance finishes.
                        Remove(field);
                }
                // Keep an opponent's last report even if someone else has since
                // cleared the field. Only a new look or the report clock retires it.
                foreach (var force in game.sides)
                {
                    var marks=force.MarkedFields;
                    if (marks.Count==0) continue;
                    int observer=MatchRules.IndexOf(force.Side);
                    for (int i=marks.Count-1;i>=0;i--)
                    {
                        var field=marks[i];
                        if (!game.Hostile(field.Side,force.Side) || field.Worker!=null && !game.Hostile(field.Worker.Side,force.Side)) continue;
                        int age=game.Ticks-field.Observed[observer];
                        if (age<Memory && !(field.Removed &&
                            (field.Burst!=0 || (game.Ticks+field.Id)%5==0 && Surveyed(field.Point,force.Side)))) continue;
                        force.ForgetField(field);
                        field.Known&=~SideBit(force.Side);
                    }
                }
            }

            bool Surveyed(Vector2 point,int side)
            {
                foreach (var p in game.PeopleNear(point,24,game.Friends(side)))
                    if (!game.Hostile(p.Team.Side,side) && p.Mobile && !p.Inside && !p.Team.Isolated &&
                        CanSurvey(p,point,DistanceSquared(p.Position,point))) return true;
                return false;
            }

            bool CanSurvey(Person p,Vector2 at,float distance2) =>
                distance2<=24*24 && !p.Pinned && (p.Team.Role is Role.Engineer or Role.Scout ||
                    p.Team.Role==Role.Line && !p.Team.Stats.Unarmed && distance2<=12*12 &&
                    (!p.Walking || p.Stance!=Stance.Stand)) && new Look(p,game.Ticks,true).Sees(game.Map,at,.35f);

            bool Check(Minefield field)
            {
                var at=field.Point;
                if (field.Burst!=0 && game.Ticks>=field.Burst)
                {
                    Burst(field,at,null);
                    return true;
                }
                // AP and AT mines can also catch friendly units.
                int mask=field.Kind is FieldOp.AP or FieldOp.AT ? NeedsAid-1 : game.Opponents(field.Side);
                foreach (var p in game.PeopleNear(at,24,mask))
                {
                    if (!p.Mobile || p.Airborne || p.Inside || p.Team.Isolated) continue;
                    var team=p.Team;
                    float d=DistanceSquared(p.Position,at);
                    if (d>24*24) continue;
                    bool survey=(game.Ticks+p.ScanTurn)%5==0;
                    if (!survey && d>Radius*Radius && (field.Burst==0 || d>12*12)) continue;
                    bool known=field.SeenBy(team.Side);
                    if (!known && field.Burst!=0 && d<=12*12)
                        Report(field,team.Side,DeskUpdate.Mine,"IED warning / Move clear");
                    else if (game.Hostile(team.Side,field.Side) && survey &&
                        (!known || field.Observed[MatchRules.IndexOf(team.Side)]!=game.Ticks) && CanSurvey(p,at,d))
                    {
                        if (!known) Report(field,team.Side,DeskUpdate.Hazard,"Hazard spotted / Marked on map");
                        else foreach (var force in game.sides) if (!game.Hostile(force.Side,team.Side)) field.Observed[MatchRules.IndexOf(force.Side)]=game.Ticks;
                        known=true;
                    }
                    if (field.Kind==FieldOp.IED) continue;
                    bool entering=d<=Radius*Radius && !field.Contains(p.Previous);
                    if (field.Kind==FieldOp.Alarm)
                    {
                        if (!entering || !game.Hostile(team.Side,field.Side)) continue;
                        Report(field,field.Side,DeskUpdate.EnemyInfantry,"Alarm / Movement detected");
                        return true;
                    }
                    if (!field.Threatens(team.Stats.Human,team.Side)) continue;
                    if (known && !p.AcceptsRisk(field))
                    {
                        // Use the local bypass without turning a private report into a global obstacle.
                        if (p.Walking && d>Radius*Radius && survey &&
                            Battlefield.DistanceToLine(at,p.Position,p.RoadTarget)<=Radius)
                        {
                            var target=p.RoadTarget;
                            bool decoy=field.Kind==FieldOp.Decoy && !field.DecoyReported;
                            bool stopped=decoy && team.PausedFor==OrderPause.Minefield && p.BlockedByMines;
                            p.PassVehicle(game.Map.Routes,at,Vector2.zero,game.Ticks,pedestrian:true);
                            if (decoy && (stopped || p.Skirts && p.RoadTarget!=target) &&
                                game.Visible(p,field.Side,record:false))
                            {
                                field.DecoyReported=true;
                                game.Desk(field.Side).LogAt(game.Ticks,DeskUpdate.Decoyed,"Decoy worked",position:at);
                            }
                        }
                        continue;
                    }
                    if (!entering) continue;
                    if (field.Kind!=FieldOp.Decoy) Burst(field,p.Position,p);
                    return true;
                }
                return false;
            }

            void Burst(Minefield field,Vector2 at,Person contact)
            {
                var source=new HitSource(field.Layer,field.Kind switch
                {
                    FieldOp.IED=>BattleCause.IED, FieldOp.AT=>BattleCause.ATMine, _=>BattleCause.APMine
                });
                var vehicle=contact?.Team.Stats.Human==false ? contact : null;
                if (contact==null)
                {
                    float closest=Radius*Radius;
                    foreach (var candidate in game.vehicles)
                    {
                        float d=DistanceSquared(candidate.Position,at);
                        if (!candidate.Mobile || candidate.Airborne || candidate.Team.Isolated || d>closest ||
                            !game.Map.ClearView(at,.1f,candidate.Position,1.5f)) continue;
                        vehicle=candidate;
                        closest=d;
                    }
                }
                var point=at.World(game.Map.CollisionFloor(at)+.1f);
                var burst=new Grenade(point,game.Ticks,source.Cause);
                game.AllGrenades.Add(burst);
                foreach (var (side,picture) in game.pictures)
                    if (game.SeenBlast(point+Vector3.up,side)) picture.Grenades.Add(burst);
                    else if (burst.HeavyGround) ++picture.UnseenHeavy;
                    else ++picture.UnseenBursts;
                game.ShakeGround(at);
                game.Explode(BlastCharge.Grenade,point,null,vehicle,source:source);
                if (vehicle==null) return;
                vehicle.Wound(false,game.Ticks,contact==null ? 3 : 5,source:source);
                if (contact!=null) vehicle.SlowedUntil=game.Ticks+8*Production.TicksPerSecond;
                // A field triggers under the vehicle on entry. A remote charge may go off beside it.
                if (!vehicle.Mobile || vehicle.Team.Stats.Helicopter) return;
                var part=vehicle.Team.Vehicle.Plates.GearAt(vehicle.Local(field.Point-vehicle.Position),contact!=null);
                if (part!=HullPart.None) game.StopDrive(vehicle,part);
            }

            internal void State(ref LanHash h)
            {
                if (last==0) return;
                h.Add(last);
                foreach (var force in game.sides)
                {
                    h.Add(force.MarkedFields.Count);
                    foreach (var m in force.MarkedFields)
                    {
                        h.Add(m.Id); h.Add(m.Observed[MatchRules.IndexOf(force.Side)]);
                        if (m.Removed) { h.Exact(m.Point); h.Add((int)m.Kind); }
                    }
                }
                h.Add(All.Count);
                foreach (var m in All) m.State(ref h);
            }
        }
    }
}
