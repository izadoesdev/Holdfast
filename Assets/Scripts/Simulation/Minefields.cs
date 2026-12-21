using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum MineOrder { AP, AT, IED, Alarm, Decoy, Clear, Trigger }

    public sealed partial class Force
    {
        // A driver's private obstacles must never enter the shared route grid.
        internal readonly List<Skirmish.Minefield> MarkedFields=new();
        readonly Dictionary<Vector2Int,List<Skirmish.Minefield>> mineCells=new();

        internal void MarkField(Skirmish.Minefield field)
        {
            MarkedFields.Add(field);
            var cell=Skirmish.MineCell(field.Point);
            if (!mineCells.TryGetValue(cell,out var fields)) mineCells.Add(cell,fields=new());
            fields.Add(field);
        }

        internal void ForgetField(Skirmish.Minefield field) => ForgetField(MarkedFields.IndexOf(field));

        internal void ForgetField(int index)
        {
            if (index<0) return;
            var field=MarkedFields[index];
            MarkedFields.RemoveAt(index);
            var cell=Skirmish.MineCell(field.Point);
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
            var pad=Vector2.one*Mathf.Ceil(Skirmish.MineRadius+margin);
            var low=Skirmish.MineCell(p.Position-pad);
            var high=Skirmish.MineCell(p.Position+pad);
            for (int y=low.y;y<=high.y;y++)
            for (int x=low.x;x<=high.x;x++)
            {
                if (!mineCells.TryGetValue(new Vector2Int(x,y),out var fields)) continue;
                foreach (var field in fields)
                    if (field.Armed && field.Threatens(foot,p.Team.Side) && !p.AcceptsRisk(field) &&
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

        internal bool AcceptsRisk(Skirmish.Minefield field) =>
            Team.RiskField==field.Id && Team.RiskOrder==LastOrder && HasTeamOrder &&
            Duty==Duty.Moving && patient==null;

        bool WaitingAtField(int tick)
        {
            if (Inside || pendingFoot || Team.Company is not Force force || force.MarkedFields.Count==0 ||
                !force.ApproachingMine(this)) return false;
            // Keep the patient's claim and the current route through a clearance stop.
            if (patient!=null) aidProgressAt=tick;
            Velocity=Vector2.zero;
            return true;
        }
    }

    public sealed partial class Skirmish
    {
        internal const float MineReach=18, MineRadius=4;
        internal static Vector2Int MineCell(Vector2 point) => Vector2Int.FloorToInt(point/Sector);
        internal const int MineFresh=10*Production.TicksPerSecond, MineMemory=60*Production.TicksPerSecond;

        internal sealed class Minefield
        {
            internal int Id, Side, Known, Finish, Serial, Burst;
            internal MineOrder Kind;
            internal Vector2 Point;
            internal Group Worker;
            internal bool Armed, Removed;
            internal readonly int[] Observed=new int[4];
            internal bool Uncertain(int side,int tick) => side!=Side && tick-Observed[MatchRules.IndexOf(side)]>=MineFresh;
            internal bool SeenBy(int side) => (Known&SideBit(side))!=0;
            internal bool Contains(Vector2 at) => DistanceSquared(at,Point)<=MineRadius*MineRadius;
            internal bool Approaching(Vector2 from,Vector2 to,float margin) =>
                DistanceSquared(from,Point)<=(MineRadius+margin)*(MineRadius+margin) &&
                Vector2.Dot(Point-from,to-from)>0 && DistanceToPath(from,to)<=MineRadius*MineRadius;
            float DistanceToPath(Vector2 from,Vector2 to) =>
                DistanceSquared(Point,Battlefield.NearestOnLine(Point,from,to));
            internal bool Threatens(bool foot,int side) => foot ?
                Kind==MineOrder.AP || Kind==MineOrder.Decoy && side!=Side : Kind==MineOrder.AT;
        }

        readonly List<Minefield> minefields=new();
        // Order previews ask about the crew, including when most fields are already armed.
        readonly HashSet<Group> mineCrews=new();
        internal IReadOnlyList<Minefield> Minefields => minefields;
        int nextField;

        internal static int MineCost(Faction faction,MineOrder order)
        {
            int cost=order switch
            {
                MineOrder.AP=>45, MineOrder.AT=>90, MineOrder.IED=>65,
                MineOrder.Alarm=>20, MineOrder.Decoy=>15, _=>0
            };
            return faction==Faction.FreeTowns ? cost*4/5 : cost;
        }

        Minefield KnownMine(int side,Vector2 at)
        {
            foreach (var field in Of(side).MarkedFields)
                if (field.Contains(at)) return field;
            return null;
        }

        internal int MineTicket(Group unit,MineOrder order,Vector2 at) =>
            unit==null ? 0 : MineTicket(unit,order,at,out _);

        int MineTicket(Group unit,MineOrder order,Vector2 at,out Minefield field)
        {
            bool targeted=order is MineOrder.Clear or MineOrder.Trigger;
            field=targeted ? KnownMine(unit.Side,at) : null;
            return targeted ? field?.Id ?? 0 : unit.Issued;
        }

        internal bool MineDanger(Group unit,Vector2 at) =>
            unit!=null && KnownMine(unit.Side,at) is { Kind:MineOrder.IED } field &&
            field.Side==unit.Side && Near(field.Point,unit.Side,BlastCharge.Grenade.PressureRadius);

        // Only an explicit destination inside a marked field overrides avoidance.
        internal bool DirectedMove(Group unit,Vector2 point,bool run=false,Vector2 heading=default)
        {
            if (!Move(unit,point,run,heading)) return false;
            var field=KnownMine(unit.Side,point);
            if (field!=null && field.Threatens(unit.Stats.Human,unit.Side))
            {
                var team=Team(unit);
                team.RiskOrder=unit.Issued;
                team.RiskField=field.Id;
            }
            return true;
        }

        internal bool WorkingMine(Group g) => g!=null && mineCrews.Contains(g);

        bool CanWorkField(Group g,Vector2 at)
        {
            if (!Orderable(g) || g.Pending || g.Boarding!=null) return false;
            var team=Team(g);
            var lead=team.Leader;
            return !team.Isolated && !team.Wiped && team.Garrison==null && team.Work==null &&
                lead.CanSetPosture && !lead.TravelPending &&
                DistanceSquared(lead.Position,at)<=MineReach*MineReach;
        }

        internal string MineOrderAt(Group unit,MineOrder order,Vector2 at,bool apply,int? ticket=null)
        {
            if ((uint)order>(uint)MineOrder.Trigger || unit?.Role is not (Role.Engineer or Role.Line) ||
                !Orderable(unit) || !Map.Size.Inside(at)) return "Select available infantry or engineers";
            int current=MineTicket(unit,order,at,out var field);
            if (ticket.HasValue && ticket!=current) return "Field order expired";
            var team=Team(unit);
            var force=team.Company;
            if (order is MineOrder.Clear or MineOrder.Trigger)
            {
                if (field==null || !field.Armed) return "Choose a marked field";
                if (field.Burst!=0) return "IED already triggered";
                at=field.Point;
                if (order==MineOrder.Trigger)
                {
                    if (field.Side!=unit.Side || field.Kind!=MineOrder.IED) return "Choose one of your IEDs";
                    if (team.Isolated || !team.Leader.Mobile || !Supported(team)) return "Command link required";
                    if (!apply) return null;
                    field.Burst=Ticks+2*Production.TicksPerSecond;
                    ReleaseCrew(field);
                    foreach (var army in sides)
                        if (field.SeenBy(army.Side) || Near(at,army.Side,12))
                            ReportMine(field,army.Side,"IED warning / Move clear");
                    return null;
                }
                if (field.Uncertain(unit.Side,Ticks)) return "Get a fresh sighting before clearing";
                if (field.Worker?.Side==unit.Side) return "Clearance already underway";
            }
            if (!CanWorkField(unit,at)) return "Stop an unpinned squad within 18 m";
            if (!Map.Routes.OpenSegment(team.Position,at,Travel.Foot)) return "Choose open ground in reach";
            if (unit.Busy || WorkingMine(unit)) return "Squad already at work";
            bool clear=order==MineOrder.Clear;
            int cost=MineCost(force.Faction,order);
            if (!clear)
            {
                if (ProtectedYard(force,at)) return YardNotice;
                if (!Map.Size.Inside(at,MineRadius) || !Map.Routes.Free(at,Travel.Foot)) return "Choose open ground";
                if (Near(at,unit.Side,MineRadius)) return "Keep the field clear of your units";
                foreach (var other in force.MarkedFields)
                    if (DistanceSquared(other.Point,at)<=4*MineRadius*MineRadius)
                        return "Too close to another marked field";
                if (OrderCheck.Cost(force,cost).Error is string error) return error;
            }
            if (!apply) return null;
            if (!clear)
            {
                force.Supplies-=cost;
                field=new Minefield { Id=++nextField, Side=unit.Side, Point=at, Kind=order, Known=SideBit(unit.Side) };
                minefields.Add(field);
                force.MarkField(field);
            }
            else if (field.Removed || field.Worker!=null) return "Cannot secure this field";
            field.Worker=unit;
            mineCrews.Add(unit);
            field.Serial=unit.Issued;
            int seconds=!clear ? 4 : unit.Role==Role.Engineer ? 3 : 10;
            field.Finish=Ticks+seconds*Production.TicksPerSecond;
            return null;
        }

        void ReportMine(Minefield field,int side,string message)
        {
            if (!field.SeenBy(side)) Of(side).MarkField(field);
            field.Known|=SideBit(side);
            field.Observed[MatchRules.IndexOf(side)]=Ticks;
            Desk(side).LogAt(Ticks,message,true,field.Point);
        }

        void ReleaseCrew(Minefield field)
        {
            if (field.Worker==null) return;
            mineCrews.Remove(field.Worker);
            field.Worker=null;
        }

        // Work is local. Moving away or losing the team cancels it without consuming supplies.
        bool FinishField(Minefield field)
        {
            var worker=field.Worker;
            bool stop=worker.Issued!=field.Serial || !CanWorkField(worker,field.Point);
            if (!stop && Ticks<field.Finish) return false;
            ReleaseCrew(field);
            if (stop || !Map.Routes.OpenSegment(Team(worker).Position,field.Point,Travel.Foot))
            {
                if (!field.Armed)
                {
                    var force=Of(field.Side);
                    force.Supplies+=MineCost(force.Faction,field.Kind);
                }
                Desk(worker.Side).LogAt(Ticks,"Field work interrupted",true,field.Point);
                return !field.Armed;
            }
            Desk(worker.Side).LogAt(Ticks,field.Armed ? "Field cleared" : "Field ready",position:field.Point);
            if (field.Armed)
            {
                if (worker.Side!=field.Side) Of(worker.Side).ForgetField(field);
                MarkPassage(worker.Side,field.Point,(field.Point-Team(worker).Position).normalized);
                return true;
            }
            field.Armed=true;
            return false;
        }

        void AdvanceMinefields()
        {
            for (int i=minefields.Count-1;i>=0;--i)
            {
                var field=minefields[i];
                if (field.Worker!=null && FinishField(field) || field.Armed && CheckField(field))
                {
                    // A contact can trigger the field before its clearance finishes.
                    ReleaseCrew(field);
                    field.Removed=true;
                    Of(field.Side).ForgetField(field);
                    minefields.RemoveAt(i);
                }
            }
            // Keep an opponent's last report even if someone else has since
            // cleared the field. Only a new look or the report clock retires it.
            foreach (var force in sides)
            {
                var marks=force.MarkedFields;
                if (marks.Count==0) continue;
                int observer=MatchRules.IndexOf(force.Side);
                for (int i=marks.Count-1;i>=0;i--)
                {
                    var field=marks[i];
                    if (field.Side==force.Side || field.Worker?.Side==force.Side) continue;
                    int age=Ticks-field.Observed[observer];
                    if (age<MineMemory && !(field.Removed &&
                        (field.Burst!=0 || (Ticks+field.Id)%5==0 && Surveyed(field.Point,force.Side)))) continue;
                    force.ForgetField(i);
                    field.Known&=~SideBit(force.Side);
                }
            }
        }

        bool Surveyed(Vector2 point,int side)
        {
            var (first,stop,width)=SectorRows(point,24);
            int mask=SideBit(side);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=(occupants[cell]&mask)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
                if (p.Team.Side==side && p.Mobile && !p.Inside && !p.Team.Isolated &&
                    CanSurvey(p,point,DistanceSquared(p.Position,point))) return true;
            return false;
        }

        bool CanSurvey(Person p,Vector2 at,float distance2) =>
            distance2<=24*24 && !p.Pinned && (p.Team.Role is Role.Engineer or Role.Scout ||
                p.Team.Role==Role.Line && p.Team.Stats!=Profile.Runner && distance2<=12*12 &&
                (!p.Walking || p.Stance!=Stance.Stand)) && new Look(p,Ticks,true).Sees(Map,at,.35f);

        bool CheckField(Minefield field)
        {
            var at=field.Point;
            if (field.Burst!=0 && Ticks>=field.Burst)
            {
                MineBurst(at,null);
                return true;
            }
            var (first,stop,width)=SectorRows(at,24);
            // AP and AT mines can also catch friendly units.
            int mask=field.Kind is MineOrder.AP or MineOrder.AT ? NeedsAid-1 : Opponents(field.Side);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=(occupants[cell]&mask)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
            {
                if (!p.Mobile || p.Inside || p.Team.Isolated) continue;
                var team=p.Team;
                float d=DistanceSquared(p.Position,at);
                if (d>24*24) continue;
                bool survey=(Ticks+p.Key)%5==0;
                if (!survey && d>MineRadius*MineRadius && (field.Burst==0 || d>12*12)) continue;
                bool known=field.SeenBy(team.Side);
                if (!known && field.Burst!=0 && d<=12*12)
                    ReportMine(field,team.Side,"IED warning / Move clear");
                else if (team.Side!=field.Side && survey &&
                    (!known || field.Observed[MatchRules.IndexOf(team.Side)]!=Ticks) && CanSurvey(p,at,d))
                {
                    if (!known) ReportMine(field,team.Side,"Hazard spotted / Marked on map");
                    else field.Observed[MatchRules.IndexOf(team.Side)]=Ticks;
                    known=true;
                }
                if (field.Kind==MineOrder.IED) continue;
                bool entering=d<=MineRadius*MineRadius && !field.Contains(p.Previous);
                if (field.Kind==MineOrder.Alarm)
                {
                    if (!entering || team.Side==field.Side) continue;
                    ReportMine(field,field.Side,"Alarm / Movement detected");
                    return true;
                }
                if (!field.Threatens(team.Stats.Human,team.Side)) continue;
                if (known && !p.AcceptsRisk(field))
                {
                    // Use the local bypass without turning a private report into a global obstacle.
                    if (p.Walking && d>MineRadius*MineRadius && survey &&
                        Battlefield.DistanceToLine(at,p.Position,p.RoadTarget)<=MineRadius)
                        p.PassVehicle(Map.Routes,at,p.Facing,Ticks,pedestrian:true);
                    continue;
                }
                if (!entering) continue;
                if (field.Kind!=MineOrder.Decoy) MineBurst(p.Position,p);
                return true;
            }
            // Freight belongs to sites, not to the person sectors.
            if (field.Kind==MineOrder.AT)
            foreach (var force in sides)
            {
                if (field.SeenBy(force.Side)) continue;
                foreach (var site in force.Sites)
                {
                    if (site.Lost || site.Run is not { Wrecked:false } run ||
                        !field.Contains(run.Position) || field.Contains(run.Previous)) continue;
                    MineBurst(run.Position,null,freight:true);
                    return true;
                }
            }
            return false;
        }

        void MineBurst(Vector2 at,Person contact,bool freight=false)
        {
            var vehicle=contact?.Team.Stats.Human==false ? contact : null;
            if (contact==null && !freight)
            {
                float closest=MineRadius*MineRadius;
                foreach (var candidate in vehicles)
                {
                    float d=DistanceSquared(candidate.Position,at);
                    if (!candidate.Mobile || candidate.Team.Isolated || d>closest ||
                        !Map.ClearView(at,.1f,candidate.Position,1.5f)) continue;
                    vehicle=candidate;
                    closest=d;
                }
            }
            var point=at.World(Map.CollisionFloor(at)+.1f);
            var burst=new Grenade(point,point,0,Ticks-Grenade.Fuse);
            AllGrenades.Add(burst);
            foreach (var (side,picture) in pictures)
                if (SeenBlast(point+Vector3.up,side)) picture.Grenades.Add(burst);
                else ++picture.UnseenBursts;
            DamageFreight(at);
            Explode(BlastCharge.Grenade,point,null,vehicle);
            if (vehicle==null) return;
            vehicle.Wound(false,Ticks,contact==null ? 3 : 5);
            if (contact!=null) vehicle.SlowedUntil=Ticks+8*Production.TicksPerSecond;
        }

        void MineState(ref LanHash h)
        {
            if (nextField==0) return;
            h.Add(nextField);
            foreach (var force in sides)
            {
                h.Add(force.MarkedFields.Count);
                foreach (var m in force.MarkedFields)
                {
                    h.Add(m.Id); h.Add(m.Observed[MatchRules.IndexOf(force.Side)]);
                    if (m.Removed) { h.Exact(m.Point); h.Add((int)m.Kind); }
                }
            }
            h.Add(minefields.Count);
            foreach (var m in minefields)
            {
                h.Add(m.Id); h.Add(m.Side); h.Add((int)m.Kind); h.Exact(m.Point); h.Add(m.Known);
                h.Add(m.Armed); h.Add(m.Burst); h.Add(m.Worker?.Side ?? 0); h.Add(m.Worker?.Id ?? -1);
                h.Add(m.Serial); h.Add(m.Finish);
            }
        }
    }
}
