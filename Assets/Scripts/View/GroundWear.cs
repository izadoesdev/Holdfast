using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // A survey of the original streets. One flood from the roads serves every doorstep.
        // Never ask the live route planner about a building the player hasn't seen.
        internal sealed class GroundWear
        {
            readonly FieldSize size;
            readonly byte[] way;
            readonly int[] step;
            const byte Road=1;
            // Brush includes a broken margin outside the worn strip.
            internal const float FootPath=1.2f;
            internal readonly List<(Vector2 a,Vector2 b,float radius,Vector3 weight)> Marks=new();

            internal GroundWear(FieldSize size)
            {
                this.size=size;
                way=new byte[size.Width*size.Height];
                step=new[]{0,0,-1,1,-size.Width,size.Width};
            }

            int Cell(Vector2 p) => (int)p.x+(int)p.y*size.Width;
            Vector2 Center(int cell) => new(cell%size.Width+.5f,cell/size.Width+.5f);

            internal IEnumerable<object> Survey(Battlefield map)
            {
                int width=size.Width, end=0;
                var queue=System.Buffers.ArrayPool<int>.Shared.Rent(way.Length);
                try
                {
                    for (int i=0;i<way.Length;i++)
                    {
                        if ((i&8191)==0) yield return null;
                        var p=Center(i);
                        if (!map.Routes.FreeInside(p,Travel.Foot)) way[i]=byte.MaxValue;
                        else if (map.OnRoad(p))
                        {
                            way[i]=Road;
                            queue[end++]=i;
                        }
                    }
                    for (int i=0;i<end;i++)
                    {
                        if ((i&8191)==0) yield return null;
                        int from=queue[i], x=from%width;
                        for (byte d=2;d<step.Length;d++)
                        {
                            int at=from-step[d];
                            if ((uint)at>=way.Length || way[at]!=0 || d==2 && x==width-1 || d==3 && x==0) continue;
                            var p=Center(at);
                            if ((map.Routes.ByWall(p) || map.Routes.ByWall(Center(from))) &&
                                !map.Routes.OpenSegment(p,Center(from),Travel.Foot)) continue;
                            way[at]=d;
                            queue[end++]=at;
                        }
                    }
                }
                finally { System.Buffers.ArrayPool<int>.Shared.Return(queue); }

                foreach (var b in map.Structures)
                {
                    if (b.BuiltBy==0) Door(b,map.Routes);
                    yield return null;
                }
                foreach (var wall in map.Layout.yards)
                {
                    if (wall.Gate.leg<0) continue;
                    Gate(wall,map.Routes);
                    yield return null;
                }
                foreach (var (model,at,_,_) in map.FixedWorks)
                    ToRoad(at,model=="Stores",map.Routes,Architecture.Cover(model).High.magnitude);
                foreach (var p in map.Layout.props)
                {
                    // Dust and loose aggregate collect at the foot of standing stock and walls.
                    if (p.variety is "CourtWall" or "YardWall" && Architecture.Cover(p)?.WallPath is { } path)
                    {
                        for (int j=1;j<path.Length;j++)
                            Press(Battlefield.OnWall(p,path[j-1]),Battlefield.OnWall(p,path[j]),2*FootPath,.2f);
                        continue;
                    }
                    if (p.variety is "YardBricks" or "YardPallet" or "YardDrums" or "YardStack" or "YardTyres"
                        or "Rubbish0" or "Rubbish1" or "Rubbish2" or "KilnStack")
                        Press(p.Point,p.Point,Mathf.Max(p.radius,p.size)+FootPath,.16f);
                    bool parked=p.variety is "Saloon" or "PanelVan";
                    bool vehicle=parked || p.variety=="Granary";
                    if (!vehicle && p.model!="Cistern" && p.variety is not ("BusShelter" or "RugStall" or "ProduceStall" or "SpiceStall" or "ClothStall")) continue;
                    if (parked)
                    {
                        var axis=Footprint.ToWorld(Vector2.up*p.radius,Vector2.zero,p.yaw);
                        Lane(p.Point-axis,p.Point+axis,true);
                    }
                    Press(p.Point,p.Point,p.radius+Blueprint.Gap,.24f);
                    ToRoad(p.Point,vehicle,map.Routes,p.radius+Blueprint.Gap);
                }
            }

            internal void Door(Structure b,Routes survey=null)
            {
                if (!size.Inside(b.Door) || b.Door==default) return;
                bool wheels=b.DoorHalfWidth>=1;
                if (!ToRoad(b.Door,wheels || b.Model=="MachineShop",survey,b.DoorHalfWidth+YardSurvey.Way)) return;
                Lane(b.Doorway,b.Door,wheels);
                if (!wheels)
                {
                    var fan=Vector2.Lerp(b.Doorway,b.Door,.4f);
                    Marks.Add((b.Doorway,fan,FootPath+b.DoorHalfWidth,Vector3.forward));
                }
            }

            internal bool Gate(YardSurvey wall,Routes survey)
            {
                var (a,b)=wall.Leg(wall.Gate.leg);
                var along=(b-a).normalized;
                var center=a+along*wall.Gate.along;
                // A post or the house opposite can pinch one side of the opening.
                return ToRoad(center,false,survey) || ToRoad(center+along*(YardSurvey.Way*.5f),false,survey) ||
                    ToRoad(center-along*(YardSurvey.Way*.5f),false,survey);
            }

            internal Vector2 Entrance(Site site)
            {
                var plan=site.SupplyPlan;
                var door=Footprint.ToWorld(Vector2.down*plan.Edge(0),site.SupplyPoint,site.Yaw);
                var step=Vector2.MoveTowards(door,site.SupplyPoint,-Blueprint.Gap);
                Press(site.SupplyPoint,door,plan.Width*.8f,.24f);
                Lane(door,step,false);
                if (site.MainYard) Press(site.Position,site.Position,2*plan.Radius,.24f);
                else ToRoad(step,site.HasTruck,null,plan.Edge(1));
                return step;
            }

            internal void Delivery(DeliverySchedule schedule,Vector2 entrance)
            {
                var (gate,bay)=schedule.FreightLane;
                Lane(gate,bay,true);
                Press(bay,bay,7,.31f);
                Press(bay,entrance,6,.25f);
                Lane(bay,entrance,false);
                ToRoad(bay,true);
            }

            // The service loop follows the free apron round the HQ. Each store joins
            // it once rather than drawing another parallel road through the district.
            internal void Camp(Site home,Vector2 entrance,Vector2 at,float radius,bool truck)
            {
                var to=at-home.Position;
                float apron=home.Plan.Radius+Blueprint.Gap;
                var join=home.Position+Vector2.ClampMagnitude(to,apron);
                Press(at,join,radius+3*Blueprint.Gap,.18f);
                Lane(at,join,truck);
                var front=(entrance-home.Position).normalized;
                float angle=Vector2.SignedAngle(front,to)*Mathf.Deg2Rad;
                int turns=Mathf.CeilToInt(Mathf.Abs(angle)*apron/(2*Blueprint.Gap));
                var previous=entrance;
                for (int i=0;i<turns;i++)
                {
                    float t=i*angle/turns;
                    var p=home.Position+apron*(front*Mathf.Cos(t)+Vector2.Perpendicular(front)*Mathf.Sin(t));
                    Lane(previous,p,truck);
                    previous=p;
                }
                Lane(previous,join,truck);
            }

            // The three spare channels carry packed earth, wheel grooves and exposed sand.
            void Press(Vector2 a,Vector2 b,float radius,float weight) => Marks.Add((a,b,radius,Vector3.right*weight));

            // The brush lays both tyres in one pass, so the two sides turn together.
            static readonly Vector3 Tyres=new(.08f,1,0);
            internal void Lane(Vector2 a,Vector2 b,bool wheels)
            {
                if (a!=b) Marks.Add(wheels ? (a,b,2.8f,Tyres) : (a,b,FootPath,Vector3.forward));
            }

            bool Linked(int cell) => way[cell]!=0 && way[cell]!=byte.MaxValue;

            // From a gate post, kerb or the inside of a plot, find the nearest open footing.
            internal bool ToRoad(Vector2 start,bool wheels,Routes survey=null,float reach=YardSurvey.Way)
            {
                if (!size.Inside(start)) return false;
                int cell=Cell(start);
                var a=start;
                if (!Linked(cell) || survey!=null && !survey.OpenSegment(start,Center(cell),Travel.Foot))
                {
                    bool free=survey!=null && survey.Free(start,Travel.Foot);
                    float best=float.PositiveInfinity;
                    int r=Mathf.CeilToInt(reach);
                    for (int y=-r;y<=r;y++)
                    for (int x=-r;x<=r;x++)
                    {
                        var p=Center(Cell(start))+new Vector2(x,y);
                        float distance=(p-start).sqrMagnitude;
                        if (distance>reach*reach || distance>=best || !size.Inside(p) || !Linked(Cell(p))) continue;
                        if (free && !survey.OpenSegment(start,p,Travel.Foot)) continue;
                        best=distance;
                        cell=Cell(p);
                    }
                    if (float.IsInfinity(best)) return false;
                    a=Center(cell);
                    Lane(start,a,wheels);
                }
                // Straighten a staircase of grid steps only where boots fit.
                // After the opening survey keep the known turns, never query hidden changes.
                while (way[cell]!=Road)
                {
                    int next=cell+step[way[cell]];
                    while (way[next]==way[cell]) next+=step[way[cell]];
                    if (survey==null || !survey.OpenSegment(a,Center(next),Travel.Foot))
                    {
                        if (a!=Center(cell)) Lane(a,Center(cell),wheels);
                        a=Center(cell);
                    }
                    cell=next;
                }
                Lane(a,Center(cell),wheels);
                if (wheels) Press(start,start,4.8f,.26f);
                return true;
            }
        }
    }
}
