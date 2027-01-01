using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class ReconChecks
    {
        internal static void Run(Vale vale)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,teamCount:3));
            var stats=Profile.Roster[(int)Role.Scout];
            foreach (var army in game.Armies)
            {
                army.Personnel=stats.Personnel;
                army.Supplies=stats.Cost-1;
                Require(game.OrderUnit(army,Role.Scout)==null && !army.Queue[0].Paid && army.Supplies==stats.Cost-1,"unfunded muster");
                game.CancelProduction(0,army.Side);
                army.Supplies++;
                Require(game.OrderUnit(army,Role.Scout)==null && army.Personnel==0 && army.Supplies==0 &&
                    army.Queue[0].Stats==stats,"failed to recruit for "+army.Faction);
            }

            var (team,unit)=game.Stage(1,Role.Scout,vale.Size.Center);
            var scout=team.Leader;
            var guard=team.People[1];
            var road=game.StageCheck(-1,Role.Hauler,scout.Position+Vector2.up*200).Leader;
            var flank=game.StageCheck(-1,Role.Hauler,scout.Position+Vector2.right*180).Leader;
            var reports=game.Headquarters.Contacts;
            uint before=game.LanFingerprint();
            Require(game.ReconOrder(unit,unit.Position,true)!=null &&
                game.ReconOrder(unit,new Vector2(float.NaN,0),true)!=null &&
                game.ReconOrder(game.Groups[0],road.Position,true)!=null &&
                game.ReconOrder(unit,road.Position,false)==null && game.LanFingerprint()==before,
                "invalid order or preview changed the battle");
            Require(game.ReconOrder(unit,road.Position,true)==null && game.LanFingerprint()!=before,
                "missing watch in multiplayer state");
            game.Tick();
            Require(road.SightAt(0).LiveWitness==null && !scout.Seen.HasValue,"saw before turning");
            Require(game.AdvanceUntil(40,()=>scout.Seen.HasValue) && scout.Seen?.Key==road.Key &&
                road.SightAt(0).LiveWitness==scout && flank.SightAt(0).LiveWitness==null && scout.Target==null &&
                !guard.Heard.HasValue && !reports.ContainsKey(road.Key),
                "personal sight, weapon reach and radio delivery disagreed");
            var pose=new Motion(scout,1,game.Ticks);
            Require(pose.Aiming && !pose.Firing && pose.ActionFacing==scout.Facing,"incorrect observation pose");
            var view=new Look(scout,game.Ticks,true);
            Require(view.Sees(game.Map,Footprint.ToWorld(Vector2.up*200,view.Eye,24),1.6f) &&
                !view.Sees(game.Map,Footprint.ToWorld(Vector2.up*200,view.Eye,26),1.6f) &&
                !view.Sees(game.Map,view.Eye+Vector2.up*245,1.6f) &&
                view.Sees(game.Map,view.Eye+Vector2.right*100,1.6f),"incorrect sector or peripheral sight");

            var last=road.Position;
            game.Map.AddSmoke(Vector2.Lerp(scout.Position,last,.5f).World(0),game.Ticks-48);
            road.Position+=Vector2.up*4;
            game.Tick();
            Require(road.SightAt(0).LiveWitness==null && !new Look(scout,game.Ticks).Sees(game.Map,road),"saw through smoke");
            Require(game.AdvanceUntil(100,()=>reports.ContainsKey(road.Key)) && reports.TryGetValue(road.Key,out var seen) &&
                seen.Position==last && seen.Source==scout.ReportName && guard.Heard?.Key==road.Key && guard.Target==null &&
                !guard.Seen.HasValue,"missing radio report or hidden movement disclosed");
            game.Map.AdvanceSmoke(game.Ticks+SmokeCloud.Lifetime);
            game.Tick();
            Require(road.SightAt(0).LiveWitness==scout,"failed to reacquire after smoke cleared");
            scout.Strain=.8f;
            Require(!new Look(scout,game.Ticks).Sees(game.Map,road) &&
                game.ReconOrder(unit,flank.Position,true)!=null,"pinned observer kept the optic");
            scout.Strain=0;
            Require(game.ReconOrder(unit,flank.Position,true)==null,"could not redirect after recovery");
            Require(game.AdvanceUntil(40,()=>flank.SightAt(0).LiveWitness!=null) && road.SightAt(0).LiveWitness==null &&
                flank.SightAt(0).LiveWitness==scout,"old sector stayed live after turning");
            game.Stop(unit);
            Require(game.AdvanceUntil(100,()=>team.ReconBearing==Vector2.zero) && flank.SightAt(0).LiveWitness==null,
                "Hold left extended sight active");
            foreach (var p in team.People) p.Health=Condition.Dead;
            Require(game.ReconOrder(unit,road.Position,true)!=null,"lost team accepted a new watch");
            PostedScout();
            ArrivalWatch();
            Dust();
        }

        // A moving hull that nobody has made out shows its trail; one that stands, or that is seen itself, is left alone.
        static void Dust()
        {
            var game=CheckTerrain.Flat().Duel();
            var squad=game.StageQuiet(1,Role.Line,game.Map.Size.Center);
            var truck=game.StageCheck(-1,Role.Hauler,squad.Position+Vector2.up*120);
            var desk=game.Desk(1);
            int Calls() { int count=0; foreach (var line in desk.Log) if (line.Text.Contains("Dust to the")) count++; return count; }
            game.SightDust();
            Require(!desk.Plumes.Contains(truck) && Calls()==0,"a standing truck raised dust");
            truck.Leader.Velocity=Vector2.right*8;
            game.SightDust();
            game.SightDust();
            Require(desk.Plumes.Contains(truck) && Calls()==1,$"a moving truck was called {Calls()} times");
            Require(game.AdvanceUntil(60*20,()=>desk.Contacts.ContainsKey(truck.Leader.Key)),"the truck was never made out");
            truck.Leader.Velocity=Vector2.right*8;
            game.SightDust();
            Require(!desk.Plumes.Contains(truck),"a hull in plain sight was still told by its dust");
        }

        static void ArrivalWatch()
        {
            var game=CheckTerrain.Flat().Duel();
            var (team,unit)=game.Stage(1,Role.Scout,game.Map.Size.Center);
            Require(game.Move(unit,unit.Position+Vector2.right*24) &&
                game.Wait(()=>team.MembersInTransit,5) && team.ReconBearing==default,"glass up on the march");
            Require(game.Wait(()=>team.Leader.ReconDirection(game.Ticks)!=default,30) &&
                Vector2.Dot(team.ReconBearing,Vector2.right)>=Person.ReconCos,"no watch along the arrival bearing");
            Require(game.ReconOrder(unit,unit.Position+Vector2.up*20,true)==null &&
                game.Wait(()=>team.Leader.ReconDirection(game.Ticks)==Vector2.up,5),"arrival overrode Observe");
        }

        static void PostedScout()
        {
            var game=CheckTerrain.Flat().Encounter();
            var desk=game.ResidentDesk;
            var team=game.StageCheck(-1,Role.Scout,game.Map.Size.Center);
            var post=desk.Units[team.Id];
            var home=post.Position+Vector2.right*90;
            var van=game.StageCheck(1,Role.Hauler,post.Position+Vector2.up*190).Leader;
            post.ApplyOrder(new OrderDetails { Kind=Intent.Move },post.Position);
            game.WatchApproaches(desk,home);
            Require(team.ReconBearing==Vector2.zero,"busy scout abandoned its job");
            post.Busy=false;
            game.WatchApproaches(desk,home);
            Require(team.ReconBearing==Vector2.left && game.ReconOrder(post,van.Position,true)!=null,
                "AI watched an unreported enemy or accepted a player order");
            game.AdvanceTicks(Production.TicksPerSecond);
            var reported=(van.Position-post.Position).normalized;
            desk.Receive(new Sighting(van,game.Ticks,"Patrol"),game.Ticks);
            van.Position=post.Position+Vector2.down*190;
            game.WatchApproaches(desk,home);
            Require(team.ReconBearing==reported,"scout tracked hidden movement after the report");
            int ready=team.Recon.ready;
            game.AdvanceTicks(Production.TicksPerSecond);
            desk.Receive(new Sighting(van.Key,game.Ticks,"Patrol",post.Position+new Vector2(6,190),
                Vector2.left,Role.Hauler),game.Ticks);
            game.WatchApproaches(desk,home);
            Require(team.Recon.ready==ready && team.ReconBearing==reported,"small updates restarted optical setup");
        }
    }
}
