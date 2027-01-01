using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What becomes of the orders a commander gives: the same calls a player's orders go through.
    public sealed partial class Skirmish
    {
        // Try either side of the original line, stopping on the first fit or shortage.
        internal OrderCheck LayLine(Force force,Direction line)
        {
            var path=line.Path;
            // Its staff waits with the plan until the stores are there. What it has booked it takes for done.
            var result=OrderCheck.Cost(force,Price(line.Type,Assignment.PathLength(path)));
            if (result.Shortage) return result;
            result=Commission(force,line.Type,line.Point,path,0,shape:TrenchShape.Zigzag);
            if (result.Success) return result;
            var across=Vector2.Perpendicular(path[path.Count-1]-path[0]).normalized;
            for (int k=1;k<=8;++k)
            {
                var shift=across*(Production.Spread(k)*3.5f);
                lineEnds.Clear();
                foreach (var p in path) lineEnds.Add(p+shift);
                result=Commission(force,line.Type,lineEnds[0],lineEnds,0,shape:TrenchShape.Zigzag);
                if (result.Success) break;
            }
            return result;
        }

        readonly List<Group> trenchGuard=new(1);
        readonly List<Vector2> guardPosts=new();

        void ExecuteOrders(Commander planner,Force force,CommandPost desk,List<Section> teams,bool periodic)
        {
            desk.ReviewPending=false;
            long t = Timings.Now;
            planner.DropClear=DropClear;
            planner.NeedsPickupStop=PickupStop;
            planner.HeldGround=ground?[MatchRules.IndexOf(force.Side)];
            CaptureMarks(planner.Hulls,force.Side);
            var height=periodic ? WatchSky(planner,force.Side) : null;
            ScreenScout(planner,desk,force);
            Rules.Contest.Plan(this,planner,force,desk,periodic);
            t = Timings.Lap(Timings.Part.Planning,t);
            Dispatch(planner,force,desk,teams);
            // Leave assault teams to their own fire plan. A covering squad goes
            // back to aimed fire after the opening burst.
            foreach (var s in teams)
                if (s.SuppressArea is { } fire && Ticks-fire.since>=HardFire && desk.Units[s.Id].Assault==null) s.DirectFire(Ticks);
            WatchApproaches(desk,force.Sites[0].Position);
            DefendApproaches(planner,desk,force);
            if (height.HasValue) HideEquipment(planner,desk,height.Value);
            if (periodic)
            {
                ShortenDetour(planner,desk,force);
                LocalWork(planner,desk,force);
            }
        }

        void Dispatch(Commander planner,Force force,CommandPost desk,List<Section> teams)
        {
            // The guided battle shows him the enemy as it is. An order given in the same review ends the wait on arrival.
            if (!Rules.Guided)
                foreach (int id in planner.Ambushes) teams[id].LieInWait(Ticks);
            foreach (var d in planner.Orders)
            {
                var (squad,team)=d.Group<0 ? default : (desk.Units[d.Group],teams[d.Group]);
                switch (d.Kind)
                {
                    case Directive.Build:
                        long t = Timings.Now;
                        var result=OrderCheck.Cost(force,Blueprint.Of(d.Type).Cost,Blueprint.Of(d.Type).Staff);
                        if (!result.Shortage) result=FindSite(force,d.Type,d.Point,d.Yaw,4,planner.Fortifying,planner.FailedSite(d.Type),
                            d.Type==Works.ForwardBase ? planner.BehindFront : null) is Vector2 spot ?
                            BuildLinked(force,d.Type,spot,d.Yaw) : new OrderCheck("No room");
                        planner.Placed(result.Success,result.Shortage);
                        t = Timings.Lap(Timings.Part.Siting,t);
                        break;
                    case Directive.Refit:
                        var house=Map.Structures[d.Building];
                        result=OrderCheck.Cost(force,Blueprint.Of(d.Type).ConversionCost,Blueprint.Of(d.Type).ConversionStaff);
                        planner.Placed(result.Success && Refit(house,d.Type,side:force.Side).Success);
                        break;
                    case Directive.Line:
                        t = Timings.Now;
                        result=LayLine(force,d);
                        planner.Placed(result.Success,result.Shortage);
                        t = Timings.Lap(Timings.Part.Siting,t);
                        break;
                    case Directive.Occupy:
                        trenchGuard.Clear();
                        trenchGuard.Add(squad);
                        PlanOccupation(trenchGuard,d.Point,guardPosts);
                        if (guardPosts.Count>0) OccupyTrench(trenchGuard,guardPosts,false,Map.Outward(force.Side,d.Point));
                        break;
                    case Directive.Base:
                        force.SelectBase(d.Building);
                        break;
                    case Directive.Recruit:
                        planner.PurchaseResult(d.Role,Purchase(force,d.Stats,mounted:force.CanMount(d.Role)).Error,Ticks);
                        break;
                    case Directive.CallAir:
                        CallAir(force,force.Air.Ticket,d.Point);
                        break;
                    case Directive.ExpandFleet:
                        planner.PurchaseResult(Role.Hauler,Purchase(force,Profile.Roster[(int)Role.Hauler],true).Error,Ticks);
                        break;
                    case Directive.Board:
                        planner.BoardResult(d.Group,Board(squad,desk.Units[d.Building]));
                        break;
                    case Directive.Unload:
                        Unload(squad);
                        break;
                    case Directive.Illuminate:
                        Light.Order(squad,d.Point,true);
                        break;
                    case Directive.Smoke:
                        if (team.Stats.Human) SmokeOrder(squad,d.Point,true);
                        else if (Able(squad) && Commander.RetreatReady(team.Leader.Crew,Ticks))
                            Screen(team.Leader,d.Point,automatic:true);
                        break;
                    case Directive.Run:
                        Move(squad,d.Point,true,default,null);
                        break;
                    case Directive.Suppress:
                        if (!team.HasFireOrder) SuppressAreaOrder(squad,d.Point,true);
                        break;
                    case Directive.Engage:
                        // A player points at whom he sees. The desk points at whom somebody has just reported.
                        if (desk.Contacts.TryGetValue(d.Building,out var mark) && PersonIndex(d.Building) is >=0 and var index &&
                            people[index] is { Mobile:true } enemy) PositionForShot(squad,team,enemy,mark,advance:true);
                        break;
                    case Directive.Repair:
                        Engineering.Repair(squad,d.Point,true,d.Building);
                        break;
                    case Directive.Tow:
                        Towing.Order(squad,d.Point,true,d.Building);
                        break;
                    case Directive.Capture:
                        CaptureOrder(squad,d.Point,true);
                        break;
                    case Directive.Cancel:
                        Cancel(force.WorkByTicket(d.Building));
                        break;
                    case Directive.Stock:
                        var post=force.Sites[d.Building];
                        var source=SupplyPickup(post,null,single:true);
                        // Never a truck that is out on another errand, or one with nothing to bring.
                        if (CurrentDelivery(SupplyPickup(post,null),post,null) && !Contested(post) &&
                            SupplyTruck(source,post,null) is Group truck && (truck.ReportedSupply.stock>0 || ReportedSurplus(source)>0) &&
                            planner.FreeToHelp(truck) && AssignSupply(truck,source,post)==null) truck.Supply.Once=true;
                        break;
                    default:
                        if (team.Safe) break;
                        if (d.Evade is bool evade) ShelterDriver(team,d.Point,evade,
                            d.Purpose==MovePurpose.Service ? OrderPause.Supplies : OrderPause.RoadClosed);
                        else if (d.Kind==Directive.Garrison) HoldPosition(team,Map.Structures[d.Building],d.Reason,quarry:d.Quarry);
                        else Transmit(team,d.MoveIntent(squad),d.Point,d.Reason,arrival:d.Front,purpose:d.Purpose,approach:(default,d.Entry,false));
                        if (d.Carries) SetDrop(squad,d.Passing);
                        break;
                }
                if (squad!=null) planner.ServiceOrder(squad);
            }
        }
    }
}
