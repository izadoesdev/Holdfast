using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // How a pilot who goes home by himself gets there: straight if his side knows of nobody who could hit him on the way,
        // round the danger or low behind what hides him if there is one, and otherwise not yet. A place the player sends him
        // to is flown straight, whatever the preview showed on the way.
        internal sealed partial class Aviation
        {
            [LanLocal("One search")] readonly List<(Vector3 at,bool covered)> flown=new();
            [LanLocal("One search")] readonly List<Vector2> corners=new();
            [LanLocal("One search")] Routes.SearchHeap wayHeap;
            // By square: 0 not asked yet, 1 free, 2 covered. And how high the pilot has to be there.
            [LanLocal("One search")] byte[] skies;
            [LanLocal("One search")] float[] roofs;

            // The computer's order to a pad is its own wish to get there as well.
            bool GoesHome(Person pilot) => pilot.Flight.Home ||
                battle.Rules.IsAI(pilot.Team.Side) && Landing.PadAt(pilot.Team.Company,pilot.Goal)!=null;

            // Once a second he reads what is reported against the rest of his way.
            void ChooseWay(Person pilot)
            {
                var flight=pilot.Flight;
                var team=pilot.Team;
                if (!GoesHome(pilot) || pilot.Position==pilot.Goal) { flight.ForgetWay(); return; }
                if (flight.WayTo!=pilot.Goal) flight.ForgetWay();
                else if ((Ticks+pilot.ScanTurn)%Production.TicksPerSecond!=0) return;
                flight.WayTo=pilot.Goal;
                var survey=battle.Surveyed(team.Side);
                // Low, if that hides him from somebody who could hit him higher up.
                if (!Safe(pilot,flight.Waits ? null : flight.Way,pilot.Goal,survey,flight.Way.Count>0,hide:false))
                    flight.LowUntil=Ticks+HideSeconds*Production.TicksPerSecond;
                if (Safe(pilot,flight.Waits ? null : flight.Way,pilot.Goal,survey,flight.Way.Count>0))
                {
                    if (flight.Waits) flight.Way.Clear();
                    GoOn(pilot);
                    return;
                }
                float span=team.Vehicle.Airframe.Length;
                bool found=FindWay(pilot,pilot.Goal,survey);
                // Another pad will do if he chose this one himself.
                if (!found && flight.Home && Landing.NearestPad(team.Company,pilot.Position,p=>p.Position!=pilot.Goal && Open(pilot,p.Position) &&
                    LandingError(team.Company,p.Position,span,team,p)==null && FindWay(pilot,p.Position,survey)) is Site other)
                {
                    found=FindWay(pilot,other.Position,survey);
                    if (found) flight.WayTo=team.Destination=pilot.Goal=pilot.destination=other.Position;
                }
                if (found)
                {
                    if (!flight.Waits && flight.Way.Count==0 && corners.Count>0) Say(pilot,"Flying home around enemy air defence",OrderReply.Update);
                    flight.Way.Clear();
                    flight.Way.AddRange(corners);
                    GoOn(pilot);
                    return;
                }
                if (flight.Waits && !Covered(pilot,flight.WaitAt,survey)) return;
                // He comes down where nobody reported can hit him, which costs no fuel.
                if (Around(pilot,pilot.Position,LocalReach*4,p=>LandingError(team.Company,p,span,team)==null && Open(pilot,p) &&
                    !Covered(pilot,p,survey) && Safe(pilot,null,p,survey,true)) is not Vector2 spot) { flight.Way.Clear(); GoOn(pilot); return; }
                if (!flight.Waits)
                {
                    if (team.PausedFor==OrderPause.Rearming) Wait(team,OrderPause.WayHome);
                    else Say(pilot,"Enemy air defence on my way home. I'm waiting here",OrderReply.HeldUp);
                }
                flight.Way.Clear();
                (flight.Waits,flight.WaitAt)=(true,spot);
            }

            void GoOn(Person pilot)
            {
                if (!pilot.Flight.Waits) return;
                pilot.Flight.Waits=false;
                var team=pilot.Team;
                if (team.PausedFor==OrderPause.WayHome) team.Accepted.Pause=OrderPause.Rearming;
                Say(pilot,"The way home is clear, flying back",OrderReply.Update);
            }

            bool Covered(Person pilot,Vector2 at,Battlefield.SurveyMask survey) =>
                InReach(battle.Desk(pilot.Team.Side).Units[pilot.Team.Id],at,Map.RotorClearance(at,pilot.Team.Vehicle.Airframe.Radius),survey,false);

            // Nobody reported can hit him there. Where he is under their fire already, only the way out of it may be.
            bool Safe(Person pilot,List<Vector2> way,Vector2 goal,Battlefield.SurveyMask survey,bool leaving,bool hide=true)
            {
                flown.Clear();
                bends.Clear();
                bends.Add(pilot.Position);
                if (way!=null) bends.AddRange(way);
                bends.Add(goal);
                Survey(battle.Desk(pilot.Team.Side).Units[pilot.Team.Id],pilot,bends,survey,flown,false,hide);
                int i=0;
                if (leaving) while (i<flown.Count && flown[i].covered) i++;
                if (i==flown.Count) return false;
                while (i<flown.Count && !flown[i].covered) i++;
                return i==flown.Count;
            }

            // The shortest way over squares two rotor radii wide, where a metre under fire counts as much as twenty others and
            // one beside it as two. He flies as high as the highest thing within his braking distance, so ask for that height.
            bool FindWay(Person pilot,Vector2 goal,Battlefield.SurveyMask survey)
            {
                var unit=battle.Desk(pilot.Team.Side).Units[pilot.Team.Id];
                var craft=pilot.Team.Vehicle.Airframe;
                float square=2*craft.Radius;
                int wide=Mathf.CeilToInt(Map.Size.Width/square), deep=Mathf.CeilToInt(Map.Size.Height/square), all=wide*deep;
                if (skies==null || skies.Length<all) (skies,roofs)=(new byte[all],new float[all]);
                System.Array.Clear(skies,0,all);
                System.Array.Clear(roofs,0,all);
                int ring=Mathf.CeilToInt(Laws.BrakeDistance(pilot.Team.Vehicle.Speed,0,Laws.FlightRamp(craft.PitchRate),Laws.NormalAcceleration)/square);
                Vector2 At(int cell) => Map.Size.Clamp(new Vector2(cell%wide+.5f,cell/wide+.5f)*square,craft.Length*.5f);
                int Cell(Vector2 p) => Mathf.Clamp((int)(p.y/square),0,deep-1)*wide+Mathf.Clamp((int)(p.x/square),0,wide-1);
                float Roof(int cell) => roofs[cell]!=0 ? roofs[cell] : roofs[cell]=Map.RotorClearance(At(cell),craft.Radius);
                bool Under(int cell)
                {
                    if (skies[cell]==0)
                    {
                        float level=Roof(cell);
                        for (int z=Mathf.Max(0,cell/wide-ring);z<=Mathf.Min(deep-1,cell/wide+ring);z++)
                        for (int x=Mathf.Max(0,cell%wide-ring);x<=Mathf.Min(wide-1,cell%wide+ring);x++) level=Mathf.Max(level,Roof(z*wide+x));
                        skies[cell]=(byte)(InReach(unit,At(cell),level,survey,false) ? 2 : 1);
                    }
                    return skies[cell]==2;
                }
                int Weight(int cell)
                {
                    if (Under(cell)) return 20;
                    for (int z=Mathf.Max(0,cell/wide-1);z<=Mathf.Min(deep-1,cell/wide+1);z++)
                    for (int x=Mathf.Max(0,cell%wide-1);x<=Mathf.Min(wide-1,cell%wide+1);x++) if (Under(z*wide+x)) return 2;
                    return 1;
                }

                corners.Clear();
                int start=Cell(pilot.Position), end=Cell(goal);
                if (Under(end)) return false;
                wayHeap??=new(all);
                wayHeap.Begin(all);
                // Tenths of a square.
                int Left(int cell) => Mathf.FloorToInt(10*Vector2.Distance(new Vector2(cell%wide,cell/wide),new Vector2(end%wide,end/wide)));
                wayHeap.Push(start,-1,0,((long)Left(start)<<32)|(uint)start);
                bool there=false;
                while (wayHeap.Open>0 && !there)
                {
                    var node=wayHeap.Pop(out _);
                    there=node.Cell==end;
                    if (there) break;
                    int cx=node.Cell%wide, cz=node.Cell/wide;
                    for (int z=Mathf.Max(0,cz-1);z<=Mathf.Min(deep-1,cz+1);z++)
                    for (int x=Mathf.Max(0,cx-1);x<=Mathf.Min(wide-1,cx+1);x++)
                    {
                        int next=z*wide+x;
                        if (next==node.Cell) continue;
                        bool known=wayHeap.TryGet(next,out var old);
                        if (known && old.Slot<0) continue;
                        int cost=node.Cost+(x!=cx && z!=cz ? 14 : 10)*Weight(next);
                        if (known && old.Cost<=cost) continue;
                        wayHeap.Push(next,node.Cell,cost,((long)(cost+Left(next))<<32)|(uint)next,known ? old.Slot : 0);
                    }
                }
                if (!there) return false;
                // Back from the pad to him. Leave out every corner he can pass straight, no nearer to the danger than the way itself.
                bends.Clear();
                for (int cell=wayHeap[end].Parent;cell>=0 && cell!=start;cell=wayHeap[cell].Parent) bends.Add(At(cell));
                bends.Reverse();
                bends.Add(goal);
                var from=pilot.Position;
                for (int i=0;i<bends.Count-1;i++)
                {
                    if (Free(from,bends[i+1])) continue;
                    from=bends[i];
                    corners.Add(from);
                }
                return Safe(pilot,corners,goal,survey,true);

                bool Free(Vector2 a,Vector2 b)
                {
                    int worst=Mathf.Max(Weight(Cell(a)),Weight(Cell(b)));
                    if (worst>2) return false;
                    int steps=Mathf.CeilToInt(Vector2.Distance(a,b)/craft.Radius);
                    for (int i=1;i<steps;i++) if (Weight(Cell(Vector2.Lerp(a,b,i/(float)steps)))>worst) return false;
                    return true;
                }
            }
        }
    }
}
