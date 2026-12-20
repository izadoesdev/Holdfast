using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum EquipmentKind { Roadblock, Observation, Camouflage }

    internal sealed class FieldEquipment
    {
        internal const float Reach=4;
        internal EquipmentKind Kind;
        internal Vector2 At, Front;
        internal int Side, Start, Finish, Price;
        internal Group Builder;
        internal Person Observer;
        internal bool Ready => Builder==null;
        internal Vector2 Half => Vector2.Perpendicular(Front)*Reach;
        internal Vector2 Nearest(Vector2 point)
        {
            if (Kind!=EquipmentKind.Roadblock) return At;
            var half=Half;
            return Battlefield.NearestOnLine(point,At-half,At+half);
        }
        internal float Progress(int tick) => Ready ? 1 : (tick-Start)/(float)(Finish-Start);
    }

    public sealed partial class Skirmish
    {
        internal readonly List<FieldEquipment> Equipment=new();
        readonly List<FieldEquipment> deployedNets=new();

        internal static int RoadblockCost(Faction f) => f==Faction.FreeTowns ? 45 : 55;
        internal static int ObservationCost(Faction f) => f is Faction.FreeTowns or Faction.China ? 65 : 75;
        internal static int CamouflageCost(Faction f) => f==Faction.FreeTowns ? 30 : 35;

        internal string RoadblockOrder(Group unit,Vector2 at,bool apply) =>
            DeployEquipment(unit,at,EquipmentKind.Roadblock,apply);
        internal string ObservationOrder(Group unit,Vector2 at,bool apply) =>
            DeployEquipment(unit,at,EquipmentKind.Observation,apply);
        internal string CamouflageOrder(Group unit,Vector2 at,bool apply) =>
            DeployEquipment(unit,at,EquipmentKind.Camouflage,apply);

        internal bool WorkingEquipment(Group g)
        {
            if (g==null) return false;
            foreach (var item in Equipment)
                if (item.Builder==g) return true;
            return false;
        }

        bool EquipmentCrew(Group unit,Vector2 at)
        {
            if (!FreeForFieldWork(unit)) return false;
            var team=Team(unit);
            var leader=team.Leader;
            return !team.Isolated && team.Work==null && team.Garrison==null && leader.Mobile &&
                leader.Health==Condition.Fit && !leader.TravelPending && leader.Building==null && !leader.InCare &&
                !leader.UnderFire(Ticks) && DistanceSquared(leader.Position,at)<=8*8 &&
                Map.Routes.OpenSegment(leader.Position,at,Travel.Foot);
        }

        string DeployEquipment(Group unit,Vector2 at,EquipmentKind kind,bool apply)
        {
            if (unit?.Role is not (Role.Engineer or Role.Line)) return "Choose engineers or infantry";
            if (!Map.Size.Inside(at,6)) return "Too close to the edge";
            if (WorkingEquipment(unit)) return "Already deploying equipment";
            if (!EquipmentCrew(unit,at)) return "Stop on clear ground within 8 m, out of fire";
            var team=Team(unit);
            var force=team.Company;
            if (ProtectedYard(force,at)) return YardNotice;
            if (NearestThreat(force,at,DefenceStandoff,out _,nearest:false)) return NearEnemy;
            int price=kind switch
            {
                EquipmentKind.Roadblock=>RoadblockCost(force.Faction),
                EquipmentKind.Observation=>ObservationCost(force.Faction),
                _=>CamouflageCost(force.Faction)
            };
            if (OrderCheck.Cost(force,price).Error is string error) return error;
            foreach (var item in Equipment)
                if (DistanceSquared(at,item.At)<8*8 && EquipmentVisible(item,unit.Side))
                    return "Leave 8 m between defences";
            var front=(at==team.Position ? team.Leader.Facing : at-team.Position).normalized;
            if (front==Vector2.zero) front=Vector2.up;
            if (kind==EquipmentKind.Roadblock && Map.OnRoad(at))
            {
                // Across the lane even when the crew approaches from the verge.
                var bearing=front;
                float best=-1;
                for (int i=0;i<8;i++)
                {
                    float angle=i*Mathf.PI/8;
                    var axis=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    if (!Map.OnRoad(at+axis*7) || !Map.OnRoad(at-axis*7)) continue;
                    float match=Mathf.Abs(Vector2.Dot(axis,bearing));
                    if (match>best) { best=match; front=axis; }
                }
            }
            if (!EquipmentFits(kind,at,front)) return "Needs open, level ground";
            if (!apply) return null;
            force.Supplies-=price;
            Equipment.Add(new FieldEquipment {
                Kind=kind, At=at, Front=front, Builder=unit, Side=unit.Side, Price=price,
                Start=Ticks, Finish=Ticks+(unit.Role==Role.Engineer ? 4 : 8)*Production.TicksPerSecond
            });
            return null;
        }

        bool EquipmentFits(EquipmentKind kind,Vector2 at,Vector2 front)
        {
            var across=Vector2.Perpendicular(front)*(kind==EquipmentKind.Observation ? 1 : FieldEquipment.Reach);
            var depth=kind==EquipmentKind.Camouflage ? front*FieldEquipment.Reach : Vector2.zero;
            float height=Map.Elevation(at);
            bool Clear(Vector2 point) => Map.Routes.OpenSegment(at,point,Travel.Foot) &&
                Mathf.Abs(Map.Elevation(point)-height)<.85f && !DeliveryLane(point,1.6f);
            return Clear(at) && Clear(at+across+depth) && Clear(at-across-depth) &&
                (depth==Vector2.zero || Clear(at+across-depth) && Clear(at-across+depth));
        }

        internal bool EquipmentVisible(FieldEquipment item,int side) => item.Side==side ||
            item.Ready && SeenBlast(item.At.World(Map.Elevation(item.At)+1),side);

        void StepEquipment()
        {
            if (Equipment.Count==deployedNets.Count) return;
            for (int i=Equipment.Count-1;i>=0;i--)
            {
                var item=Equipment[i];
                if (!item.Ready)
                {
                    bool complete=Ticks>=item.Finish;
                    if (!EquipmentCrew(item.Builder,item.At) || complete && !CanFinishEquipment(item))
                    {
                        RemoveEquipment(i);
                        continue;
                    }
                    if (!complete) continue;
                    item.Builder=null;
                    if (item.Kind==EquipmentKind.Roadblock) BlockWheels(item,false);
                    else if (item.Kind==EquipmentKind.Camouflage) deployedNets.Add(item);
                }
                if (item.Kind==EquipmentKind.Observation) StaffLookout(item);
            }
        }

        bool CanFinishEquipment(FieldEquipment item)
        {
            if (!EquipmentFits(item.Kind,item.At,item.Front)) return false;
            // A vehicle can enter during assembly. Never probe an unseen hull in a placement preview.
            return item.Kind!=EquipmentKind.Roadblock || !HullBlocked(Role.Hauler,
                item.At-item.Half,item.At+item.Half,item.Front,radius:1.6f);
        }

        void StaffLookout(FieldEquipment item)
        {
            if (item.Observer!=null) item.Observer.FieldObserver=false;
            item.Observer=null;
            float best=FieldEquipment.Reach*FieldEquipment.Reach;
            int mask=SideBit(item.Side);
            var (first,stop,width)=SectorRows(item.At,FieldEquipment.Reach);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=(occupants[cell]&mask)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
            {
                float gap=DistanceSquared(item.At,p.Position);
                if (gap>=best) continue;
                if (p.Team.Side!=item.Side || !p.Team.Stats.Human || p.Team.Stats==Profile.Runner ||
                    !p.Mobile || p.Health!=Condition.Fit || p.TravelPending || p.Inside || p.InCare ||
                    p.Ducked || p.UnderFire(Ticks) || p.Duty is not (Duty.Waiting or Duty.Resting)) continue;
                if (!Map.Routes.OpenSegment(p.Position,item.At,Travel.Foot)) continue;
                item.Observer=p;
                best=gap;
            }
            if (item.Observer!=null) item.Observer.FieldObserver=true;
        }

        bool UnderNet(Person p)
        {
            if (p.Inside) return false;
            foreach (var item in deployedNets)
                if (item.Side==p.Team.Side &&
                    DistanceSquared(p.Position,item.At)<=FieldEquipment.Reach*FieldEquipment.Reach) return true;
            return false;
        }

        void BlockWheels(FieldEquipment item,bool remove)
        {
            // The reference-counted layer preserves trees and overlapping obstacles on clearance.
            var half=item.Half;
            for (int i=-8;i<=8;i++)
                Map.Routes.Scenery(item.At+half*(i/8f),1.6f,Travel.Wheel,remove);
        }

        internal bool ClearRoadblock(Group unit,Vector2 at,bool apply)
        {
            if (!Map.Size.Inside(at) || !Orderable(unit)) return false;
            for (int i=0;i<Equipment.Count;i++)
            {
                var item=Equipment[i];
                if (item.Kind!=EquipmentKind.Roadblock || !item.Ready ||
                    DistanceSquared(at,item.Nearest(at))>2.5f*2.5f || !EquipmentVisible(item,unit.Side)) continue;
                if (apply) RemoveEquipment(i);
                return true;
            }
            return false;
        }

        internal void BlastEquipment(BlastCharge charge,Vector3 impact)
        {
            var at=impact.Ground();
            float reach=charge.Core*charge.Core;
            for (int i=Equipment.Count-1;i>=0;i--)
            {
                var target=Equipment[i].Nearest(at);
                if (DistanceSquared(at,target)>reach) continue;
                float ground=Map.Elevation(target);
                if ((impact-target.World(ground+.6f)).sqrMagnitude>reach) continue;
                if (Map.ClearViewAt(at,impact.y+.2f,target,ground+.6f)) RemoveEquipment(i);
            }
        }

        void RemoveEquipment(int index)
        {
            var item=Equipment[index];
            if (!item.Ready)
            {
                Of(item.Side).Supplies+=item.Price;
                Desk(item.Side).LogAt(Ticks,"Deployment interrupted / Supplies returned",position:item.At);
            }
            else if (item.Kind==EquipmentKind.Roadblock) BlockWheels(item,true);
            else if (item.Kind==EquipmentKind.Camouflage) deployedNets.Remove(item);
            if (item.Observer!=null) item.Observer.FieldObserver=false;
            Equipment.RemoveAt(index);
        }

        void HashEquipment(ref LanHash h)
        {
            if (Equipment.Count==0) return;
            h.Add(Equipment.Count);
            foreach (var item in Equipment)
            {
                h.Add((int)item.Kind); h.Add(item.Side); h.Exact(item.At); h.Add(item.Front);
                h.Add(item.Observer?.Key ?? -1); h.Add(item.Builder?.Id ?? -1);
                if (!item.Ready) { h.Add(item.Start); h.Add(item.Finish); h.Add(item.Price); }
            }
        }
    }
}
