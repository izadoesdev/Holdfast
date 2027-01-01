using System;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class TowChecks
    {
        internal static void Run(Vale vale)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,teamCount:3))
                { Viewer=-1 };
            void Until(Func<bool> done,string why) => Require(game.AdvanceUntil(400,done),why);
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
            Require(game.Towing.Order(Unit(truck),click,true)!=null,"healthy load accepted");
            foreach (var team in new[]{tank,carrier}) team.Leader.Wound(false,game.Ticks,damage:3);
            // Any hull hit destroys an unarmoured pickup. A round through the cab leaves one to tow.
            pickup.Leader.WoundCrew(0,game.Ticks,default);
            Until(()=>Unit(tank).Damaged && Unit(carrier).Damaged && Unit(pickup).Damaged,"no damage reports");
            uint before=game.LanFingerprint();
            Require(game.Towing.Order(Unit(truck),click,false)==null &&
                game.Towing.Order(Unit(truck),carrier.Position,true)!=null &&
                game.Towing.Order(Unit(tank),click,true)!=null && game.LanFingerprint()==before,
                "preview or rejected command changed play");

            void Couple(Section winch,Section load)
            {
                string error=game.Towing.Order(Unit(winch),load.Position,true);
                Require(error==null,error);
            }
            var wall=new Routes.Strip(west+Vector2.right*12,Vector2.up,Vector2.one);
            game.Map.Routes.Stand(wall);
            before=game.LanFingerprint();
            Require(game.Towing.Order(Unit(truck),click,false)!=null &&
                game.Towing.Order(Unit(truck),click,true)!=null && game.LanFingerprint()==before,
                "A blocked cable changed orders or attached a vehicle");
            game.Map.Routes.Stand(wall,true);
            // The cable fits beside this wall. Neither vehicle has to drive past it.
            var beside=new Routes.Strip(west+Vector2.right*10+Vector2.up*1.25f,Vector2.right,new Vector2(1,.2f));
            game.Map.Routes.Stand(beside);
            Couple(truck,tank);
            Couple(digger,carrier);
            Couple(other,pickup);
            Require(game.Towing.Order(Unit(truck),click,true)!=null,"duplicate cable");
            game.Tick();
            Require(tank.Position==start,"moved before receiving both orders");
            Until(()=>tank.Position.x<start.x-1 && carrier.Position.x>east.x-25 &&
                pickup.Position.y<other.Position.y+24,"opposite seats failed to pull");
            game.Map.Routes.Stand(beside,true);
            var active=game.Tows[0];
            uint coupled=game.LanFingerprint();
            ++active.Start;
            Require(game.LanFingerprint()!=coupled,"cable timing missing from multiplayer state");
            --active.Start;

            game.Stop(Unit(carrier));
            for (int i=0;i<100 && carrier.AwaitingOrder(Unit(carrier));i++)
            {
                Require(game.Tows.Exists(tow=>tow.Load==Unit(carrier)),"released before the word had arrived");
                game.Tick();
            }
            Require(!game.Tows.Exists(tow=>tow.Load==Unit(carrier)),"the new order did not release the tow");
            var stopped=tank.Position;
            var released=carrier.Position;
            var lost=pickup.Position;
            other.Leader.Wound(false,game.Ticks,damage:Profile.Durability(other.Role));
            var crossing=game.StageCheck(1,Role.Ambulance,west+Vector2.right*12);
            crossing.Leader.Facing=Vector2.up;
            game.Tick();
            Require(game.Tows.Count==0 && tank.Position==stopped && carrier.Position==released &&
                pickup.Position==lost,"moved through obstruction, replacement order or loss");

            bool Free(Section s) => !s.Holding && !Unit(s).Reserved && !Unit(s).Pending;
            Until(()=>Free(truck) && Free(tank) && Free(digger) && Free(pickup) && Unit(carrier).Holding,
                "Interrupted tow left a crew reserved or cleared a player's Hold");
            before=game.LanFingerprint();
            Require(game.Towing.Order(Unit(truck),tank.Position,true)!=null && game.LanFingerprint()==before,
                "Attached through a parked ambulance");
            Require(game.Move(Unit(crossing),crossing.Position+Vector2.up*25),"could not clear the lane");
            Until(()=>crossing.Position.y>west.y+12,"ambulance stuck on cable");
            Couple(truck,tank);
            Require(game.AdvanceUntil(1000,()=>game.Tows.Count==0),"cable never released");
            float between=Vector2.Distance(truck.Position,tank.Position)-
                truck.Leader.Driver.Half.magnitude-tank.Leader.Driver.Half.magnitude;
            Require(truck.Position==west && Mathf.Abs(between-2)<.01f &&
                tank.Leader.Injuries==3 && tank.Destination==tank.Position,$"retry moved the anchor, repaired, snapped back or stopped {between:F2} m clear");
            Until(()=>Free(truck) && Free(tank),"Completed tow left a crew reserved");
            Require(game.Move(Unit(tank),start+Vector2.right*10),"could not drive after recovery");
            Until(()=>tank.Position.x>stopped.x,"vehicle remained attached");
            foreach (var army in new[]{Faction.Union,Faction.Frontier,Faction.FreeTowns,Faction.China}) ShortPull(army);
        }

        // A short pull ends two metres clear of the trucks that are really there, whichever army built them.
        static void ShortPull(Faction army)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,alderFaction:army));
            var at=new Vector2(185.5f,40.5f);
            var winch=game.StageCheck(1,Role.Hauler,at);
            var load=game.StageCheck(1,Role.Hauler,at+Vector2.right*16);
            Group Unit(Section team) => game.Desk(team.Side).Units[team.Id];
            load.Leader.WoundCrew(0,game.Ticks,default);
            Require(game.AdvanceUntil(400,()=>Unit(load).Damaged),army+" truck reported no damage");
            int full=game.FieldTime(Unit(winch),FieldOp.Recover,load.Position);
            string error=game.Towing.Order(Unit(winch),load.Position,true);
            Require(error==null,army+" short pull: "+error);
            Require(game.AdvanceUntil(400,()=>load.Leader.HookTicks>=Skirmish.Tow.TakeUp/2) &&
                winch.Position==at && load.Position==at+Vector2.right*16,"pulled before the cable was attached");
            game.Stop(Unit(winch));
            Require(game.AdvanceUntil(100,()=>game.Tows.Count==0 && !Unit(winch).Pending && !Unit(load).Pending) &&
                game.FieldTime(Unit(winch),FieldOp.Recover,load.Position)<full,"an interrupted hook lost its progress");
            Require(game.Towing.Order(Unit(winch),load.Position,true)==null,"could not take up the same cable again");
            Require(game.AdvanceUntil(800,()=>game.Tows.Count==0),army+" short pull never ended");
            float clear=Vector2.Distance(winch.Position,load.Position)-
                winch.Leader.Driver.Half.magnitude-load.Leader.Driver.Half.magnitude;
            Require(Mathf.Abs(clear-2)<.01f,$"{army} short pull ended {clear:F2} m clear");
            winch.Leader.Crew.Disabled=true;
            string refusal=game.Towing.Order(Unit(winch),load.Position,true);
            Require(refusal=="Vehicle disabled",$"{army} disabled tow truck was told: {refusal}");
            Require(game.Wait(()=>!Unit(load).Damaged && Unit(load).AllowsDispatch && Unit(winch).AllowsDispatch,90),
                army+" repaired truck or its driver still waiting for a tow");
        }
    }
}
