using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        internal const int CutWireCost=5, ClearSteelCost=15, ClearRubbleCost=25;
        internal const float EngineerReach=ExcavatorReach;
        static readonly string beyondWorkReach=$"Move within {EngineerReach} m of the work";

        internal sealed class FieldWork
        {
            internal Group Unit, Vehicle;
            internal int Order, VehicleOrder, Price, Elapsed, Duration, Damage;
            internal Vector2 At;
            internal Structure Rubble;
            internal (Works type,Vector2 a,Vector2 b,int side) Fence;
            internal bool Barrier => Fence.type is Works.Wire or Works.TankTraps;
            internal float Progress;
        }

        internal readonly List<FieldWork> Engineering=new();
        internal readonly List<(int side,Vector2 at,Vector2 along,Travel mode,int until)> Passages=new();
        int passageRevision;

        internal bool WorkingEngineer(Group g)
        {
            if (g==null) return false;
            foreach (var work in Engineering)
                if (work.Unit==g || work.Vehicle==g) return true;
            return false;
        }

        bool FieldRepair(Section vehicle)
        {
            foreach (var work in Engineering)
                if (work.Vehicle!=null && work.Elapsed>0 && Team(work.Vehicle)==vehicle) return true;
            return false;
        }

        string EngineerError(Group unit,Vector2 at,bool clearance=false)
        {
            if (!Orderable(unit) || unit.Role is not (Role.Engineer or Role.Mole) && !(clearance && unit.Role==Role.Line))
                return clearance ? "Select engineers, riflemen or an excavator" : "Select engineers or an excavator";
            if (!Map.Size.Inside(at)) return "Choose a point on the field";
            if (WorkingEngineer(unit)) return "Already on a field job";
            var crew=Team(unit);
            if (crew.AwaitingOrder(unit) || crew.Garrison!=null || unit.Boarding!=null || crew.Supply!=null ||
                crew.Work!=null || crew.InboundOrder || crew.Wiped || crew.Isolated || !crew.Leader.Mobile ||
                crew.Leader.InCare || crew.Leader.Inside || !Parked(crew)) return "Stop in the open and finish other orders";
            return EngineeringContact(crew.Leader) ? "Move the crew out of combat" : null;
        }

        bool EngineeringContact(Person p) =>
            p.Pinned || p.UnderFire(Ticks) || Ticks<p.FireUntil || Ticks<p.ThrowUntil || Ticks<p.DiveUntil;

        bool FieldRepairReady(Section vehicle) => RepairReady(vehicle) && !vehicle.Leader.TurningHull;

        string WorkReach(Section crew,Vector2 at,Structure building=null)
        {
            var from=crew.Position;
            if (building!=null)
            {
                var local=building.ToLocal(from);
                at=building.ToWorld(Vector2.Max(-building.Half,Vector2.Min(building.Half,local)));
            }
            if (DistanceSquared(from,at)>EngineerReach*EngineerReach) return beyondWorkReach;
            float eye=Map.SightBase(from,null)+crew.Stats.Eye, end=Map.SightBase(at,building)+1.7f;
            return Map.ClearViewAt(from,eye,at,end,into:building) && Map.ClearSmoke(from.World(eye),at.World(end)) ?
                null : "No clear view of the work";
        }

        internal string ReinforceOrder(Group unit,Vector2 at,bool apply)
        {
            if (EngineerError(unit,at) is string error) return error;
            var b=Map.StructureAt(at);
            if (b==null || b.Collapsed) return "Choose a standing building";
            if (WorkReach(Team(unit),at,b) is string reach) return reach;
            return apply ? Fortify(b,unit,side:unit.Side) : FortifyError(Of(unit.Side),b,unit.Role==Role.Engineer);
        }

        internal string RepairOrder(Group unit,Vector2 at,bool apply)
        {
            if (EngineerError(unit,at) is string error) return error;
            Group target=null;
            float best=Production.VehicleRadius*Production.VehicleRadius;
            foreach (var g in Desk(unit.Side).Units)
            {
                if (g==unit || g.Stats.Human) continue;
                float d=DistanceSquared(g.Position,at);
                if (d>best || !Orderable(g)) continue;
                target=g;
                best=d;
            }
            if (target==null) return "Choose another friendly vehicle";
            var vehicle=Team(target);
            if (vehicle.Leader.Injuries<=0) return "Hull undamaged";
            if (WorkingEngineer(target) || vehicle.AwaitingOrder(target) || vehicle.InboundOrder ||
                !FieldRepairReady(vehicle)) return "Park out of combat for four seconds after damage";
            if (WorkReach(Team(unit),vehicle.Position) is string reach) return reach;
            int price=vehicle.Stats.RepairCost;
            if (OrderCheck.Cost(Of(unit.Side),price).Error is string shortage) return shortage;
            if (apply) BeginEngineering(new FieldWork { Unit=unit,Vehicle=target,VehicleOrder=target.Issued,
                At=vehicle.Position,Price=price,Damage=vehicle.Leader.Injuries },$"Repair {target.Call} / {price} per point");
            return null;
        }

        internal string ClearWorksOrder(Group unit,Vector2 at,bool apply)
        {
            if (EngineerError(unit,at,true) is string error) return error;
            (Works type,Vector2 a,Vector2 b,int side) fence=default;
            var nearest=at;
            float best=2.5f*2.5f;
            foreach (var line in Map.Defences)
            {
                if (line.type is not (Works.Wire or Works.TankTraps)) continue;
                var point=Battlefield.NearestOnLine(at,line.a,line.b);
                float d=DistanceSquared(at,point);
                if (d>=best) continue;
                best=d;
                nearest=point;
                fence=line;
            }
            bool barrier=fence.type is Works.Wire or Works.TankTraps;
            var rubble=barrier ? null : Map.StructureAt(at,1);
            if (barrier) at=nearest;
            else if (rubble is { Rubble:true, Cleared:false }) at=rubble.Center;
            else
            {
                rubble=null;
                if (!ClearRoadblock(unit,at,false)) return "Choose wire, tank traps, a roadblock or collapsed building";
            }
            if (WorkReach(Team(unit),at,rubble) is string reach) return reach;
            var force=Of(unit.Side);
            bool wire=fence.type==Works.Wire;
            int price=wire ? CutWireCost : rubble!=null ? ClearRubbleCost : ClearSteelCost;
            if (OrderCheck.Cost(force,price).Error is string shortage) return shortage;
            if (!apply) return null;
            int ticks=(wire ? 4 : rubble!=null ? 12 : 8)*Production.TicksPerSecond;
            if (unit.Role==Role.Line) ticks*=2;
            if (force.Faction==Faction.Union) ticks=ticks*4/5;
            string name=wire ? "Cut wire" : rubble!=null ? "Clear rubble" : barrier ? "Clear tank traps" : "Clear roadblock";
            BeginEngineering(new FieldWork { Unit=unit,At=at,Fence=fence,Rubble=rubble,Price=price,Duration=ticks },
                $"{name} / {price} supplies");
            return null;
        }

        void BeginEngineering(FieldWork work,string label)
        {
            var crew=Team(work.Unit);
            Transmit(crew,Intent.Hold,crew.Position,label);
            work.Order=work.Unit.Issued;
            Engineering.Add(work);
        }

        internal void MarkPassage(int side,Vector2 at,Vector2 along,Travel mode=Travel.Foot)
        {
            var axis=along==Vector2.zero ? Vector2.up : along.normalized;
            if (Map.Routes.OpenSegment(at-axis*3,at+axis*3,mode))
                Passages.Add((side,at,axis,mode,Ticks+60*Production.TicksPerSecond));
        }

        string FinishClearance(FieldWork work,Section crew)
        {
            var along=work.At-crew.Position;
            Travel mode=Travel.Wheel;
            if (work.Barrier)
            {
                int index=Map.Defences.IndexOf(work.Fence);
                if (index<0) return "Obstacle already cleared";
                Map.ClearDefence(index,work.At);
                along=Vector2.Perpendicular(work.Fence.b-work.Fence.a);
                if (work.Fence.type==Works.Wire) mode=Travel.Foot;
            }
            else if (work.Rubble!=null)
            {
                if (work.Rubble.Cleared) return "Rubble already cleared";
                Map.ClearRubble(work.Rubble);
            }
            else if (!ClearRoadblock(work.Unit,work.At,true)) return "Roadblock no longer in sight";
            Of(crew.Side).Supplies-=work.Price;
            int before=Passages.Count;
            MarkPassage(crew.Side,work.At,along,mode);
            return Passages.Count>before ? "Passage marked" : "Obstacle removed / route still blocked";
        }

        internal void StepEngineering()
        {
            // Each lane was open when appended. Only a route change can close it before expiry.
            int expired=0;
            while (expired<Passages.Count && Ticks>=Passages[expired].until) ++expired;
            if (expired>0) Passages.RemoveRange(0,expired);
            if (Passages.Count>0 && passageRevision!=Map.Routes.Revision)
            {
                passageRevision=Map.Routes.Revision;
                for (int i=Passages.Count-1;i>=0;--i)
                {
                    var lane=Passages[i];
                    if (!Map.Routes.OpenSegment(lane.at-lane.along*3,lane.at+lane.along*3,lane.mode))
                        Passages.RemoveAt(i);
                }
            }
            for (int i=Engineering.Count-1;i>=0;--i)
            {
                var work=Engineering[i];
                var crew=Team(work.Unit);
                var lead=crew.Leader;
                var vehicle=work.Vehicle==null ? null : Team(work.Vehicle);
                string result=null;
                if (work.Unit.Issued!=work.Order || !Orderable(work.Unit) || crew.Wiped || crew.Isolated || !lead.Mobile)
                    result="Field work cancelled";
                else if (crew.AwaitingOrder(work.Unit)) continue;
                else if (crew.LastOrder!=work.Order || !lead.HasTeamOrder || crew.Work!=null || !Parked(crew) || lead.InCare || lead.Inside ||
                    lead.Duty is not (Duty.Waiting or Duty.Working) ||
                    EngineeringContact(lead)) result="Field work interrupted";
                else if (vehicle!=null && vehicle.Leader.Injuries==0) result="Hull repaired";
                else if (vehicle!=null && (work.Vehicle.Issued!=work.VehicleOrder || !FieldRepairReady(vehicle)))
                    result="Vehicle unavailable for repair";
                else result=OrderCheck.Cost(Of(crew.Side),work.Price).Error ??
                    WorkReach(crew,vehicle?.Position ?? work.At,work.Rubble);

                if (result==null)
                {
                    if (++work.Elapsed==1) crew.NextReport=Ticks+1;
                    lead.Duty=Duty.Working;
                    if (crew.Stats.Human) lead.TurnOnFoot(work.At-lead.Position);
                    if (vehicle!=null)
                    {
                        var hull=vehicle.Leader;
                        work.Progress=1-(hull.Injuries-hull.Aid)/work.Damage;
                        continue;
                    }
                    work.Progress=(float)work.Elapsed/work.Duration;
                    if (work.Elapsed<work.Duration) continue;
                    result=FinishClearance(work,crew);
                }
                Engineering.RemoveAt(i);
                if (crew.LastOrder==work.Order && crew.Work==null)
                {
                    foreach (var p in crew.People)
                        if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                    crew.Accepted=default;
                    crew.Respond(result);
                    crew.NextReport=Ticks+1;
                }
                Desk(crew.Side).LogAt(Ticks,$"{crew.Call} / {result}",position:work.At);
            }
        }

        internal void HashEngineering(ref LanHash h)
        {
            h.Add(Engineering.Count);
            foreach (var work in Engineering)
            {
                h.Add(work.Unit.Side); h.Add(work.Unit.Id); h.Add(work.Order); h.Add(work.Vehicle?.Id ?? -1);
                h.Add(work.VehicleOrder); h.Add(work.Damage); h.Add(work.Price); h.Add(work.Elapsed); h.Add(work.Duration);
                h.Exact(work.At); h.Add(work.Rubble?.Id ?? -1); h.Add((int)work.Fence.type); h.Add(work.Fence.side);
                h.Exact(work.Fence.a); h.Exact(work.Fence.b);
            }
            foreach (var building in Map.Structures) h.Add(building.Cleared);
            h.Add(Passages.Count);
            foreach (var lane in Passages)
            {
                h.Add(lane.side); h.Exact(lane.at); h.Exact(lane.along); h.Add((int)lane.mode); h.Add(lane.until);
            }
        }
    }
}
