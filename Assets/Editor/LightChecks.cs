using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class LightChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Illumination: "+reason);
        }

        internal static void Run(Vale vale)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,teamCount:4));
            var at=vale.Size.Center;
            var left=game.Sections(1)[0];
            var right=game.Sections(-1)[0];
            var target=game.Sections(2)[0].Leader;
            var unit=game.Groups[0];
            var contacts=new List<VisibleEnemy>();
            foreach (var team in new[]{left,right})
                foreach (var p in team.People)
                {
                    p.Facing=Vector2.right*team.Side;
                    p.Previous=p.Position=at-p.Facing*116+Vector2.up*p.Slot;
                }
            target.Previous=target.Position=at;
            target.Stance=Stance.Prone;

            void At(int seconds)
            {
                while (game.Ticks<seconds*Production.TicksPerSecond) game.AdvancePoseClock();
                game.Map.AdvanceSmoke(game.Ticks);
                game.StepLight();
            }
            bool Spotted(int side,Person subject)
            {
                game.Viewer=side;
                game.VisibleEnemies(1,contacts);
                return contacts.Exists(c=>c.Key==subject.Key);
            }
            bool Sees(Section team) => new Look(team.Leader,game.Ticks).Sees(game.Map,target);

            At(439);
            Require(game.IlluminateOrder(unit,at,true)!=null && !Spotted(1,target),"daylight or initial concealment");
            At(440);
            var stock=game.Company.Supplies;
            var before=game.LanFingerprint();
            foreach (var force in game.Armies)
            {
                var g=game.Desk(force.Side).Units[0];
                Require(game.IlluminateOrder(g,game.Sections(force.Side)[0].Position,false)==null,
                    "opening squad could not launch for "+force.Side);
            }
            Require(game.IlluminateOrder(unit,new Vector2(float.NaN,1),true)!=null &&
                game.IlluminateOrder(unit,at+Vector2.right*6,true)!=null &&
                game.IlluminateOrder(game.Groups[2],at,true)!=null,"invalid order accepted");
            game.Company.Supplies=Skirmish.LightCost-1;
            Require(game.IlluminateOrder(unit,at,true)!=null && game.Company.Supplies==Skirmish.LightCost-1,
                "spent missing supplies");
            game.Company.Supplies=stock;
            foreach (var p in left.People) p.Strain=1;
            Require(game.IlluminateOrder(unit,at,true)!=null,"pinned squad launched");
            foreach (var p in left.People) p.Strain=0;
            Require(game.IlluminateOrder(unit,at,false)==null && game.LanFingerprint()==before &&
                game.Flares.Count==0 && game.Company.Supplies==stock,"preview or rejection changed the battle");
            var second=game.Sections(1)[1];
            Require(game.IlluminateOrder(unit,at,true)==null && game.IlluminateOrder(game.Groups[1],second.Position,true)!=null &&
                game.Company.Supplies==stock-Skirmish.LightCost && game.Flares.Count==1,"cost or shared cooldown");
            var round=game.Flares[0];
            var launched=game.LanFingerprint();
            game.Flares.Clear();
            Require(game.LanFingerprint()!=launched,"launch missing from multiplayer state");
            game.Flares.Add(round);
            At(441);
            Require(!Sees(left) && !Spotted(1,target),"revealed before opening");
            At(443);
            Require(Sees(left) && Sees(right) && Spotted(1,target) && Spotted(-1,target) && !Spotted(-2,target),
                "flare granted remote sight or failed to expose a prone soldier to both armies");
            target.Sheltered=true;
            Require(!Sees(left),"burn defeated physical cover");
            target.Sheltered=false;
            game.Map.AddSmoke(((left.Position+at)*.5f).World(0),game.Ticks);
            At(446);
            Require(!Sees(left) && !Spotted(1,target) && Sees(right),"smoke did not isolate one sightline");
            var friendly=second.Leader;
            friendly.Previous=friendly.Position=at+Vector2.up*2;
            friendly.Stance=Stance.Prone;
            target.Position=at+Vector2.up*40;
            At(447);
            Require(!Sees(right) && Spotted(-1,friendly),"leaving the pool or friendly exposure");
            target.Position=at;
            At(457);
            Require(Sees(left),"sight did not recover after smoke");
            game.Map.BlockSite(at-Vector2.right*55,6,8);
            Require(!Sees(left) && Sees(right),"light bypassed a solid obstruction");
            At(461);
            Require(target.FlareLight>0 && !Sees(right),"burn did not fade");
            At(462);
            Require(game.Flares.Count==0 && target.FlareLight==0 && !Spotted(-1,target),"expired light retained");
            At(485);
            Require(game.IlluminateOrder(unit,at,false)==null,"second flare never became available");
            foreach (var p in left.People) p.Health=Condition.Dead;
            Require(game.IlluminateOrder(unit,at,true)!=null,"wiped squad launched before its casualty report");
            At(680);
            Require(game.IlluminateOrder(game.ResidentDesk.Units[0],at,true)!=null,"launched after dawn");
        }
    }
}
