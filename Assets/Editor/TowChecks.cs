using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class TowChecks
    {
        internal static void Run(Vale vale)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,teamCount:3))
                { Viewer=-1 };
            void Require(bool ok,string why)
            {
                if (!ok) throw new InvalidOperationException($"Tow at {game.Ticks} / {why}");
            }
            void Until(Func<bool> done,string why)
            {
                for (int i=0;i<400 && !done();i++) game.Tick();
                Require(done(),why);
            }
            Group Unit(Section team) => game.Desk(team.Side).Units[team.Id];
            var west=new Vector2(185.5f,40.5f);
            var east=vale.Size.Mirror(west);
            var truck=game.StageCheck(1,Role.Hauler,west);
            var tank=game.StageCheck(1,Role.Tank,west+Vector2.right*29);
            var digger=game.StageCheck(-1,Role.Mole,east);
            var carrier=game.StageCheck(-1,Role.IFV,east-Vector2.right*26);
            var other=game.StageCheck(2,Role.Hauler,west+Vector2.up*480);
            var pickup=game.StageCheck(2,Role.Warden,other.Position+Vector2.up*25);
            other.Leader.Facing=pickup.Leader.Facing=Vector2.right;
            var start=tank.Position;
            var click=start+Vector2.up*2;
            Require(game.RecoverOrder(Unit(truck),click,true)!=null,"healthy load accepted");
            foreach (var team in new[]{tank,carrier,pickup}) team.Leader.Wound(false,game.Ticks,damage:3);
            Until(()=>Unit(tank).Damaged && Unit(carrier).Damaged && Unit(pickup).Damaged,"no damage reports");
            uint before=game.LanFingerprint();
            Require(game.RecoverOrder(Unit(truck),click,false)==null &&
                game.RecoverOrder(Unit(truck),carrier.Position,true)!=null &&
                game.RecoverOrder(Unit(tank),click,true)!=null && game.LanFingerprint()==before,
                "preview or rejected command changed play");

            void Couple(Section winch,Section load)
            {
                string error=game.RecoverOrder(Unit(winch),load.Position,true);
                Require(error==null,error);
            }
            Couple(truck,tank);
            Couple(digger,carrier);
            Couple(other,pickup);
            Require(game.RecoverOrder(Unit(truck),click,true)!=null,"duplicate cable");
            game.Tick();
            Require(tank.Position==start,"moved before receiving both orders");
            Until(()=>tank.Position.x<start.x-1 && carrier.Position.x>east.x-25 &&
                pickup.Position.y<other.Position.y+24,"opposite seats failed to pull");
            var active=game.Tows[0];
            uint coupled=game.LanFingerprint();
            ++active.Start;
            Require(game.LanFingerprint()!=coupled,"cable timing missing from multiplayer state");
            --active.Start;

            var stopped=tank.Position;
            var released=carrier.Position;
            var lost=pickup.Position;
            game.Stop(Unit(carrier));
            other.Leader.Wound(false,game.Ticks,damage:Profile.Durability(other.Role));
            var crossing=game.StageCheck(1,Role.Ambulance,west+Vector2.right*12);
            crossing.Leader.Facing=Vector2.up;
            game.Tick();
            Require(game.Tows.Count==0 && tank.Position==stopped && carrier.Position==released &&
                pickup.Position==lost,"moved through obstruction, replacement order or loss");

            Require(game.Move(Unit(crossing),crossing.Position+Vector2.up*25),"could not clear the lane");
            Until(()=>crossing.Position.y>west.y+12,"ambulance stuck on cable");
            Couple(truck,tank);
            Until(()=>game.Tows.Count==0,"cable never released");
            Require(truck.Position==west && tank.Position==stopped-Vector2.right*10 &&
                tank.Leader.Injuries==3 && tank.Destination==tank.Position,"retry moved the anchor, repaired or snapped back");
            Require(game.Move(Unit(tank),start+Vector2.right*10),"could not drive after recovery");
            Until(()=>tank.Position.x>stopped.x,"vehicle remained attached");
        }
    }
}
