using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class ReconChecks
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Recon team / "+reason);
        }

        internal static void Run(Vale vale)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,teamCount:3));
            var stats=Profile.Roster[(int)Role.Scout];
            foreach (var army in game.Armies)
            {
                army.Personnel=stats.Personnel;
                army.Supplies=stats.Cost-1;
                Check(game.OrderUnit(army,Role.Scout)!=null && army.Queue.Count==0,"unfunded muster");
                army.Supplies++;
                Check(game.OrderUnit(army,Role.Scout)==null && army.Personnel==0 && army.Supplies==0 &&
                    army.Queue[0].Stats==stats,"failed to recruit for "+army.Faction);
            }

            var team=game.StageCheck(1,Role.Scout,vale.Size.Center);
            var unit=game.Groups[team.Id];
            var scout=team.Leader;
            var guard=team.People[1];
            var road=game.StageCheck(-1,Role.Hauler,scout.Position+Vector2.up*200).Leader;
            var flank=game.StageCheck(-1,Role.Hauler,scout.Position+Vector2.right*180).Leader;
            var reports=game.Headquarters.Contacts;
            uint before=game.LanFingerprint();
            Check(game.ReconOrder(unit,unit.Position,true)!=null &&
                game.ReconOrder(unit,new Vector2(float.NaN,0),true)!=null &&
                game.ReconOrder(game.Groups[0],road.Position,true)!=null &&
                game.ReconOrder(unit,road.Position,false)==null && game.LanFingerprint()==before,
                "invalid order or preview changed the battle");
            Check(game.ReconOrder(unit,road.Position,true)==null && game.LanFingerprint()!=before,
                "missing watch in multiplayer state");
            game.Tick();
            Check(road.LiveWitness==null && !scout.Seen.HasValue,"saw before turning");
            for (int i=0;i<40 && !scout.Seen.HasValue;i++) game.Tick();
            Check(scout.Seen?.Key==road.Key && road.LiveWitness==scout && flank.LiveWitness==null &&
                scout.Target==null && !guard.Heard.HasValue && !reports.ContainsKey(road.Key),
                "personal sight, weapon reach and radio delivery disagreed");
            var pose=new Motion(scout,1,game.Ticks);
            Check(pose.Aiming && !pose.Firing && pose.ActionFacing==scout.Facing,"incorrect observation pose");
            var view=new Look(scout,game.Ticks,true);
            Check(view.Sees(game.Map,Footprint.ToWorld(Vector2.up*200,view.Eye,24),1.6f) &&
                !view.Sees(game.Map,Footprint.ToWorld(Vector2.up*200,view.Eye,26),1.6f) &&
                !view.Sees(game.Map,view.Eye+Vector2.up*245,1.6f) &&
                view.Sees(game.Map,view.Eye+Vector2.right*100,1.6f),"incorrect sector or peripheral sight");

            var last=road.Position;
            game.Map.AddSmoke(Vector2.Lerp(scout.Position,last,.5f).World(0),game.Ticks-48);
            road.Position+=Vector2.up*4;
            game.Tick();
            Check(road.LiveWitness==null && !new Look(scout,game.Ticks).Sees(game.Map,road),"saw through smoke");
            for (int i=0;i<100 && !reports.ContainsKey(road.Key);i++) game.Tick();
            Check(reports.TryGetValue(road.Key,out var seen) && seen.Position==last && seen.Source==scout.ReportName &&
                guard.Heard?.Key==road.Key && guard.Target==null && !guard.Seen.HasValue,
                "missing radio report or hidden movement disclosed");
            game.Map.AdvanceSmoke(game.Ticks+SmokeCloud.Lifetime);
            game.Tick();
            Check(road.LiveWitness==scout,"failed to reacquire after smoke cleared");
            scout.Strain=.8f;
            Check(!new Look(scout,game.Ticks).Sees(game.Map,road) &&
                game.ReconOrder(unit,flank.Position,true)!=null,"pinned observer kept the optic");
            scout.Strain=0;
            Check(game.ReconOrder(unit,flank.Position,true)==null,"could not redirect after recovery");
            for (int i=0;i<40 && flank.LiveWitness==null;i++) game.Tick();
            Check(road.LiveWitness==null && flank.LiveWitness==scout,"old sector stayed live after turning");
            game.Stop(unit);
            for (int i=0;i<100 && team.ReconBearing!=Vector2.zero;i++) game.Tick();
            Check(team.ReconBearing==Vector2.zero && flank.LiveWitness==null,"Hold left extended sight active");
            foreach (var p in team.People) p.Health=Condition.Dead;
            Check(game.ReconOrder(unit,road.Position,true)!=null,"lost team accepted a new watch");
        }
    }
}
