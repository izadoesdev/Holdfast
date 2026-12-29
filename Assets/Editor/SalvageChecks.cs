using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class SalvageChecks
    {

        public static void Run(Vale vale)
        {
            WorkRates(vale);
            WreckAhead(vale);
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,teamCount:3));
            var at=vale.Size.Center;
            var hull=game.StageCheck(-1,Role.Hauler,at).Leader;
            var first=game.StageCheck(1,Role.Mole,at-Vector2.up*8);
            var other=game.StageCheck(2,Role.Mole,at+Vector2.up*8);
            var a=game.Groups[first.Id];
            var b=game.Desk(2).Units[other.Id];
            Require(game.Salvage.Order(a,at,true)!=null,"Live truck accepted");
            hull.Wound(false,game.Ticks,Profile.Durability(Role.Hauler));
            game.RecordWrecks();
            uint before=game.LanFingerprint();
            Require(game.Salvage.Order(a,at,false)==null && game.LanFingerprint()==before &&
                game.Salvage.Jobs.Count==0 && first.Leader.Duty==Duty.Waiting,"Preview reserved the wreck");
            Require(game.Salvage.Order(a,at,true)==null && game.Salvage.Order(b,at,true)!=null &&
                game.Salvage.Order(a,at,true)!=null,"Duplicate claim accepted");
            game.Tick();
            Require(first.Leader.Duty==Duty.Working,"Salvage never started");
            game.Map.AddSmoke((at-Vector2.up*4).World(0),game.Ticks-60);
            game.Tick();
            Require(game.WitnessedLoss(hull.Key,hull.DamageTick) && game.Salvage.Jobs.Count==0 &&
                first.Leader.Duty==Duty.Waiting && game.Salvage.Order(a,at,true)!=null,
                "Remembered wreck allowed work through smoke");

            Require(game.Salvage.Order(b,at,true)==null,"Another seat could not take over");
            game.Viewer=-1;
            // The first delivery now lands during the work. Subtract exactly its manifest.
            int cargo=game.Of(2).Inbound.Trip.supplies, otherCargo=game.Rival.Inbound.Trip.supplies;
            float Stock(Force f,int load) => f.Supplies-f.Inbound.Deliveries*load;
            float stock=game.Of(2).Supplies, owner=game.Rival.Supplies;
            // The work counts from when the arm on the tail can reach it.
            Require(game.Wait(()=>Vector2.Angle(-other.Leader.Facing,at-other.Position)<=90,30),"Never backed round to the wreck");
            int value=Skirmish.SalvageCrews.Value(hull);
            int seconds=Mathf.CeilToInt(game.Salvage.Seconds(other,hull));
            Require(game.Wait(()=>hull.Salvaged>=.5,seconds) && other.Leader.Duty==Duty.Working &&
                Stock(game.Of(2),cargo)==stock+Mathf.FloorToInt(value*(float)hull.Salvaged) && game.Of(2).Supplies<stock+value,
                "Payment ran ahead of the parts recovered or all of it waited to the end");
            Require(game.Wait(()=>game.Salvage.Jobs[0].Paid,seconds) && Stock(game.Of(2),cargo)==stock+value && Stock(game.Rival,otherCargo)==owner &&
                other.Leader.Duty==Duty.Waiting && hull.HullPresent &&
                game.Salvage.Order(b,at,true)!=null,$"Wrong payment, lost cover or repeated recovery at {game.Ticks}, earned {game.Of(2).Supplies-stock}/{value}, owner {game.Rival.Supplies-owner}, {other.Leader.Duty}, present {hull.HullPresent}, share {hull.Salvaged}");
            game.Map.Smoke.Clear();
            Require(game.Salvage.Order(a,at,true)!=null,"A second seat was paid for the same wreck");
            Require(game.Wait(()=>!hull.HullPresent,Skirmish.SalvageCrews.Clearing/Production.TicksPerSecond+1) &&
                game.Salvage.Jobs.Count==0 && game.Salvage.Order(a,at,true)!=null,"Salvaged wreck never cleared the ground");

            var yard=at+Vector2.right*300;
            var engineers=game.StageCheck(1,Role.Engineer,yard+Vector2.up*3);
            var truck=game.StageCheck(1,Role.Hauler,yard).Leader;
            truck.Wound(false,game.Ticks,Profile.Durability(Role.Hauler));
            var crew=game.Groups[engineers.Id];
            // Those the hull has pushed aside come to rest first.
            game.AdvanceTicks(40);
            Require(game.Salvage.Order(crew,yard,true)==null && game.Wait(()=>truck.Salvaged>=.25,30) &&
                game.Move(crew,yard+Vector2.up*24),"Engineers could not salvage or take another order");
            for (int i=0;i<100 && engineers.AwaitingOrder(crew);i++)
            {
                Require(game.Salvage.Jobs.Exists(job=>job.Unit==crew),"The crew left the wreck before the word had arrived");
                game.Tick();
            }
            game.Tick();
            Require(!game.Salvage.Jobs.Exists(job=>job.Unit==crew) && crew.Pending,
                "New movement order did not release the wreck");
            var (relief,backup)=game.Stage(1,Role.Mole,yard-Vector2.up*7);
            double share=truck.Salvaged;
            var quote=game.Salvage.Quote(backup,yard);
            Require(share>=.25 && quote.HasValue && quote.Value.supplies==Skirmish.SalvageCrews.Value(truck)-
                Mathf.FloorToInt((float)share*Skirmish.SalvageCrews.Value(truck)) && game.Salvage.Order(backup,yard,true)==null &&
                truck.Salvaged==share,"Interrupted work or the parts already counted were lost");
            Require(game.Wait(()=>game.Salvage.Jobs.Exists(job=>job.Wreck==truck && job.Earned>0),30) &&
                truck.Salvaged>share && game.Salvage.Jobs[0].Earned+game.Salvage.Quote(backup,yard)?.supplies==quote.Value.supplies,
                "The relief crew counted previously recovered parts again");
            relief.Leader.Wound(false,game.Ticks,Profile.Durability(Role.Mole));
            game.Tick();
            Require(!game.Salvage.Jobs.Exists(job=>job.Wreck==truck) && game.Salvage.Order(backup,yard,true)!=null,
                "Destroyed excavator kept or reclaimed a wreck");
        }

        static void WorkRates(Vale vale)
        {
            var game=CheckTerrain.Flat().Duel();
            var at=vale.Size.Center;
            var (crew,unit)=game.Stage(1,Role.Engineer,at);
            var excavator=game.StageCheck(1,Role.Mole,at+Vector2.up*30);
            game.AdvanceTicks(40);
            float prior=0;
            Vector2 truck=default;
            foreach (var role in new[]{Role.Hauler,Role.IFV,Role.Tank})
            {
                // The closest wreck takes longest. The free crew should finish at the truck first.
                at=crew.Position+(role==Role.Hauler ? Vector2.right*30 : role==Role.IFV ? Vector2.down*20 : Vector2.left*10);
                if (role==Role.Hauler) truck=at;
                var wreck=game.StageCheck(1,role,at).Leader;
                wreck.Wound(false,game.Ticks,Profile.Durability(role));
                game.RecordWrecks();
                float seconds=game.Salvage.Seconds(crew,wreck);
                int value=Skirmish.SalvageCrews.Value(wreck);
                var quote=game.Salvage.Quote(unit,at);
                Require(seconds>prior && seconds>10 && game.Salvage.Seconds(excavator,wreck)<seconds &&
                    quote==(Mathf.CeilToInt(seconds),value) && value==Mathf.RoundToInt(wreck.Team.Stats.CostFor(wreck.Team.Equipment)/5f),
                    $"{role} quote {quote}, fitters {seconds}, excavator {game.Salvage.Seconds(excavator,wreck)}");
                prior=seconds;
            }
            Require(game.SuggestField(unit) is { Op:FieldOp.Salvage } job && job.At==truck,
                "the crew passed up the quicker job to take a closer wreck");
            crew.People[1].Wound(false,game.Ticks,Profile.Durability(Role.Engineer));
            Require(game.Salvage.Quote(unit,at)?.seconds>prior,"A lost fitter did not slow the work");
        }

        static void WreckAhead(Vale vale)
        {
            var game=CheckTerrain.Flat().Duel();
            var at=vale.Size.Center;
            var (crew,unit)=game.Stage(1,Role.Mole,at);
            var wreck=game.StageCheck(1,Role.AFV,at+Vector2.right*8).Leader;
            crew.Leader.Facing=wreck.Facing=Vector2.right;
            wreck.Wound(false,game.Ticks,Profile.Durability(Role.AFV));
            game.RecordWrecks();
            game.AdvanceTicks(90);
            uint before=game.LanFingerprint();
            var offer=game.SuggestField(unit);
            Require(offer is { Op:FieldOp.Salvage } && game.StillOffered(offer.Value) &&
                offer.Value.Price==-Skirmish.SalvageCrews.Value(wreck) && game.LanFingerprint()==before,
                "the offer missed the wreck, quoted the wrong return or changed the battle");
            var order=offer.Value;
            Require(game.FieldOrder(unit,order.Op,order.At,true,order.Issued+1)==BattleOrder.Stale &&
                game.LanFingerprint()==before,"a stale click started work");
            game.Headquarters.Receive(new Sighting(-10,game.Ticks,"Watch",wreck.Position+Vector2.up*40,Vector2.down,Role.IFV),game.Ticks);
            Require(crew.Leader.WatchedAt(wreck.Position),"the reported gun did not cover the wreck");
            before=game.LanFingerprint();
            Require(!game.StillOffered(order) && game.SuggestField(unit)==null && game.LanFingerprint()==before,
                "a known gun left a salvage offer open or preview changed the battle");
            Require(game.FieldOrder(unit,order.Op,order.At,false)==null,"a watched wreck blocked a manual order");
            Require(game.FieldOrder(unit,order.Op,order.At,true,order.Issued)==null &&
                !game.StillOffered(order) && game.SuggestField(unit)==null,"wreck ahead refused or offered twice");
            var job=game.Salvage.Jobs[0];
            int start=game.Ticks;
            Require(game.Wait(()=>job.Paid,75) &&
                !crew.Leader.TravelPending && Vector2.Dot(crew.Leader.Facing,wreck.Position-crew.Position)<=0 &&
                game.Ticks-start>=Mathf.FloorToInt(game.Salvage.Seconds(crew,wreck)*Production.TicksPerSecond),"failed to turn and salvage a wreck ahead");
        }
    }
}
