using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class SalvageChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        public static void Run(Vale vale)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,teamCount:3));
            var at=vale.Size.Center;
            var hull=game.StageCheck(-1,Role.Hauler,at).Leader;
            var first=game.StageCheck(1,Role.Mole,at-Vector2.up*8);
            var other=game.StageCheck(2,Role.Mole,at+Vector2.up*8);
            var a=game.Groups[first.Id];
            var b=game.Desk(2).Units[other.Id];
            Require(game.SalvageOrder(a,at,true)!=null,"Live truck accepted");
            hull.Wound(false,game.Ticks,Profile.Durability(Role.Hauler));
            game.RecordWrecks();
            uint before=game.LanFingerprint();
            Require(game.SalvageOrder(a,at,false)==null && game.LanFingerprint()==before &&
                game.Salvage.Count==0 && first.Leader.Duty==Duty.Waiting,"Preview reserved the wreck");
            Require(game.SalvageOrder(a,at,true)==null && game.SalvageOrder(b,at,true)!=null &&
                game.SalvageOrder(a,at,true)!=null,"Duplicate claim accepted");
            game.Tick();
            Require(first.Leader.Duty==Duty.Working,"Salvage never started");
            game.Map.AddSmoke((at-Vector2.up*4).World(0),game.Ticks-60);
            game.Tick();
            Require(game.WitnessedLoss(hull.Key,hull.DamageTick) && game.Salvage.Count==0 &&
                first.Leader.Duty==Duty.Waiting && game.SalvageOrder(a,at,true)!=null,
                "Remembered wreck allowed work through smoke");

            Require(game.SalvageOrder(b,at,true)==null,"Another seat could not take over");
            game.Viewer=-1;
            float stock=game.Of(2).Supplies, owner=game.Rival.Supplies;
            for (int i=1;i<Skirmish.SalvageTicks;i++) game.Tick();
            Require(game.Of(2).Supplies==stock && other.Leader.Duty==Duty.Working,"Paid early or lost work");
            game.Tick();
            game.Tick();
            Require(game.Of(2).Supplies==stock+Skirmish.SalvageSupplies && game.Rival.Supplies==owner &&
                other.Leader.Duty==Duty.Waiting && hull.HullPresent(game.Ticks) &&
                game.SalvageOrder(b,at,true)!=null,"Wrong payment, lost cover or repeated recovery");
            game.Map.Smoke.Clear();
            Require(game.SalvageOrder(a,at,true)!=null,"A second seat was paid for the same wreck");

            var yard=at+Vector2.right*300;
            var engineers=game.StageCheck(1,Role.Engineer,yard+Vector2.up*3);
            var truck=game.StageCheck(1,Role.Hauler,yard).Leader;
            truck.Wound(false,game.Ticks,Profile.Durability(Role.Hauler));
            var crew=game.Groups[engineers.Id];
            Require(game.SalvageOrder(crew,yard,true)==null && game.Move(crew,yard+Vector2.up*24),
                "Engineers could not salvage or take another order");
            game.Tick();
            Require(!game.Salvage.Exists(job=>job.Unit==crew) && crew.Pending,
                "New movement order did not release the wreck");
            var relief=game.StageCheck(1,Role.Mole,yard-Vector2.up*7);
            var backup=game.Groups[relief.Id];
            Require(game.SalvageOrder(backup,yard,true)==null,"Interrupted claim stayed locked");
            relief.Leader.Wound(false,game.Ticks,Profile.Durability(Role.Mole));
            game.Tick();
            Require(!game.Salvage.Exists(job=>job.Wreck==truck) && game.SalvageOrder(backup,yard,true)!=null,
                "Destroyed excavator kept or reclaimed a wreck");
        }
    }
}
