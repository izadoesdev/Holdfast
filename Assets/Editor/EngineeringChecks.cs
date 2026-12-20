using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class EngineeringChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Engineering: "+reason);
        }

        public static void Run(Vale vale)
        {
            var layout=Vale.Load(vale.Id);
            Array.Clear(layout.levels,0,layout.levels.Length);
            var lot=Skirmish.Home(layout,2)+new Vector2(62.5f,-34.5f);
            layout.props=new[] { new Vale.Prop { model="Farm",x=lot.x,z=lot.y,yaw=24,radius=3.7f,size=1 } };
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,teamCount:3,supplies:300));
            game.StageEncounter(0);
            var map=game.Map;
            var nav=map.Routes;
            var house=map.StructureAt(lot);
            void Advance(int ticks) { while (ticks-->0) game.Tick(); }
            Group Stage(int side,Role role,Vector2 at) => game.Desk(side).Units[game.StageCheck(side,role,at).Id];
            var wire=game.Company.Yard+new Vector2(63.5f,22.5f);
            var steel=game.Rival.Yard-new Vector2(63.5f,22.5f);
            var workers=Stage(1,Role.Engineer,wire-Vector2.right*5);
            var mole=Stage(-1,Role.Mole,steel+Vector2.right*5);
            var towns=Stage(2,Role.Engineer,lot-Vector2.right*7);
            var span=Vector2.up*12;
            map.Fence(Works.Wire,wire-span,wire+span,-1);
            map.Fence(Works.TankTraps,steel-span,steel+span);
            nav.Block(wire+Vector2.up,0,Travel.Foot);
            var beam=(steel-Vector2.up).World(.754f);
            Require(!nav.Free(wire,Travel.Foot) && !nav.Free(steel,Travel.Wheel) &&
                ShotPath.First(map,beam-Vector3.right,beam+Vector3.right).Material==CoverMaterial.Metal,
                "missing starting obstacles");

            game.Company.Supplies=0;
            Require(game.ClearWorksOrder(workers,wire,true)!=null && !game.WorkingEngineer(workers),"unfunded cut started");
            game.Company.Supplies=300;
            var before=game.LanFingerprint();
            Require(game.ClearWorksOrder(workers,wire,false)==null && game.ClearWorksOrder(workers,steel,false)!=null &&
                game.LanFingerprint()==before,"preview changed the match or reached across the district");
            Require(game.ClearWorksOrder(workers,wire,true)==null,"wire order refused");
            Advance(30);
            Require(!nav.Free(wire,Travel.Foot) && game.WorkingEngineer(workers),"instant clearance");
            game.Stop(workers);
            Advance(35);
            Require(!nav.Free(wire,Travel.Foot) && !game.WorkingEngineer(workers) && game.Company.Supplies==300,
                "interrupted cut changed the ground or spent supplies");
            Require(game.ClearWorksOrder(workers,wire,true)==null && game.ClearWorksOrder(mole,steel,true)==null,
                "could not resume or dispatch the excavator");

            var tank=game.StageCheck(-1,Role.Tank,steel+Vector2.down*32);
            var fitter=Stage(-1,Role.Engineer,tank.Position+Vector2.up*6);
            tank.Leader.Wound(false,game.Ticks);
            Require(game.RepairOrder(fitter,tank.Position,true)!=null,"fresh damage ignored");
            Advance(98);
            Require(nav.OpenSegment(wire-Vector2.right*3,wire+Vector2.right*3,Travel.Foot) &&
                !nav.Free(wire+Vector2.up,Travel.Foot) && !nav.Free(wire+Vector2.up*9,Travel.Foot) &&
                game.Company.Supplies==300-Skirmish.CutWireCost && game.Passages.Exists(p=>p.side==1 && p.at==wire),
                "wire gap, remaining obstacles, cost or lane mark");
            map.Fence(Works.Wire,wire-Vector2.up,wire+Vector2.up);
            Require(tank.Leader.Injuries==1 && game.RepairOrder(fitter,tank.Position,true)==null,"field repair refused");
            Advance(50);
            Require(!game.Passages.Exists(p=>p.at==wire),"marker survived a new obstruction");
            Require(tank.Leader.Injuries==1 && tank.Leader.Aid>0,"field repair skipped time");
            Advance(60);
            Require(tank.Leader.Injuries==0 && !game.WorkingEngineer(fitter) &&
                game.Rival.Supplies==300-tank.Stats.RepairCost-Skirmish.ClearSteelCost,"paid repair or trap debit");
            Require(nav.OpenSegment(steel-Vector2.right*3,steel+Vector2.right*3,Travel.Wheel) &&
                !nav.Free(steel+Vector2.up*9,Travel.Wheel) && map.ClearWalls(beam-Vector3.right,beam+Vector3.right) &&
                ShotPath.First(map,beam-Vector3.right,beam+Vector3.right).Passed,"invisible steel or missing flank");

            house.Integrity=.6f;
            var army=game.Of(2);
            float supplies=army.Supplies;
            Require(game.ReinforceOrder(towns,lot,false)==null && army.Supplies==supplies &&
                game.ReinforceOrder(towns,lot,true)==null && army.Supplies==supplies-Structure.Price,
                "fortification preview or booking");
            for (int i=0;i<600 && house.Integrity<1;i++) game.Tick();
            Require(house.Integrity==1 && house.Fortification==1,"engineers could not shore up a house");
            house.Integrity=0;
            Advance(25);
            var a=lot-Vector2.right*7;
            var b=lot+Vector2.right*7;
            Require(house.Rubble && !map.ClearView(a,.7f,b,.7f) && !nav.OpenSegment(a,b,Travel.Wheel),
                "collapse failed to leave rubble");
            var digger=Stage(2,Role.Mole,lot+Vector2.up*8);
            Require(game.ClearWorksOrder(digger,lot,true)==null,"rubble order refused");
            Advance(300);
            Require(map.StructureAt(lot)==null && map.ClearView(a,.7f,b,.7f) &&
                ShotPath.First(map,a.World(.7f),b.World(.7f)).Passed && nav.OpenSegment(a,b,Travel.Wheel) &&
                nav.OpenSegment(a,b,Travel.Foot) && nav.Buildable(lot) && game.ClearWorksOrder(digger,lot,true)!=null,
                "cleared rubble still blocks sight, shots, construction or movement");
        }
    }
}
